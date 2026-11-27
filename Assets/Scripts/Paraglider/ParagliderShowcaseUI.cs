using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Oyun modunda beden / renk / fren / hızlandırıcı seçimi için sade panel.
    /// Fiziksel özellikler ayrı bir kutuda, istenirse açılır.
    /// </summary>
    [RequireComponent(typeof(ParagliderWing))]
    public class ParagliderShowcaseUI : MonoBehaviour
    {
        public bool showPanel = true;
        [Tooltip("Fiziksel özellikler kutusu açık mı")]
        public bool showProperties = false;

        const float PanelWidth = 310f;
        const float PropsWidth = 330f;

        /// <summary>Fare imleci panelin üzerindeyken true; kamera bu durumda sahneyi kaydırmaz.</summary>
        public static bool PointerOverPanel { get { return _overPanel || _stickHot; } }
        static bool _overPanel, _stickHot;
        /// <summary>Kontrolleri anlatan yardım penceresi açık mı (F1).</summary>
        public bool showHelp;
        [System.NonSerialized] Texture2D _ringTex, _knobTex;
        [System.NonSerialized] int _dragStick;            // 0 yok, 1 sol, 2 sağ
        [System.NonSerialized] bool _dragBar;             // ekrandaki hızlandırıcı kolu sürükleniyor
        [System.NonSerialized] bool _pinLeft, _pinRight;  // sağ tıkla sabitlenmiş çubuk

        [System.NonSerialized] Rect _panelRect, _propsRect;
        ParagliderWing _wing;
        [System.NonSerialized] WingManeuvers _man;
        [System.NonSerialized] FlightSim _sim;
        [System.NonSerialized] GUIStyle _title, _head, _text, _small, _warn, _swatchStyle, _box;
        [System.NonSerialized] GUIStyle _hudBox, _hudValue, _hudUnit, _hudCap, _hudStatus;
        [System.NonSerialized] Texture2D _swatch, _boxTex, _hudTex;
        [System.NonSerialized] bool _stylesReady;

        // ---- Dokunmatik (Android telefon / tablet) ----
        static ParagliderShowcaseUI _inst;
        static int _touchL = -1, _touchR = -1, _touchBar = -1;
        readonly System.Collections.Generic.HashSet<int> _knownTouches = new System.Collections.Generic.HashSet<int>();
        readonly System.Collections.Generic.HashSet<int> _frameTouches = new System.Collections.Generic.HashSet<int>();

        /// <summary>Dokunmatik ekranlı mobil aygıt (gözlük değil): sanal çubuklar parmakla, çok dokunuşla yönetilir.</summary>
        public static bool TouchMode
        {
            get { return Application.isMobilePlatform && !VRBridge.Active && UnityEngine.InputSystem.Touchscreen.current != null; }
        }

        /// <summary>Arayüz ölçeği: masaüstünde 900 satıra, dokunmatikte 720 satıra göre (parmakla basılabilsin diye daha büyük).</summary>
        public static float GuiScale
        {
            get { return TouchMode ? Mathf.Max(1f, Screen.height / 720f) : Mathf.Max(1f, Screen.height / 900f); }
        }

        /// <summary>Bu dokunuş bir sanal çubuğu ya da hızlandırıcı kolunu tutuyor mu (kamera onu kullanmasın)?</summary>
        public static bool TouchCaptured(int touchId)
        {
            return touchId == _touchL || touchId == _touchR || touchId == _touchBar;
        }

        /// <summary>Ekran noktası (piksel, alt-sol köşeden) panelin, yardımın ya da sanal çubukların üstünde mi?</summary>
        public static bool OverUi(Vector2 screenPos)
        {
            if (_inst == null) return false;
            float scale = GuiScale;
            Vector2 q = new Vector2(screenPos.x / scale, (Screen.height - screenPos.y) / scale);
            if (_inst.showHelp) return true;
            if (!_inst.showPanel) return new Rect(0f, 0f, 250f, 46f).Contains(q);
            Vector2 a = q - new Vector2(10f, 10f);      // paneller (10, 10)'dan başlayan alanın içindedir
            if (_inst._panelRect.Contains(a) || (_inst.showProperties && _inst._propsRect.Contains(a))) return true;
            Vector2 cl, cr;
            float rad;
            Rect track;
            StickLayout(Screen.width / scale, Screen.height / scale, out cl, out cr, out rad, out track);
            return (q - cl).magnitude < rad * 1.5f || (q - cr).magnitude < rad * 1.5f
                   || new Rect(track.x - 30f, track.y - 20f, track.width + 60f, track.height + 40f).Contains(q);
        }

        /// <summary>
        /// Sanal çubukların ve hızlandırıcı kolunun yeri. Masaüstünde ekranın alt ortasında yan yana; dokunmatikte
        /// çubuklar büyür ve başparmakların altına, ekranın iki yanına alınır (alttaki göstergenin üstünde).
        /// </summary>
        static void StickLayout(float screenW, float screenH, out Vector2 cl, out Vector2 cr, out float rad, out Rect track)
        {
            if (TouchMode)
            {
                rad = 88f;
                float cy = screenH - 96f - 16f - rad - 30f;
                cl = new Vector2(rad + 64f, cy);
                cr = new Vector2(screenW - rad - 64f, cy);
                track = new Rect(screenW * 0.5f - 24f, cy - rad, 48f, rad * 2f);
            }
            else
            {
                rad = 62f;
                float cy = screenH - 96f - 16f - rad - 34f;
                cl = new Vector2(screenW * 0.5f - 235f, cy);
                cr = new Vector2(screenW * 0.5f + 235f, cy);
                track = new Rect(screenW * 0.5f - 17f, cy - rad, 34f, rad * 2f);
            }
        }

        /// <summary>
        /// Parmaklarla sanal çubuklar: her çubuğu ayrı bir parmak tutar (iki fren aynı anda). Çubuk bırakılınca
        /// ortaya döner; hızlandırıcı kolu bırakıldığı yerde kalır. IMGUI yalnızca tek dokunuşu (fare gibi) bildiği
        /// için dokunuşlar burada doğrudan okunur.
        /// </summary>
        void UpdateTouch()
        {
            UnityEngine.InputSystem.Touchscreen ts = UnityEngine.InputSystem.Touchscreen.current;
            if (!TouchMode || ts == null || _sim == null || _sim.GamepadPresent)
            {
                if (_touchL >= 0 && _sim != null) _sim.virtualLeft = Vector2.zero;
                if (_touchR >= 0 && _sim != null) _sim.virtualRight = Vector2.zero;
                _touchL = _touchR = _touchBar = -1;
                _knownTouches.Clear();
                return;
            }
            float scale = GuiScale;
            Vector2 cl, cr;
            float rad;
            Rect track;
            StickLayout(Screen.width / scale, Screen.height / scale, out cl, out cr, out rad, out track);
            Rect grab = new Rect(track.x - 30f, track.y - 20f, track.width + 60f, track.height + 40f);
            _frameTouches.Clear();
            bool seenL = false, seenR = false, seenBar = false;
            for (int i = 0; i < ts.touches.Count; i++)
            {
                UnityEngine.InputSystem.Controls.TouchControl t = ts.touches[i];
                UnityEngine.InputSystem.TouchPhase phase = t.phase.ReadValue();
                if (phase == UnityEngine.InputSystem.TouchPhase.None) continue;
                bool ended = phase == UnityEngine.InputSystem.TouchPhase.Ended || phase == UnityEngine.InputSystem.TouchPhase.Canceled;
                int id = t.touchId.ReadValue();
                Vector2 sp = t.position.ReadValue();
                Vector2 q = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
                if (!ended) _frameTouches.Add(id);
                // Yeni dokunuş: hangi kolun üstünde başladıysa onu tutar.
                if (!ended && !_knownTouches.Contains(id))
                {
                    if (_touchL < 0 && (q - cl).magnitude < rad * 1.5f) _touchL = id;
                    else if (_touchR < 0 && (q - cr).magnitude < rad * 1.5f) _touchR = id;
                    else if (_touchBar < 0 && grab.Contains(q)) _touchBar = id;
                }
                if (ended) continue;
                if (id == _touchL || id == _touchR)
                {
                    Vector2 v = (q - (id == _touchL ? cl : cr)) / rad;
                    v.y = -v.y;                               // ekranda aşağı = çubuğu kendine çek = fren
                    v = Vector2.ClampMagnitude(v, 1f);
                    if (id == _touchL) { _sim.virtualLeft = v; seenL = true; }
                    else { _sim.virtualRight = v; seenR = true; }
                }
                else if (id == _touchBar)
                {
                    _wing.speedBar = Mathf.Clamp01((track.yMax - q.y) / track.height);
                    seenBar = true;
                }
            }
            if (_touchL >= 0 && !seenL) { _touchL = -1; _sim.virtualLeft = Vector2.zero; }
            if (_touchR >= 0 && !seenR) { _touchR = -1; _sim.virtualRight = Vector2.zero; }
            if (_touchBar >= 0 && !seenBar) _touchBar = -1;
            _knownTouches.Clear();
            foreach (int id in _frameTouches) _knownTouches.Add(id);
        }

        void Awake()
        {
            _inst = this;
            if (Application.isMobilePlatform)
            {
                // Telefon / tablet: 60 kare (Android varsayılanı 30), ekran kararmasın.
                Application.targetFrameRate = 60;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }
            _wing = GetComponent<ParagliderWing>();
            _man = GetComponent<WingManeuvers>();
            if (_man == null) _man = gameObject.AddComponent<WingManeuvers>();
            _sim = GetComponent<FlightSim>();
            if (_sim == null) _sim = gameObject.AddComponent<FlightSim>();
        }

        void EnsureStyles()
        {
            if (_stylesReady && _box != null && _boxTex != null && _swatch != null && _hudTex != null) return;
            _stylesReady = true;
            _title = new GUIStyle(GUI.skin.label);
            _title.fontSize = 16;
            _title.wordWrap = false;
            _title.fontStyle = FontStyle.Bold;
            _head = new GUIStyle(GUI.skin.label);
            _head.fontSize = 13;
            _head.fontStyle = FontStyle.Bold;
            _text = new GUIStyle(GUI.skin.label);
            _text.fontSize = 13;
            _small = new GUIStyle(GUI.skin.label);
            _small.wordWrap = true;
            _small.fontSize = 12;
            _warn = new GUIStyle(_small);
            _warn.normal.textColor = new Color(1f, 0.6f, 0.25f);

            _swatch = new Texture2D(1, 1);
            _swatch.SetPixel(0, 0, Color.white);
            _swatch.Apply();
            _swatchStyle = new GUIStyle(GUI.skin.label);
            _swatchStyle.normal.background = _swatch;
            _swatchStyle.alignment = TextAnchor.MiddleCenter;
            _swatchStyle.fontSize = 12;
            _swatchStyle.fontStyle = FontStyle.Bold;
            _swatchStyle.margin = new RectOffset(1, 1, 2, 2);
            _swatchStyle.padding = new RectOffset(0, 0, 0, 0);

            _boxTex = new Texture2D(1, 1);
            _boxTex.SetPixel(0, 0, new Color(0.08f, 0.09f, 0.11f, 0.78f));
            _boxTex.Apply();
            _box = new GUIStyle(GUI.skin.box);
            _box.normal.background = _boxTex;
            _box.padding = new RectOffset(10, 10, 8, 10);

            // Uçuş göstergesi: yarı saydam koyu taban üzerinde büyük rakamlar.
            // Köşeleri yuvarlak (oval) kutu: 9 dilimli doku, köşe yarıçapı 14 piksel.
            const int hs = 40, hr = 14;
            _hudTex = new Texture2D(hs, hs, TextureFormat.RGBA32, false);
            _hudTex.wrapMode = TextureWrapMode.Clamp;
            Color hudCol = new Color(0.04f, 0.06f, 0.09f, 0.42f);
            for (int y = 0; y < hs; y++)
                for (int x = 0; x < hs; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(hr - 0.5f - x, x - (hs - hr - 0.5f)));
                    float dy = Mathf.Max(0f, Mathf.Max(hr - 0.5f - y, y - (hs - hr - 0.5f)));
                    float edge = Mathf.Clamp01(hr - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    _hudTex.SetPixel(x, y, new Color(hudCol.r, hudCol.g, hudCol.b, hudCol.a * edge));
                }
            _hudTex.Apply();
            _hudBox = new GUIStyle(GUI.skin.box);
            _hudBox.normal.background = _hudTex;
            _hudBox.border = new RectOffset(hr + 1, hr + 1, hr + 1, hr + 1);
            _hudValue = new GUIStyle(GUI.skin.label);
            _hudValue.fontSize = 32;
            _hudValue.fontStyle = FontStyle.Bold;
            _hudValue.clipping = TextClipping.Overflow;
            _hudValue.wordWrap = false;
            _hudValue.alignment = TextAnchor.LowerRight;
            _hudValue.normal.textColor = Color.white;
            _hudUnit = new GUIStyle(GUI.skin.label);
            _hudUnit.fontSize = 13;
            _hudUnit.alignment = TextAnchor.LowerLeft;
            _hudUnit.normal.textColor = new Color(1f, 1f, 1f, 0.75f);
            _hudCap = new GUIStyle(GUI.skin.label);
            _hudCap.fontSize = 11;
            _hudCap.fontStyle = FontStyle.Bold;
            _hudCap.alignment = TextAnchor.MiddleCenter;
            _hudCap.normal.textColor = new Color(0.72f, 0.82f, 0.92f, 0.85f);
            _hudStatus = new GUIStyle(GUI.skin.label);
            _hudStatus.fontSize = 15;
            _hudStatus.fontStyle = FontStyle.Bold;
            _hudStatus.alignment = TextAnchor.MiddleCenter;
        }

        void Update()
        {
            UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame) showHelp = !showHelp;
            if (kb != null && showHelp && kb.escapeKey.wasPressedThisFrame) showHelp = false;
            UpdateTouch();
        }

        /// <summary>Kenarı yumuşak daire dokusu: halka (çubuk yuvası) ya da dolu (çubuk başı).</summary>
        static Texture2D CircleTexture(int size, bool ring)
        {
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    float a = Mathf.Clamp01((1f - d) * size * 0.25f);
                    if (ring) a *= 0.30f + 0.70f * Mathf.Clamp01((d - 0.90f) * 14f);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        /// <summary>
        /// Gamepad yokken ekranın altında iki saydam sanal çubuk: sol çubuk sol fren, sağ çubuk sağ fren.
        /// Fareyle tutup aşağı çekmek = fren, yukarı itmek = eller yukarı, yana = ağırlık kaydırma.
        /// Bırakınca çubuk ortaya döner; sağ tıkla bırakılırsa olduğu yerde sabit kalır (iki freni birlikte
        /// tutabilmek için). Klavyeyle verilen girdi de çubuklarda görünür.
        /// </summary>
        void DrawVirtualSticks(float screenW, float screenH)
        {
            if (_sim == null || _sim.GamepadPresent)
            {
                _stickHot = false;
                _dragStick = 0;
                _dragBar = false;
                return;
            }
            if (_ringTex == null) _ringTex = CircleTexture(128, true);
            if (_knobTex == null) _knobTex = CircleTexture(64, false);
            Vector2 cl, cr;
            float rad;
            Rect track;
            StickLayout(screenW, screenH, out cl, out cr, out rad, out track);
            float cy = cl.y;
            // Dokunmatikte çubukları parmaklar yönetir (UpdateTouch); IMGUI'nin tek dokunuşluk fare taklidi kullanılmaz.
            bool touch = TouchMode;
            Event e = Event.current;
            Vector2 mp = touch ? new Vector2(-9999f, -9999f) : e.mousePosition;
            bool overL = (mp - cl).magnitude < rad * 1.25f, overR = (mp - cr).magnitude < rad * 1.25f;
            if (touch) _dragStick = 0;
            if (e.type == EventType.MouseDown && (overL || overR))
            {
                _dragStick = overL ? 1 : 2;
                if (overL) _pinLeft = false; else _pinRight = false;
                e.Use();
            }
            if (_dragStick != 0 && (e.type == EventType.MouseDrag || e.type == EventType.MouseDown || e.type == EventType.Repaint))
            {
                Vector2 c = _dragStick == 1 ? cl : cr;
                Vector2 v = (mp - c) / rad;
                v.y = -v.y;                                   // ekranda aşağı = çubuğu kendine çek
                v = Vector2.ClampMagnitude(v, 1f);
                if (_dragStick == 1) _sim.virtualLeft = v; else _sim.virtualRight = v;
                if (e.type == EventType.MouseDrag) e.Use();
            }
            if (e.rawType == EventType.MouseUp && _dragStick != 0)
            {
                // Sağ tuşla bırakma çubuğu sabitler; sol tuşla bırakınca ortaya döner.
                bool pin = e.button == 1;
                if (_dragStick == 1) { _pinLeft = pin; if (!pin) _sim.virtualLeft = Vector2.zero; }
                else { _pinRight = pin; if (!pin) _sim.virtualRight = Vector2.zero; }
                _dragStick = 0;
            }
            // Hızlandırıcı kolu: iki çubuğun ortasında dikey kol. Fareyle tutup yukarı itmek = hızlandırıcıya basmak,
            // aşağı çekmek = bırakmak; bırakılınca olduğu yerde kalır (ayak barı tutulur). Sağ tık = tamamen bırak.
            Rect grabArea = new Rect(track.x - 14f, track.y - 10f, track.width + 28f, track.height + 20f);
            bool overBar = grabArea.Contains(mp);
            if (e.type == EventType.MouseDown && overBar && _dragStick == 0)
            {
                if (e.button == 1) _wing.speedBar = 0f;
                else _dragBar = true;
                e.Use();
            }
            if (_dragBar && (e.type == EventType.MouseDrag || e.type == EventType.MouseDown || e.type == EventType.Repaint))
            {
                _wing.speedBar = Mathf.Clamp01((track.yMax - mp.y) / track.height);
                if (e.type == EventType.MouseDrag) e.Use();
            }
            if (e.rawType == EventType.MouseUp || touch) _dragBar = false;
            _stickHot = overL || overR || _dragStick != 0 || overBar || _dragBar || (touch && (_touchL >= 0 || _touchR >= 0 || _touchBar >= 0));

            {
                float bar = Mathf.Clamp01(_wing.speedBar);
                Color old = GUI.color;
                GUI.color = new Color(0.05f, 0.07f, 0.10f, 0.45f);
                GUI.DrawTexture(track, Texture2D.whiteTexture);
                GUI.color = new Color(0.30f, 0.65f, 1f, 0.80f);
                GUI.DrawTexture(new Rect(track.x, track.yMax - track.height * bar, track.width, track.height * bar), Texture2D.whiteTexture);
                // Sertifika hızı işareti (100 / 140 mm).
                GUI.color = new Color(1f, 1f, 1f, 0.55f);
                float certY = track.yMax - track.height * (Enzo3Data.CertifiedSpeedTravelMm / Enzo3Data.SpeedTravelMm);
                GUI.DrawTexture(new Rect(track.x - 4f, certY, track.width + 8f, 1f), Texture2D.whiteTexture);
                // Tutamak
                GUI.color = new Color(1f, 1f, 1f, 0.90f);
                GUI.DrawTexture(new Rect(track.x - 6f, track.yMax - track.height * bar - 3f, track.width + 12f, 6f), Texture2D.whiteTexture);
                GUI.color = old;
                GUI.Label(new Rect(track.center.x - 80f, track.y - 20f, 160f, 16f), L.T("HIZLANDIRICI") + "  %" + Mathf.RoundToInt(bar * 100f), _hudCap);
                if (!touch) GUI.Label(new Rect(track.center.x - 80f, track.yMax + 2f, 160f, 16f), "Q / E", _hudCap);
            }

            DrawStick(cl, rad, _sim.StickLeft, L.T("SOL FREN"), _wing.leftBrake, _pinLeft, touch ? "" : "W / S");
            DrawStick(cr, rad, _sim.StickRight, L.T("SAĞ FREN"), _wing.rightBrake, _pinRight, touch ? "" : "↑ / ↓");
        }

        void DrawStick(Vector2 c, float rad, Vector2 value, string label, float brake, bool pinned, string keys)
        {
            Color old = GUI.color;
            GUI.color = new Color(0.05f, 0.07f, 0.10f, 0.30f);
            GUI.DrawTexture(new Rect(c.x - rad, c.y - rad, rad * 2f, rad * 2f), _knobTex);
            GUI.color = new Color(1f, 1f, 1f, 0.55f);
            GUI.DrawTexture(new Rect(c.x - rad, c.y - rad, rad * 2f, rad * 2f), _ringTex);
            // Orta işaretleri
            GUI.color = new Color(1f, 1f, 1f, 0.20f);
            GUI.DrawTexture(new Rect(c.x - rad * 0.8f, c.y - 0.5f, rad * 1.6f, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - 0.5f, c.y - rad * 0.8f, 1f, rad * 1.6f), Texture2D.whiteTexture);
            // Çubuk başı: çekildikçe yeşilden kırmızıya
            Vector2 k = c + new Vector2(value.x, -value.y) * (rad * 0.72f);
            Color kc = Color.Lerp(new Color(0.45f, 0.90f, 0.55f), new Color(0.95f, 0.32f, 0.22f), Mathf.Clamp01(brake));
            kc.a = pinned ? 0.95f : 0.70f;
            GUI.color = kc;
            const float kr = 22f;
            GUI.DrawTexture(new Rect(k.x - kr, k.y - kr, kr * 2f, kr * 2f), _knobTex);
            GUI.color = old;
            GUI.Label(new Rect(c.x - rad, c.y - rad - 20f, rad * 2f, 16f), label + "  %" + Mathf.RoundToInt(Mathf.Clamp01(brake) * 100f), _hudCap);
            GUI.Label(new Rect(c.x - rad, c.y + rad + 2f, rad * 2f, 16f), pinned ? L.T("sabit (tıkla: bırak)") : keys, _hudCap);
        }

        /// <summary>Kontrolleri anlatan yardım penceresi (F1 ya da "Yardım" düğmesi).</summary>
        void DrawHelp(float screenW, float screenH)
        {
            const float w = 760f, h = 520f;
            Rect box = new Rect((screenW - w) * 0.5f, (screenH - h) * 0.5f, w, h);
            GUI.Box(box, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(box.x + 16f, box.y + 12f, w - 32f, h - 24f));
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Kontroller"), _title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(L.T("Kapat (F1)"), GUILayout.Width(90f))) showHelp = false;
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();

            GUILayout.BeginVertical(GUILayout.Width(350f));
            GUILayout.Label(L.T("Gamepad"), _head);
            HelpRow(L.T("Sol / sağ çubuk geri"), L.T("sol / sağ fren (ortada %8)"));
            HelpRow("", L.T("yarı çubuk ≈ %30, son kısım hızla %100"));
            HelpRow(L.T("Çubuk ileri"), L.T("eller yukarı, fren %0"));
            HelpRow(L.T("Sol çubuk sola, sağ çubuk sağa"), L.T("ağırlık kaydırma"));
            HelpRow(L.T("Yön tuşu yukarı / aşağı"), L.T("hızlandırıcı artır / azalt"));
            HelpRow(L.T("Yön tuşu sol / sağ"), L.T("kamerayı çevir"));
            HelpRow(L.T("LT / RT"), L.T("kamera uzaklaş / yakınlaş"));
            HelpRow(L.T("Start"), L.T("simülatörü başlat / durdur"));
            HelpRow(L.T("Back"), L.T("başlangıç yüksekliğine dön"));
            HelpRow(L.T("LB"), L.T("iki freni bırak"));
            HelpRow("X / B", L.T("soldan / sağdan kapanma"));
            HelpRow("Y", L.T("önden kapanma"));
            HelpRow(L.T("RB"), L.T("stola gir"));
            HelpRow("A", L.T("düzelt"));
            HelpRow("L3 + R3", L.T("yedek at; açıldıktan sonra: ana kanadı bırak"));
            GUILayout.EndVertical();

            GUILayout.Space(20f);

            GUILayout.BeginVertical();
            GUILayout.Label(L.T("Gamepad yokken: klavye ve sanal çubuk"), _head);
            HelpRow("S / W", L.T("sol fren çek / eller yukarı"));
            HelpRow("↓ / ↑", L.T("sağ fren çek / eller yukarı"));
            HelpRow("A,  →", L.T("ağırlık sola (A), sağa (→)"));
            HelpRow(L.T("Shift"), L.T("yarım girdi (%50)"));
            HelpRow("E / Q", L.T("hızlandırıcı artır / azalt"));
            HelpRow(L.T("Boşluk"), L.T("simülatörü başlat / durdur"));
            HelpRow("R", L.T("başlangıç yüksekliğine dön"));
            HelpRow("T", L.T("yedek paraşütü at"));
            HelpRow("G", L.T("ana kanadı bırak (yedek açıkken)"));
            HelpRow(L.T("Sanal çubuk"), L.T("fareyle tut, aşağı çek = fren"));
            HelpRow(L.T("Sağ tıkla bırak"), L.T("çubuğu olduğu yerde sabitle"));
            GUILayout.Space(6f);
            GUILayout.Label(L.T("Her zaman"), _head);
            HelpRow(L.T("Fare sol / sağ tuş"), L.T("kamerayı kaydır / döndür"));
            HelpRow(L.T("Fare tekerleği"), L.T("yakınlaş / uzaklaş"));
            HelpRow(L.T("Alt + Enter"), L.T("pencere / tam ekran"));
            HelpRow("F1", L.T("bu yardım"));
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUILayout.Space(8f);
            GUILayout.Label(L.T("Termik: kırmızı sütunun içinde dönün; vario bip sesi tırmanmayı, sürekli alçak ton sert çöküşü ")
                            + L.T("bildirir. Spin: iki frenle yavaşlayın, sonra birini dibe çekin. Wingover: frenleri yaklaşık ")
                            + L.T("3 saniyede bir sağ-sol çekip bırakın."), _small);
            GUILayout.EndArea();
        }

        void HelpRow(string key, string what)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(key, _small, GUILayout.Width(168f));
            GUILayout.Label(what, _small);
            GUILayout.EndHorizontal();
        }

        void OnDestroy()
        {
            if (_ringTex != null) Destroy(_ringTex);
            if (_knobTex != null) Destroy(_knobTex);
            if (_swatch != null) Destroy(_swatch);
            if (_boxTex != null) Destroy(_boxTex);
            if (_hudTex != null) Destroy(_hudTex);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>Ekranın alt ortasında: hız, düşüş, süzülüş ve yükseklik; üstünde durum satırı.</summary>
        void DrawFlightHud(float screenW, float screenH)
        {
            if (_sim == null) return;
            const float cell = 116f, h = 96f;
            float w = cell * 6f;
            Rect box = new Rect((screenW - w) * 0.5f, screenH - h - 16f, w, h);
            // Pilot gözünden bakış: gösterge ekranın dibinde değil, kokpit panelinin üstünde durur (panel ekranda
            // nereye düşüyorsa oraya ortalanır; ekrandan taşmaz).
            Camera pc = OrbitCamera.PilotView ? Camera.main : null;
            if (pc != null)
            {
                Vector3 pp;
                Quaternion pr;
                _wing.CockpitPanelWorld(out pp, out pr);
                Vector3 sp = pc.WorldToScreenPoint(pp);
                if (sp.z > 0.01f)
                {
                    float gs0 = GuiScale;
                    float cx = Mathf.Clamp(sp.x / gs0, w * 0.5f + 8f, screenW - w * 0.5f - 8f);
                    float cy = Mathf.Clamp((Screen.height - sp.y) / gs0, screenH * 0.45f, screenH - h * 0.5f - 8f);
                    box = new Rect(cx - w * 0.5f, cy - h * 0.5f, w, h);
                }
            }
            GUI.Box(box, GUIContent.none, _hudBox);

            bool run = _sim.running;
            float sink = _sim.SinkMs;
            Color warn = new Color(1f, 0.45f, 0.30f);
            // Hava hızı kanadın havaya göre hızıdır (rüzgârdan etkilenmez); yer hızı rüzgârla değişir:
            // karşı rüzgârda düşer, arka rüzgârda artar.
            HudCell(box, 0, cell, L.T("HAVA HIZI"), run ? _sim.AirSpeedKmh.ToString("F0") : "–", L.T("km/h"), Color.white);
            float gs = _sim.GroundSpeedKmh;
            HudCell(box, 1, cell, L.T("YER HIZI"), run ? gs.ToString("F0") : "–", L.T("km/h"),
                run && gs < 12f ? warn : new Color(0.35f, 0.85f, 1f));
            // Düşüş aşağı yönde pozitiftir; tırmanırken "+" ile gösterilir.
            HudCell(box, 2, cell, sink < -0.05f ? L.T("TIRMANMA") : L.T("DÜŞÜŞ"),
                run ? (sink < -0.05f ? "+" : sink > 0.05f ? "-" : "") + Mathf.Abs(sink).ToString("F1") : "–", "m/s",
                sink > 5f ? warn : sink < -0.05f ? new Color(0.55f, 1f, 0.60f) : Color.white);
            HudCell(box, 3, cell, L.T("SÜZÜLÜŞ (YER)"), run && _sim.GlideRatio > 0.05f ? _sim.GlideRatio.ToString("F1") : "–", "", Color.white);
            float agl = _sim.HeightAboveGround;
            HudCell(box, 4, cell, L.T("İRTİFA (DENİZ)"), _sim.AltitudeAsl.ToString("F0"), "m", Color.white);
            HudCell(box, 5, cell, L.T("YERDEN"), agl.ToString("F0"), "m", run && agl < 50f ? warn : Color.white);
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.18f);
            for (int i = 1; i < 6; i++)
                GUI.DrawTexture(new Rect(box.x + cell * i, box.y + 12f, 1f, 52f), Texture2D.whiteTexture);
            GUI.color = old;
            // Alt satır: saat, rüzgâr, bulut tabanı, yer hızı.
            int hh = Mathf.FloorToInt(AirModel.TimeOfDay);
            int mm = Mathf.FloorToInt((AirModel.TimeOfDay - hh) * 60f);
            string info = hh.ToString("00") + ":" + mm.ToString("00")
                          + L.T("   rüzgâr ") + (run ? _sim.WindFromDegHere : AirModel.WindFromDeg).ToString("F0") + "° " + (run ? _sim.WindKmhHere : AirModel.WindKmh).ToString("F0") + L.T(" km/h")
                          + L.T("   bulut tabanı ") + (AirModel.CloudBaseAt(_wing.transform.position.x, _wing.transform.position.z) + SimEnvironment.SeaLevelM).ToString("F0") + " m"
                          + L.T("   termik gücü %") + (AirModel.SolarFactor * AirModel.ThermalGain * 100f).ToString("F0");
            GUI.Label(new Rect(box.x, box.y + 70f, w, 20f), info, _hudCap);

            string status = null;
            Color sc = warn;
            if (run)
            {
                if (_sim.ReserveDeployed)
                {
                    bool fighting = !_sim.MainReleased && _sim.MainWingFlying > 0.35f;
                    status = _sim.ReserveOpen < 0.98f ? L.T("YEDEK AÇILIYOR")
                        : fighting ? L.T("ANA KANAT UÇUYOR  -  frenle söndür")
                        : L.T("YEDEK PARAŞÜTTE") + "   " + _sim.SinkMs.ToString("F1") + " m/s"
                          + (_sim.AirLiftMs > 0.5f ? "   (" + L.T("kaldırıcı") + " +" + _sim.AirLiftMs.ToString("F1") + ")"
                             : _sim.AirLiftMs < -0.5f ? "   (" + L.T("bastırıcı") + " " + _sim.AirLiftMs.ToString("F1") + ")" : "");
                    sc = fighting ? warn : new Color(1f, 0.80f, 0.30f);
                }
                else if (_sim.Stalled) status = _sim.Backfly > 0.5f ? L.T("GERİ UÇUŞ (BACKFLY)") : _sim.Parachutal > 0.5f ? L.T("PARAŞÜTAL STOL  -  elleri tamamen kaldır") : L.T("STOL");
                else if (_sim.Spinning) status = L.T("SPİN");
                else if (_sim.StallProgress > 0.05f) { status = L.T("STOLA %") + (_sim.StallProgress * 100f).ToString("F0"); sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.SpinWarning > 0.03f) { status = L.T("TEK TARAF KOPUYOR %") + (_sim.SpinWarning * 100f).ToString("F0") + L.T("  -  freni bırak"); sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.Spiral > 0.35f) { status = L.T("SPİRAL"); sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.CloudDensity > 0.15f) { status = L.T("BULUT İÇİNDE"); sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.Turbulence > 0.5f) { status = L.T("TÜRBÜLANS"); sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.AirLiftMs > 1.0f) { status = L.T("TERMİK  +") + _sim.AirLiftMs.ToString("F1") + L.T(" m/s hava"); sc = new Color(0.55f, 1f, 0.60f); }
            }
            else if (_sim.Landed)
            {
                bool hard = _sim.LandingSinkMs > 2.2f;
                status = (_sim.LandedOnWater ? L.T("SUYA İNİŞ") + (_sim.LandedUnderReserve ? " (" + L.T("YEDEKLE İNİŞ") + ")" : "")
                             : _sim.LandedUnderReserve ? L.T("YEDEKLE İNİŞ")
                             : _sim.LandingSinkMs > 5f ? L.T("ÇOK SERT İNİŞ") : hard ? L.T("SERT İNİŞ") : L.T("YUMUŞAK İNİŞ"))
                         + "   " + _sim.LandingSinkMs.ToString("F1") + " m/s";
                sc = hard ? warn : new Color(0.55f, 1f, 0.60f);
            }
            if (status != null)
            {
                Rect sr = new Rect(box.center.x - 190f, box.y - 34f, 380f, 28f);
                GUI.Box(sr, GUIContent.none, _hudBox);
                _hudStatus.normal.textColor = sc;
                GUI.Label(sr, status, _hudStatus);
            }
        }

        [System.NonSerialized] Texture2D _thinRingTex, _glowTex;
        [System.NonSerialized] Thermal _expThermal;      // "yaşanan en çok" hangi termik için tutuluyor
        [System.NonSerialized] float _expMax;            // o termikte yaşanan en güçlü hava yükselmesi (m/s)

        /// <summary>Gösterge dokuları: kind 0 = kenarı yumuşatılmış ince halka, 1 = merkezden kenara sönen parıltı.</summary>
        static Texture2D GaugeTexture(int size, int kind)
        {
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;      // 0 merkez, 1 kenar
                    float a;
                    if (kind == 0) a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.955f) * c / 2.4f);
                    else
                    {
                        float k = Mathf.Clamp01(1f - d);
                        a = k * k * (3f - 2f * k);
                    }
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        /// <summary>Göstergenin ortak zemini: ince dış halka, soluk iç halka, artı çizgileri ve 30°'lik çentikler.</summary>
        void DrawDial(Vector2 c, float r, Matrix4x4 m, bool innerRing)
        {
            if (_thinRingTex == null) _thinRingTex = GaugeTexture(256, 0);
            if (_glowTex == null) _glowTex = GaugeTexture(64, 1);
            // Hafif koyu zemin diski: yazı ve işaretler arkadaki görüntüden ayrılsın.
            GUI.color = new Color(0f, 0.02f, 0.05f, 0.28f);
            GUI.DrawTexture(new Rect(c.x - r * 1.35f, c.y - r * 1.35f, r * 2.7f, r * 2.7f), _glowTex);
            GUI.color = new Color(1f, 1f, 1f, 0.60f);
            GUI.DrawTexture(new Rect(c.x - r, c.y - r, r * 2f, r * 2f), _thinRingTex);
            if (innerRing)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.28f);
                GUI.DrawTexture(new Rect(c.x - r * 0.5f, c.y - r * 0.5f, r, r), _thinRingTex);
            }
            GUI.color = new Color(1f, 1f, 1f, 0.10f);
            GUI.DrawTexture(new Rect(c.x - r, c.y - 0.5f, r * 2f, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - 0.5f, c.y - r, 1f, r * 2f), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, 0.45f);
            for (int i = 0; i < 12; i++)
            {
                RotateGui(m, i * 30f, c);
                float len = i % 3 == 0 ? 6f : 3.5f;
                GUI.DrawTexture(new Rect(c.x - 0.75f, c.y - r + 1.5f, 1.5f, len), Texture2D.whiteTexture);
            }
            GUI.matrix = m;
        }

        /// <summary>
        /// Üst ortada rüzgâr göstergesi: daire kanadın burnuna göredir (yukarı = uçuş yönü). Ok rüzgârın
        /// estiği yönü gösterir (hava okun ucuna doğru akar); kırmızı nokta kuzeydir.
        /// </summary>
        // Rüzgâr ve termik göstergeleri aynı boydadır (kullanıcı isteği; rüzgâr kutusunun ilk hali 176 x 166 idi).
        const float GaugeW = 212f, GaugeH = 214f;

        void DrawWindIndicator(float screenW)
        {
            const float w = GaugeW, h = GaugeH;
            Rect box = new Rect(screenW * 0.5f - w - 4f, 10f, w, h);
            GUI.Box(box, GUIContent.none, _hudBox);
            GUI.Label(new Rect(box.x, box.y + 3f, w, 16f), L.T("RÜZGÂR"), _hudCap);
            float heading = _wing.transform.eulerAngles.y;
            bool live = _sim != null && _sim.running;
            float fromDeg = live ? _sim.WindFromDegHere : AirModel.WindFromDeg;
            float rel = Mathf.Repeat(fromDeg + 180f - heading + 180f, 360f) - 180f;   // okun dönüşü
            const float r = 60f;
            const float k = r / 42f;            // ok ve işaretler kadranla birlikte büyür
            Vector2 c = new Vector2(box.center.x, box.y + 30f + r);
            Color old = GUI.color;
            Matrix4x4 m = GUI.matrix;
            DrawDial(c, r, m, false);
            // Burun işareti (yukarı): küçük üçgen
            GUI.color = new Color(1f, 1f, 1f, 0.9f);
            for (int i = 0; i < 6; i++)
                GUI.DrawTexture(new Rect(c.x - i * 0.7f, c.y - r - 8f + i, 1.4f * i + 0.8f, 1f), Texture2D.whiteTexture);
            // Kuzey: halkanın üstünde kırmızı nokta
            RotateGui(m, -heading, c);
            GUI.color = new Color(1f, 0.32f, 0.28f, 0.95f);
            GUI.DrawTexture(new Rect(c.x - 5f, c.y - r - 4f, 10f, 10f), _glowTex);
            GUI.matrix = m;
            // Ok: ince gövde + uç (hava okun ucuna doğru akar); arkasında hafif parıltı
            bool calm = AirModel.WindKmh < 0.5f;
            Color wc = new Color(0.42f, 0.86f, 1f);
            if (!calm)
            {
                RotateGui(m, rel, c);
                GUI.color = new Color(wc.r, wc.g, wc.b, 0.22f);
                GUI.DrawTexture(new Rect(c.x - 9f * k, c.y - 30f * k, 18f * k, 62f * k), _glowTex);
                GUI.color = wc;
                GUI.DrawTexture(new Rect(c.x - 1.5f * k, c.y - 16f * k, 3f * k, 46f * k), Texture2D.whiteTexture);
                int head = Mathf.RoundToInt(14f * k);
                for (int i = 0; i < head; i++)
                {
                    float hw = 0.6f + i * 0.62f;
                    GUI.DrawTexture(new Rect(c.x - hw, c.y - 31f * k + i, 2f * hw, 1.2f), Texture2D.whiteTexture);
                }
                GUI.matrix = m;
            }
            GUI.color = old;
            float kmh = live ? _sim.WindKmhHere : AirModel.WindKmh;
            float cr = Mathf.Cos(rel * Mathf.Deg2Rad), sr = Mathf.Sin(rel * Mathf.Deg2Rad);
            string side = calm ? L.T("sakin") : cr > 0.7f ? L.T("arkadan") : cr < -0.7f ? L.T("karşıdan") : sr > 0f ? L.T("soldan") : L.T("sağdan");
            _hudStatus.normal.textColor = wc;
            GUI.Label(new Rect(box.x, box.y + h - 46f, w, 20f), kmh.ToString("F0") + L.T(" km/h"), _hudStatus);
            GUI.Label(new Rect(box.x, box.y + h - 25f, w, 16f), fromDeg.ToString("F0") + "°  ·  " + side
                + (live && _sim.GustKmh > 3f ? L.T("  ·  darbe ") + _sim.GustKmh.ToString("F0") : ""), _hudCap);
        }

        /// <summary>
        /// Rüzgâr göstergesinin sağında termik radarı: daire kanadın burnuna göredir (yukarı = uçuş yönü), dış halka
        /// 600 m, iç halka 300 m'dir. Yumuşak turuncu leke, en son içinde uçulan termiği pilotun o anki yüksekliğinde
        /// gösterir (termik rüzgârla yattığı için yer irtifaya göre değişir): lekenin büyüklüğü termiğin çapı,
        /// parlaklığı o anki gücüdür. Altında çekirdeğin o anki gücü, termiğin en güçlü hali ve pilotun bu termikte
        /// yaşadığı en güçlü hava yükselmesi yazar.
        /// </summary>
        // Termik göstergesi için uçuş izi: son ~50 saniyenin konumları ve o andaki tırmanma (x, z, m/s).
        readonly System.Collections.Generic.List<Vector3> _trail = new System.Collections.Generic.List<Vector3>(128);
        float _trailNext, _radarRange = 600f;

        /// <summary>
        /// Termik göstergesi (termik asistanı). Burun yukarı bakar. Gösterdikleri:
        ///  - son girilen termiğin çekirdeği ve çapı (turuncu leke; sönmüşse gri),
        ///  - uçuş izi: son ~50 saniyede geçilen yerler, tırmanmaya göre renkli (yeşil = yükseldi, kırmızı = çöktü);
        ///    en iyi tırmanılan nokta halkayla işaretlidir, dönüşü oraya kaydırmak için,
        ///  - ölçek kendiliğinden değişir: termiğin içinde 300 m (merkezleme), yakınında 600 m, uzakta 1500 m,
        ///  - altında uzaklık, saat yönü ve çekirdek gücü.
        /// </summary>
        void DrawThermalRadar(float screenW)
        {
            // Kadran kutuyu olabildiğince doldurur: başlık ve ölçek üst köşelerde (dairenin dışında kalan boşlukta),
            // altında üç kısa satır.
            const float w = GaugeW, h = GaugeH, r = 78f;
            Rect box = new Rect(screenW * 0.5f + 4f, 10f, w, h);
            GUI.Box(box, GUIContent.none, _hudBox);
            _hudCap.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(box.x + 7f, box.y + 3f, w, 16f), L.T("TERMİK"), _hudCap);
            _hudCap.alignment = TextAnchor.MiddleCenter;
            Vector2 c = new Vector2(box.center.x, box.y + 6f + r);
            Color old = GUI.color;
            Matrix4x4 m = GUI.matrix;
            DrawDial(c, r, m, true);

            Thermal t = _sim != null ? _sim.LastThermal : null;
            if (t != _expThermal) { _expThermal = t; _expMax = 0f; }
            Vector3 p = _wing.transform.position;
            float heading = _wing.transform.eulerAngles.y * Mathf.Deg2Rad;
            Vector2 fwd = new Vector2(Mathf.Sin(heading), Mathf.Cos(heading)), right = new Vector2(fwd.y, -fwd.x);
            bool flying = _sim != null && _sim.running;

            // ---- Uçuş izi: yarım saniyede bir örnek ----
            if (Event.current.type == EventType.Repaint)
            {
                if (!flying) { _trail.Clear(); _trailNext = 0f; }
                else if (Time.time >= _trailNext)
                {
                    _trailNext = Time.time + 0.5f;
                    _trail.Add(new Vector3(p.x, p.z, -_sim.SinkMs));
                    if (_trail.Count > 100) _trail.RemoveAt(0);
                }
            }

            string line1 = L.T("henüz termik yok"), line2 = L.T("bir termiğe girince işaretlenir"), line3 = "";
            Color tc = new Color(1f, 1f, 1f, 0.7f);
            float wantRange = 600f;
            float tDist = 0f, tRad = 0f, tBearing = 0f, now = 0f, peak = 0f;
            bool inside = false, alive = false;
            if (t != null)
            {
                float top = Mathf.Max(200f, AirModel.CloudBaseAt(t.source.x, t.source.z) - t.source.y);
                float zrel = Mathf.Clamp(p.y - t.source.y, 0f, top);
                Vector3 axis = AirModel.Center(t, zrel);
                float dx = axis.x - p.x, dz = axis.z - p.z;
                tDist = Mathf.Sqrt(dx * dx + dz * dz);
                tBearing = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg - _wing.transform.eulerAngles.y;
                tRad = AirModel.RadiusAt(t, zrel);
                inside = tDist < tRad;
                // Çekirdeğin o anki gücü ve termiğin en güçlü hali (tam canlı, öğle güneşinde).
                now = t.strength * AirModel.SolarFactor * t.activity * AirModel.ThermalGain;
                peak = t.strength * AirModel.ThermalGain;
                if (inside && flying && Event.current.type == EventType.Repaint) _expMax = Mathf.Max(_expMax, _sim.AirLiftMs);
                alive = now > 0.4f;
                wantRange = tDist < tRad * 1.3f || tDist < 220f ? 300f : tDist < 520f ? 600f : 1500f;
            }
            // Ölçek yumuşak değişir (leke ve iz sıçramasın).
            if (Event.current.type == EventType.Repaint)
                _radarRange = Mathf.Lerp(_radarRange, wantRange, 1f - Mathf.Exp(-Time.deltaTime / 0.6f));
            float range = _radarRange;

            // ---- İz: eski örnekler soluk, yeniler belirgin; renk tırmanmaya göre ----
            int bestI = -1; float bestClimb = 0.5f;
            for (int i = 0; i < _trail.Count; i++)
            {
                Vector3 sm = _trail[i];
                if (sm.z > bestClimb) { bestClimb = sm.z; bestI = i; }
                Vector2 rel = new Vector2(sm.x - p.x, sm.y - p.z);
                float sx = Vector2.Dot(rel, right) / range * r, sy = Vector2.Dot(rel, fwd) / range * r;
                if (sx * sx + sy * sy > (r - 3f) * (r - 3f)) continue;
                float age = (i + 1f) / _trail.Count;
                float up = Mathf.Clamp(sm.z / 3f, -1f, 1f);
                Color tcol = up >= 0f ? Color.Lerp(new Color(0.85f, 0.88f, 0.92f), new Color(0.30f, 1f, 0.42f), up)
                                      : Color.Lerp(new Color(0.85f, 0.88f, 0.92f), new Color(1f, 0.34f, 0.28f), -up);
                tcol.a = Mathf.Lerp(0.22f, 0.95f, age);
                GUI.color = tcol;
                float ds = Mathf.Lerp(4.5f, 7.5f, Mathf.Abs(up));
                GUI.DrawTexture(new Rect(c.x + sx - ds * 0.5f, c.y - sy - ds * 0.5f, ds, ds), _glowTex);
            }
            // En iyi tırmanılan nokta: yeşil halka.
            if (bestI >= 0)
            {
                Vector3 sm = _trail[bestI];
                Vector2 rel = new Vector2(sm.x - p.x, sm.y - p.z);
                float sx = Vector2.Dot(rel, right) / range * r, sy = Vector2.Dot(rel, fwd) / range * r;
                if (sx * sx + sy * sy < (r - 6f) * (r - 6f))
                {
                    GUI.color = new Color(0.30f, 1f, 0.42f, 0.35f);
                    GUI.DrawTexture(new Rect(c.x + sx - 9f, c.y - sy - 9f, 18f, 18f), _glowTex);
                    GUI.color = new Color(0.80f, 1f, 0.84f, 1f);
                    GUI.DrawTexture(new Rect(c.x + sx - 2.5f, c.y - sy - 2.5f, 5f, 5f), _glowTex);
                }
            }

            if (t != null)
            {
                // Leke: çapı termiğin gerçek çapı (ölçekli), parlaklığı gücü; çekirdek küçük parlak nokta.
                // Menzil dışındaysa kadranın kenarında küçük bir işaret olarak kalır (yönü gösterir).
                bool far = tDist > range;
                float pr = Mathf.Min(1f, tDist / range) * r;
                float size = far ? 14f : Mathf.Clamp(tRad / range * r * 2f * 1.7f, 18f, 2f * r);
                float glow = alive ? Mathf.Lerp(0.35f, 0.85f, Mathf.Clamp01(now / 5f)) : 0.22f;
                Color warm = alive ? new Color(1f, 0.50f, 0.22f) : new Color(0.70f, 0.75f, 0.82f);
                RotateGui(m, tBearing, c);
                GUI.color = new Color(warm.r, warm.g, warm.b, glow * (far ? 0.8f : 0.75f));
                GUI.DrawTexture(new Rect(c.x - size * 0.5f, c.y - pr - size * 0.5f, size, size), _glowTex);
                GUI.color = alive ? new Color(1f, 0.92f, 0.72f, 1f) : new Color(0.85f, 0.88f, 0.92f, 0.7f);
                GUI.DrawTexture(new Rect(c.x - 4.5f, c.y - pr - 4.5f, 9f, 9f), _glowTex);
                // Çekirdeğe giden ince çizgi: nereye dönüleceği bir bakışta görülür.
                if (!inside || tDist > 25f)
                {
                    GUI.color = new Color(warm.r, warm.g, warm.b, 0.45f);
                    GUI.DrawTexture(new Rect(c.x - 0.75f, c.y - pr + 5f, 1.5f, Mathf.Max(0f, pr - 14f)), Texture2D.whiteTexture);
                }
                GUI.matrix = m;
                int clock = Mathf.RoundToInt(Mathf.Repeat(tBearing, 360f) / 30f) % 12;
                if (clock == 0) clock = 12;
                tc = inside ? new Color(0.55f, 1f, 0.62f) : alive ? new Color(1f, 0.72f, 0.50f) : new Color(0.80f, 0.84f, 0.90f);
                line1 = (inside ? L.T("içinde  ·  ") : "") + tDist.ToString("F0") + " m  ·  " + L.T("saat ") + clock;
                line2 = alive ? L.T("çekirdek +") + now.ToString("F1") + L.T("  ·  en çok +") + peak.ToString("F1") + " m/s"
                              : L.T("söndü  ·  en çok +") + peak.ToString("F1") + " m/s";
                line3 = _expMax > 0.05f ? L.T("yaşanan en çok +") + _expMax.ToString("F1") + " m/s" : "";
            }
            // Pilot: ortada yumuşak beyaz nokta ve burun çizgisi
            GUI.color = new Color(1f, 1f, 1f, 0.95f);
            GUI.DrawTexture(new Rect(c.x - 5f, c.y - 5f, 10f, 10f), _glowTex);
            GUI.DrawTexture(new Rect(c.x - 1f, c.y - 13f, 2f, 9f), Texture2D.whiteTexture);
            GUI.color = old;
            // Ölçek: dış halkanın kaç metre olduğu (sağ üst köşe).
            _hudCap.alignment = TextAnchor.MiddleRight;
            GUI.Label(new Rect(box.x, box.y + 3f, w - 7f, 16f), Mathf.RoundToInt(wantRange) + " m", _hudCap);
            _hudCap.alignment = TextAnchor.MiddleCenter;
            _hudStatus.normal.textColor = tc;
            float ty = box.y + 8f + 2f * r;
            GUI.Label(new Rect(box.x, ty, w, 20f), line1, _hudStatus);
            GUI.Label(new Rect(box.x, ty + 19f, w, 14f), line2, _hudCap);
            GUI.Label(new Rect(box.x, ty + 32f, w, 14f), line3, _hudCap);
        }

        /// <summary>Arayüz ölçeğini bozmadan c çevresinde döndürür (GUIUtility.RotateAroundPivot ölçekli matriste kayar).</summary>
        static void RotateGui(Matrix4x4 baseMatrix, float degrees, Vector2 c)
        {
            Vector3 p = new Vector3(c.x, c.y, 0f);
            GUI.matrix = baseMatrix * Matrix4x4.TRS(p, Quaternion.Euler(0f, 0f, degrees), Vector3.one) * Matrix4x4.Translate(-p);
        }

        void HudCell(Rect box, int index, float cell, string caption, string value, string unit, Color colour)
        {
            float x = box.x + cell * index;
            GUI.Label(new Rect(x, box.y + 6f, cell, 16f), caption, _hudCap);
            _hudValue.normal.textColor = colour;
            bool hasUnit = unit.Length > 0;
            // Dört ve daha çok haneli değerler (irtifa) küçük yazılır, yoksa hücreye sığmaz ve kırpılır.
            _hudValue.fontSize = value.Length >= 4 ? 26 : 32;
            float split = hasUnit ? cell * (value.Length >= 4 ? 0.74f : 0.60f) : cell;
            _hudValue.alignment = hasUnit ? TextAnchor.LowerRight : TextAnchor.LowerCenter;
            GUI.Label(new Rect(x, box.y + 20f, split, 46f), value, _hudValue);
            if (hasUnit) GUI.Label(new Rect(x + split + 4f, box.y + 20f, cell - split - 4f, 40f), unit, _hudUnit);
        }

        void OnGUI()
        {
            if (_wing == null) _wing = GetComponent<ParagliderWing>();
            if (_wing == null) return;
            EnsureStyles();

            float scale = GuiScale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float screenW = Screen.width / scale;
            float screenH = Screen.height / scale;

            // Bulut içi: ekran beyaza boğulur (göstergeler üstte kalır).
            if (_sim != null && _sim.running && _sim.CloudDensity > 0.01f)
            {
                Color oc = GUI.color;
                GUI.color = new Color(0.93f, 0.94f, 0.96f, 0.95f * Mathf.Clamp01(_sim.CloudDensity * 1.3f));
                GUI.DrawTexture(new Rect(0f, 0f, screenW, screenH), Texture2D.whiteTexture);
                GUI.color = oc;
            }
            DrawBrakeHud(screenW);
            DrawFlightHud(screenW, screenH);
            DrawWindIndicator(screenW);
            DrawThermalRadar(screenW);
            DrawVirtualSticks(screenW, screenH);
            if (showHelp) DrawHelp(screenW, screenH);

            if (!showPanel)
            {
                _overPanel = new Rect(10f, 10f, 150f, 26f).Contains(Event.current.mousePosition);
                if (GUI.Button(new Rect(10f, 10f, 80f, 26f), L.T("Panel"))) showPanel = true;
                if (GUI.Button(new Rect(96f, 10f, 64f, 26f), L.T("Çıkış"))) Quit();
                if (GUI.Button(new Rect(166f, 10f, 70f, 26f), L.T("Yardım"))) showHelp = !showHelp;
                return;
            }

            GUILayout.BeginArea(new Rect(10f, 10f, screenW - 20f, screenH - 20f));
            GUILayout.BeginHorizontal();
            DrawControls();
            if (showProperties)
            {
                GUILayout.Space(8f);
                DrawProperties();
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            Vector2 mp = Event.current.mousePosition;
            _overPanel = _panelRect.Contains(mp) || (showProperties && _propsRect.Contains(mp)) || showHelp;
            GUILayout.EndArea();
        }

        /// <summary>
        /// Kanadı Belcekız kumsalının ~200 m açığına, denizden 1000 m yüksekliğe, kıyıya paralel (plaj sağda) koyar (deniz üstü
        /// manevra çalışması için). Yükseklik sürgüsü de 1000 m olur: "Dön" aynı yere, aynı yüksekliğe geri koyar.
        /// </summary>
        public void GoToSea()
        {
            if (_sim == null) return;
            Vector3 point, toShore;
            SimEnvironment.SeaOffBelcekiz(200f, out point, out toShore);
            point.y = 1000f;
            if (_man != null) _man.Recover();
            SimEnvironment.StartHeightAboveGround = 1000f;
            // Kıyıya paralel durur: plaj pilotun sağında kalır (kıyı yönünden 90° sola dönük).
            float heading = Mathf.Atan2(toShore.x, toShore.z) * Mathf.Rad2Deg - 90f;
            // Kumsalın başına doğru geri çekilir (uçuş yönünün tersine ~800 m): sahil pilotun önünde ve sağında uzanır.
            // Geri çekilen nokta karaya denk gelirse deniz üstünde kalan en uzak mesafe alınır.
            Vector3 back = -(Quaternion.Euler(0f, heading, 0f) * Vector3.forward);
            for (float shift = 800f; shift > 0f; shift -= 100f)
            {
                Vector3 q = point + back * shift;
                if (SimEnvironment.Height(q.x, q.z) < 0f) { point = q; break; }
            }
            point.y = 1000f;
            _sim.transform.SetPositionAndRotation(point, Quaternion.Euler(0f, heading, 0f));
            _sim.RepackReserve();
            // Kamera: arkadan ve yukarıdan, hafifçe sahile dönük; kumsal ve lagün kanadın önünde görünür.
            OrbitCamera cam = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            if (cam != null)
            {
                cam.yaw = 20f;
                cam.pitch = 38f;
                cam.distance = 21f;
                cam.target = SimEnvironment.DefaultCamTarget;
            }
        }

        /// <summary>
        /// Kanadı en yakın çalışan termiğin hemen önüne koyar: termik ve arkasındaki deniz pilotun önünde kalır
        /// (kanat termiğin kara tarafına, denize dönük yerleştirilir). Yükseklik termiğin orta kesimidir; arazinin
        /// en az 150 m üstünde kalır. Çalışan termik yoksa en yakın kaynağa gider.
        /// </summary>
        public void GoToThermal()
        {
            if (_sim == null || AirModel.Thermals.Count == 0) return;
            Vector3 here = _sim.transform.position;
            Thermal best = null;
            for (int pass = 0; pass < 2 && best == null; pass++)
            {
                float bestD = float.MaxValue;
                for (int i = 0; i < AirModel.Thermals.Count; i++)
                {
                    Thermal t = AirModel.Thermals[i];
                    // İlk geçiş: ekranda kırmızı sütunu görünen (o an çalışan) termikler; hiç yoksa ikinci geçişte hepsi.
                    if (pass == 0 && t.activity * AirModel.SolarFactor <= 0.04f) continue;
                    // Uzaklık, termiğin paraşütün o anki yüksekliğindeki eksenine ölçülür (termik rüzgârla yatar;
                    // yerdeki kaynağı başka yerde olabilir).
                    float topT = Mathf.Max(200f, AirModel.CloudBaseAt(t.source.x, t.source.z) - t.source.y);
                    Vector3 at = AirModel.Center(t, Mathf.Clamp(here.y - t.source.y, 0f, topT));
                    float dx = at.x - here.x, dz = at.z - here.z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < bestD) { bestD = d2; best = t; }
                }
            }
            if (best == null) return;

            float top = Mathf.Max(200f, AirModel.CloudBaseAt(best.source.x, best.source.z) - best.source.y);
            // Deniz batı - güneybatıdadır (260°): kanat termiğin doğusuna konur ve denize, yani termiğe bakar.
            const float seaHeading = 260f;
            Vector3 toSea = Quaternion.Euler(0f, seaHeading, 0f) * Vector3.forward;
            // Yükseklik önce seçilir (termiğin orta kesimi; arazinin en az 150 m üstü), sonra termiğin O yükseklikteki
            // ekseni ve yükselen havanın gerçek kenarı bulunur. (Eskiden eksen bir yükseklikte, kanat başka yükseklikte
            // hesaplanıyor, mesafe de termiğin dış yarıçapına göre veriliyordu: yükselen havaya 10-15 s'de giriliyordu.)
            Vector3 point = AirModel.Center(best, Mathf.Clamp(0.45f * top, 150f, 600f));
            float y = best.source.y + Mathf.Clamp(0.45f * top, 150f, 600f);
            for (int pass = 0; pass < 3; pass++)
            {
                Vector3 axis = AirModel.Center(best, Mathf.Clamp(y - best.source.y, 0f, top));
                // Eksenden kara tarafına doğru yürü: havanın yükselmesinin 0,5 m/s'nin altına düştüğü yer kenardır.
                float edge = 0.6f * AirModel.RadiusAt(best, Mathf.Clamp(y - best.source.y, 0f, top));
                bool seen = false;
                for (float d = 0f; d <= 500f; d += 8f)
                {
                    Vector3 q = axis - toSea * d;
                    q.y = y;
                    float lift = AirModel.Sample(q).thermal;      // yalnızca termikten gelen yükselme (yamaç yükselmesi sayılmaz)
                    if (lift > 0.5f) { seen = true; edge = d; }
                    else if (seen) break;
                }
                // Kenarın 25 m gerisi: 3 saniyeden kısa sürede yükselen havaya girilir.
                point = axis - toSea * (edge + 25f);
                float floor = SimEnvironment.SurfaceHeight(point.x, point.z) + 150f;
                if (y >= floor) break;
                y = floor;          // arazi yüksek: yükselt ve o yükseklik için yeniden hesapla
            }
            point.y = y;

            if (_man != null) _man.Recover();
            SimEnvironment.StartHeightAboveGround = Mathf.Clamp(point.y - SimEnvironment.SurfaceHeight(point.x, point.z),
                SimEnvironment.MinStartHeight, SimEnvironment.MaxStartHeight);
            _sim.transform.SetPositionAndRotation(point, Quaternion.Euler(0f, seaHeading, 0f));
            _sim.RepackReserve();
            OrbitCamera cam = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            if (cam != null)
            {
                cam.yaw = SimEnvironment.DefaultCamYaw;
                cam.pitch = SimEnvironment.DefaultCamPitch;
                cam.distance = SimEnvironment.DefaultCamDistance;
                cam.target = SimEnvironment.DefaultCamTarget;
            }
        }

        void DrawControls()
        {
            GUILayout.BeginVertical(_box, GUILayout.Width(PanelWidth));

            // Başlık satırı: ad, dil, yardım, gizle, çıkış. Dil düğmesi geçilecek dili gösterir.
            GUILayout.BeginHorizontal();
            GUILayout.Label(Enzo3Data.ModelName, _title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(L.English ? "TR" : "EN", GUILayout.Width(30f))) L.English = !L.English;
            if (GUILayout.Button("?", GUILayout.Width(22f))) showHelp = !showHelp;
            if (GUILayout.Button(L.T("Gizle"), GUILayout.Width(42f))) showPanel = false;
            Color quitBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(1f, 0.55f, 0.50f);
            if (GUILayout.Button(L.T("Çıkış"), GUILayout.Width(42f))) Quit();
            GUI.backgroundColor = quitBg;
            GUILayout.EndHorizontal();

            // ---- Simülatör ---- (uçuş değerleri ve iniş sonucu alttaki göstergededir; burada yinelenmez)
            if (_sim != null)
            {
                Color oldBg = GUI.backgroundColor;
                GUI.backgroundColor = _sim.running ? new Color(1f, 0.45f, 0.35f) : new Color(0.45f, 1f, 0.55f);
                if (GUILayout.Button(_sim.running ? L.T("Simülatörü durdur") : L.T("Simülatörü başlat"), GUILayout.Height(28f)))
                    _sim.Toggle();
                GUI.backgroundColor = oldBg;
                // Başlangıç yüksekliği: sürgü karesel; değişince kanat oraya konur. "Dön" aynı yüksekliğe geri koyar.
                GUILayout.BeginHorizontal();
                GUILayout.Label(L.T("Yükseklik"), _text, GUILayout.Width(70f));
                float hMin = SimEnvironment.MinStartHeight, hMax = SimEnvironment.MaxStartHeight;
                float hT = Mathf.Sqrt(Mathf.Clamp01((SimEnvironment.StartHeightAboveGround - hMin) / (hMax - hMin)));
                float hNew = GUILayout.HorizontalSlider(hT, 0f, 1f, GUILayout.Height(18f));
                GUILayout.Label(SimEnvironment.StartHeightAboveGround.ToString("F0") + " m", _text, GUILayout.Width(50f));
                bool back = GUILayout.Button(L.T("Dön"), GUILayout.Width(38f));
                GUILayout.EndHorizontal();
                if (Mathf.Abs(hNew - hT) > 0.0005f)
                {
                    float h = hMin + (hMax - hMin) * hNew * hNew;
                    h = Mathf.Round(h / 10f) * 10f;
                    SimEnvironment.StartHeightAboveGround = Mathf.Clamp(h, hMin, hMax);
                    back = true;
                }
                if (back)
                {
                    if (_man != null) _man.ResetHeight();
                    _sim.RepackReserve();
                }
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(MiniMap.Show ? L.T("Haritayı gizle") : L.T("Harita"))) MiniMap.Show = !MiniMap.Show;
                if (GUILayout.Button(L.T("Denize git (Belcekız)"))) GoToSea();
                GUILayout.EndHorizontal();
                if (GUILayout.Button(OrbitCamera.PilotView ? L.T("Dışarıdan bakış (V)") : L.T("Pilot gözünden bakış (V)")))
                    OrbitCamera.PilotView = !OrbitCamera.PilotView;
                if (GUILayout.Button(L.T("En yakın termiğe git"))) GoToThermal();
                GUILayout.BeginHorizontal();
                GUILayout.Label(L.T("Hassasiyet"), _text, GUILayout.Width(70f));
                _sim.response = GUILayout.HorizontalSlider(_sim.response, 0.4f, 1.6f, GUILayout.Height(18f));
                GUILayout.Label("%" + (_sim.response * 100f).ToString("F0"), _text, GUILayout.Width(50f));
                GUILayout.EndHorizontal();
                if (!_sim.GamepadPresent)
                    GUILayout.Label(L.T("Gamepad yok: ekrandaki sanal çubuklar ve klavye etkin"), _small);
            }

            // ---- Hava ----
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Hava"), _head, GUILayout.Width(60f));
            AirModel.ShowThermals = GUILayout.Toggle(AirModel.ShowThermals, L.T(" Termikleri göster (kırmızı)"));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Termik/türb."), _text, GUILayout.Width(86f));
            AirModel.Intensity = Mathf.Round(GUILayout.HorizontalSlider(AirModel.Intensity, 0f, 1f, GUILayout.Height(18f)) * 20f) / 20f;
            GUILayout.Label("%" + (AirModel.Intensity * 100f).ToString("F0"), _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Rüzgâr"), _text, GUILayout.Width(86f));
            AirModel.WindKmh = Mathf.Round(GUILayout.HorizontalSlider(AirModel.WindKmh, 0f, 40f, GUILayout.Height(18f)));
            GUILayout.Label(AirModel.WindKmh.ToString("F0") + L.T(" km/h"), _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Rüzgâr yönü"), _text, GUILayout.Width(86f));
            AirModel.WindFromDeg = Mathf.Round(GUILayout.HorizontalSlider(AirModel.WindFromDeg, 0f, 355f, GUILayout.Height(18f)) / 5f) * 5f;
            GUILayout.Label(AirModel.WindFromDeg.ToString("F0") + "°", _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Darbe"), _text, GUILayout.Width(86f));
            AirModel.Gustiness = Mathf.Round(GUILayout.HorizontalSlider(AirModel.Gustiness, 0f, 1f, GUILayout.Height(18f)) * 20f) / 20f;
            GUILayout.Label("%" + (AirModel.Gustiness * 100f).ToString("F0"), _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Hava durumu"), _text, GUILayout.Width(86f));
            AirModel.Weather = Mathf.Round(GUILayout.HorizontalSlider(AirModel.Weather, 0f, 1f, GUILayout.Height(18f)) * 20f) / 20f;
            GUILayout.Label(L.T(AirModel.Weather < 0.15f ? "Açık" : AirModel.Weather < 0.40f ? "Kümülüs" : AirModel.Weather < 0.65f ? "Gelişen"
                : AirModel.Weather < 0.90f ? "CB" : "Fırtına"), _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            if (AirModel.Weather >= 0.65f)
                GUILayout.Label(L.T("CB: tabanına yaklaşma, bulut içine çeker; altında çisenti ve sert darbe."), _warn);
            // Yalnızca uyarı gerektiğinde yazı çıkar.
            // Sürgü aynı zamanda zorluktur: %50'den itibaren kapanma olur, yükseldikçe büyür ve açmak güçleşir.
            if (AirModel.Intensity > 0.9f)
                GUILayout.Label(L.T("Aşırı sert: büyük kapanmalar, kendiliğinden açılmaz."), _warn);
            else if (AirModel.Intensity > 0.7f)
                GUILayout.Label(L.T("Çok sert: sık ve büyük kapanmalar, açmak için derin pompa gerekir."), _warn);
            else if (AirModel.CollapsesOn)
                GUILayout.Label(L.T("Sert: türbülansta kapanma olur, çoğu kendiliğinden açılır."), _warn);

            // ---- Kontroller ----
            // Gamepad bağlıyken frenler ve hızlandırıcı gamepad'dedir; bu bölüm gösterilmez.
            // Gamepad yokken uçuşta frenler sanal çubuklarla / klavyeyle verilir; sürgüler yalnızca dururken görünür.
            if (_sim == null || !_sim.GamepadPresent)
            {
                bool onB = _wing.speedBar > 0.02f;
                if (_sim == null || !_sim.running)
                {
                    _wing.leftBrake = SliderRow(onB ? L.T("Sol B kolon") : L.T("Sol fren"), _wing.leftBrake);
                    _wing.rightBrake = SliderRow(onB ? L.T("Sağ B kolon") : L.T("Sağ fren"), _wing.rightBrake);
                }
                _wing.speedBar = SliderRow(L.T("Hızlandırıcı"), _wing.speedBar);
            }

            WingPhysicalProperties p = _wing.Properties;
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Toplam ağırlık"), _text, GUILayout.Width(100f));
            _wing.flightWeightKg = Mathf.Round(GUILayout.HorizontalSlider(_wing.flightWeightKg, 70f, 140f, GUILayout.Height(18f)));
            GUILayout.Label(_wing.flightWeightKg.ToString("F0") + L.T(" kg"), _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            // Beden aralığı yalnızca ağırlık aralığın dışındaysa uyarı olarak gösterilir.
            if (!p.withinWeightRange)
                GUILayout.Label(p.sizeName + L.T(" beden: ") + p.minFlightWeightKg.ToString("F0") + " - " + p.maxFlightWeightKg.ToString("F0")
                                + L.T(" kg"), _warn);

            DrawManeuvers();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(showProperties ? L.T("Özellikleri gizle") : L.T("Beden, renk, özellikler")))
                showProperties = !showProperties;
            if (GUILayout.Button(L.T("Varsayılan"), GUILayout.Width(84f))) ResetDefaults();
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint) _panelRect = GUILayoutUtility.GetLastRect();
        }

        /// <summary>
        /// Bütün ayarları ilk açılıştaki değerlerine döndürür: hava, rüzgâr, saat, başlangıç yüksekliği,
        /// hassasiyet, kanat ve harness bedeni, ağırlık, renkler, kapanma seviyeleri, görünüm seçenekleri ve
        /// kamera. Dil seçimi ve uçuşun o anki durumu (konum, yedek) değişmez.
        /// </summary>
        void ResetDefaults()
        {
            AirModel.StartHour = AirModel.DefaultStartHour;
            AirModel.TimeOfDay = AirModel.StartHour;
            AirModel.WindFromDeg = AirModel.DefaultWindFromDeg;
            AirModel.WindKmh = 12f;
            AirModel.Gustiness = 0.4f;
            AirModel.Intensity = 0.5f;
            AirModel.Weather = 0.25f;
            AirModel.ShowThermals = true;
            AirModel.VarioSound = true;
            AirModel.WindSound = true;
            SimEnvironment.StartHeightAboveGround = SimEnvironment.DefaultStartHeight;
            if (_sim != null) _sim.response = 1f;
            _wing.SetSize(Enzo3Size.M);
            _wing.harnessSize = GenieRace5Size.M;
            _wing.zone1 = OzoneColours.StandardZone1;
            _wing.zone2 = OzoneColours.StandardZone2;
            _wing.helmet = "R";
            _wing.reserveColour = OzoneColours.DefaultReserve;
            _wing.whiteLowerSurface = true;
            _wing.flipRightText = false;
            _wing.flipLeftText = false;
            _wing.showLines = true;
            _wing.showPilot = true;
            if (_sim == null || !_sim.running)
            {
                _wing.leftBrake = 0f;
                _wing.rightBrake = 0f;
                _wing.speedBar = 0f;
            }
            if (_man != null)
            {
                _man.asymmetricLevel = 0.3f;
                _man.frontalLevel = 0.7f;
                _man.stallLevel = 0.8f;
                _man.autoRecovery = true;
            }
            OrbitCamera cam = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            if (cam != null)
            {
                cam.yaw = SimEnvironment.DefaultCamYaw;
                cam.pitch = SimEnvironment.DefaultCamPitch;
                cam.distance = SimEnvironment.DefaultCamDistance;
                cam.target = SimEnvironment.DefaultCamTarget;
            }
        }

        /// <summary>Beden, harness, renk ve kask seçimleri; özellikler kutusunun üstünde durur.</summary>
        void DrawSelections()
        {
            GUILayout.Label(L.T("Kanat bedeni"), _head);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < Enzo3Data.Sizes.Length; i++)
            {
                bool on = (int)_wing.size == i;
                bool now = GUILayout.Toggle(on, Enzo3Data.Sizes[i].name, GUI.skin.button);
                if (now && !on) _wing.SetSize((Enzo3Size)i);
            }
            GUILayout.EndHorizontal();

            GUILayout.Label(L.T("Harness bedeni (Genie Race 5)"), _head);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < GenieRace5Data.Sizes.Length; i++)
            {
                bool on = (int)_wing.harnessSize == i;
                bool now = GUILayout.Toggle(on, GenieRace5Data.Sizes[i].name, GUI.skin.button);
                if (now && !on) _wing.harnessSize = (GenieRace5Size)i;
            }
            GUILayout.EndHorizontal();

            // ---- Renk ----
            GUILayout.Space(6f);
            GUILayout.Label(L.T("Renk  ") + _wing.ColourReference, _head);
            _wing.zone1 = SwatchRow(OzoneColours.Zone1, OzoneColours.GetZone1(_wing.zone1).code);
            _wing.zone2 = SwatchRow(OzoneColours.Zone2, OzoneColours.GetZone2(_wing.zone2).code);

            GUILayout.Label(L.T("Kask rengi"), _head);
            _wing.helmet = SwatchRow(OzoneColours.Helmet, OzoneColours.GetHelmet(_wing.helmet).code);

            GUILayout.Label(L.T("Yedek paraşüt rengi"), _head);
            _wing.reserveColour = SwatchRow(OzoneColours.Reserve, OzoneColours.GetReserve(_wing.reserveColour).code);
            GUILayout.Space(8f);
        }

        /// <summary>Sağ üst köşe: pilotun o an uyguladığı sol / sağ fren seviyesi.</summary>
        void DrawBrakeHud(float screenW)
        {
            const float w = 150f, h = 206f;
            Rect box = new Rect(screenW - w - 10f, 10f, w, h);
            GUI.Box(box, GUIContent.none, _box);
            GUI.Label(new Rect(box.x + 8f, box.y + 4f, w - 16f, 20f),
                _wing.BHandleMode > 0.5f ? L.T("Pilot B kolon çekişi") : L.T("Pilot freni"), _head);
            DrawBrakeBar(new Rect(box.x + 22f, box.y + 28f, 40f, 76f), L.T("Sol"), _wing.leftBrake);
            DrawBrakeBar(new Rect(box.x + w - 62f, box.y + 28f, 40f, 76f), L.T("Sağ"), _wing.rightBrake);

            // Ağırlık kaydırma: ortadan sola / sağa dolan yatay çubuk.
            float ws = Mathf.Clamp(_wing.WeightShift, -1f, 1f);
            Rect bar = new Rect(box.x + 14f, box.y + 132f, w - 28f, 10f);
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = new Color(0.95f, 0.75f, 0.20f);
            float half = bar.width * 0.5f;
            float fill = half * Mathf.Abs(ws);
            GUI.DrawTexture(new Rect(ws < 0f ? bar.center.x - fill : bar.center.x, bar.y, fill, bar.height),
                Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(bar.center.x - 1f, bar.y - 2f, 2f, bar.height + 4f), Texture2D.whiteTexture);
            GUI.color = old;
            string wsText = Mathf.Abs(ws) < 0.03f ? L.T("Ağırlık ortada")
                : L.T("Ağırlık ") + (ws < 0f ? L.T("sola") : L.T("sağa")) + " %" + Mathf.RoundToInt(Mathf.Abs(ws) * 100f);
            GUI.Label(new Rect(box.x + 14f, bar.yMax + 2f, w - 28f, 20f), wsText, _small);

            // Hızlandırıcı: soldan sağa dolan yatay çubuk; ince çizgi sertifika hızı (100 / 140 mm).
            float sb = Mathf.Clamp01(_wing.speedBar);
            Rect sbar = new Rect(box.x + 14f, box.y + 168f, w - 28f, 10f);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(sbar, Texture2D.whiteTexture);
            GUI.color = new Color(0.30f, 0.65f, 1f);
            GUI.DrawTexture(new Rect(sbar.x, sbar.y, sbar.width * sb, sbar.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(sbar.x + sbar.width * (Enzo3Data.CertifiedSpeedTravelMm / Enzo3Data.SpeedTravelMm), sbar.y - 2f, 1f, sbar.height + 4f), Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(new Rect(box.x + 14f, sbar.yMax + 2f, w - 28f, 20f), L.T("Hızlandırıcı") + " %" + Mathf.RoundToInt(sb * 100f), _small);
        }

        void DrawBrakeBar(Rect r, string label, float value)
        {
            value = Mathf.Clamp01(value);
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            // Fren aşağı çekilir: çubuk yukarıdan aşağı dolar.
            GUI.color = Color.Lerp(new Color(0.35f, 0.85f, 0.45f), new Color(0.95f, 0.30f, 0.20f), value);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, r.height * value), Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(new Rect(r.x - 14f, r.yMax + 2f, r.width + 28f, 20f),
                label + " %" + Mathf.RoundToInt(value * 100f), _small);
        }

        void DrawManeuvers()
        {
            if (_man == null)
            {
                _man = GetComponent<WingManeuvers>();
                if (_man == null) return;
            }
            if (_sim != null)
            {
                // ---- Yedek paraşüt ve ana kanadı bırakma: yan yana ----
                GUILayout.Space(4f);
                Color resBg = GUI.backgroundColor;
                GUILayout.BeginHorizontal();
                GUI.backgroundColor = _sim.ReserveDeployed ? new Color(0.6f, 0.6f, 0.6f) : new Color(1f, 0.35f, 0.25f);
                GUI.enabled = _sim.running && !_sim.ReserveDeployed;
                if (GUILayout.Button(_sim.ReserveDeployed ? L.T("Yedek atıldı") : L.T("YEDEK AT"), GUILayout.Height(26f)))
                    _sim.DeployReserve();
                // Ana kanat yalnızca yedek açıldıktan sonra bırakılabilir (öncesinde düğme pasiftir).
                GUI.enabled = _sim.running && _sim.ReserveDeployed && _sim.ReserveOpen >= 0.9f && !_sim.MainReleased;
                GUI.backgroundColor = _sim.MainReleased ? new Color(0.6f, 0.6f, 0.6f) : new Color(1f, 0.62f, 0.25f);
                if (GUILayout.Button(_sim.MainReleased ? L.T("Kanat bırakıldı") : L.T("ANA KANADI AT"), GUILayout.Height(26f)))
                    _sim.ReleaseMain();
                GUILayout.EndHorizontal();
                GUI.enabled = true;
                GUI.backgroundColor = resBg;

                // ---- Hazır hareketler: frenleri sim yönetir ----
                GUILayout.Label(L.T("Hazır hareketler (sim yapar)"), _head);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(L.T("Wingover"))) _sim.StartAuto(FlightSim.AutoManeuver.Wingover);
                if (GUILayout.Button(L.T("Spiral"))) _sim.StartAuto(FlightSim.AutoManeuver.Spiral);
                if (GUILayout.Button(L.T("Spin"))) _sim.StartAuto(FlightSim.AutoManeuver.Spin);
                GUILayout.EndHorizontal();
                if (_sim.Auto != FlightSim.AutoManeuver.None)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(_sim.AutoStatus ?? "", _small);
                    if (GUILayout.Button(L.T("İptal"), GUILayout.Width(52f))) _sim.CancelAuto();
                    GUILayout.EndHorizontal();
                }
            }

            // ---- Kapanma / stol: her tür tek satır (düğmeler + seviye sürgüsü) ----
            GUILayout.Label(L.T("Kapanma / stol simülasyonu"), _head);
            if (_sim == null || !_sim.running)
                _man.autoRecovery = GUILayout.Toggle(_man.autoRecovery, L.T(" Pilot kurtarma frenlerini uygulasın"));

            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Asimetrik"), _text, GUILayout.Width(66f));
            if (GUILayout.Button(L.T("Sol"), GUILayout.Width(40f))) _man.Trigger(ManeuverKind.AsymmetricLeft);
            if (GUILayout.Button(L.T("Sağ"), GUILayout.Width(40f))) _man.Trigger(ManeuverKind.AsymmetricRight);
            _man.asymmetricLevel = GUILayout.HorizontalSlider(_man.asymmetricLevel, 0.2f, 0.8f, GUILayout.Height(18f));
            GUILayout.Label("%" + (_man.asymmetricLevel * 100f).ToString("F0"), _text, GUILayout.Width(38f));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Önden"), _text, GUILayout.Width(66f));
            if (GUILayout.Button(L.T("Başlat"), GUILayout.Width(84f))) _man.Trigger(ManeuverKind.Frontal);
            _man.frontalLevel = GUILayout.HorizontalSlider(_man.frontalLevel, 0.2f, 1f, GUILayout.Height(18f));
            GUILayout.Label("%" + (_man.frontalLevel * 100f).ToString("F0"), _text, GUILayout.Width(38f));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("Stol"), _text, GUILayout.Width(66f));
            if (GUILayout.Button(L.T("Gir"), GUILayout.Width(34f))) _man.Trigger(ManeuverKind.FullStall);
            if (GUILayout.Button(L.T("Düzelt"), GUILayout.Width(46f))) _man.Recover();
            _man.stallLevel = GUILayout.HorizontalSlider(_man.stallLevel, 0.3f, 1f, GUILayout.Height(18f));
            GUILayout.Label("%" + (_man.stallLevel * 100f).ToString("F0"), _text, GUILayout.Width(38f));
            GUILayout.EndHorizontal();
        }

        float LevelRow(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label + L.T(" seviye"), _text, GUILayout.Width(110f));
            value = GUILayout.HorizontalSlider(value, min, max, GUILayout.Height(18f));
            GUILayout.Label("%" + (value * 100f).ToString("F0"), _text, GUILayout.Width(44f));
            GUILayout.EndHorizontal();
            return value;
        }

        void DrawProperties()
        {
            WingPhysicalProperties p = _wing.Properties;
            GenieRace5Spec hs = GenieRace5Data.Get(_wing.harnessSize);

            GUILayout.BeginVertical(_box, GUILayout.Width(PropsWidth));
            DrawSelections();
            // Beden bu karede değişmiş olabilir: özellikleri yeniden al.
            p = _wing.Properties;
            hs = GenieRace5Data.Get(_wing.harnessSize);
            // Saat ve hava en üstte (liste uzayınca panelin altı ekrana sığmıyordu).
            GUILayout.Label(L.T("Saat ve hava"), _head);
            // Başlangıç saati: "Simülatörü başlat" denince saat buna alınır (15 dakikalık adımlar). Mevsim temmuzdur.
            float startHour = Mathf.Round(HavaRow(L.T("Başlangıç saati"), AirModel.StartHour, 7f, 20f,
                Mathf.FloorToInt(AirModel.StartHour).ToString("00") + ":" + Mathf.RoundToInt((AirModel.StartHour % 1f) * 60f).ToString("00")) * 4f) / 4f;
            if (Mathf.Abs(startHour - AirModel.StartHour) > 1e-3f)
            {
                AirModel.StartHour = startHour;
                // Uçuş başlamadıysa güneş ve termikler hemen yeni saate göre görünsün.
                if (_sim == null || !_sim.running) AirModel.TimeOfDay = startHour;
            }
            AirModel.TimeOfDay = HavaRow(L.T("Saat (şu an)"), AirModel.TimeOfDay, 7f, 20f,
                Mathf.FloorToInt(AirModel.TimeOfDay).ToString("00") + ":" + Mathf.FloorToInt((AirModel.TimeOfDay % 1f) * 60f).ToString("00"));
            Row(L.T("Mevsim / termik"), L.T("temmuz") + "   %" + (AirModel.SolarFactor * 100f).ToString("F0") + L.T("   taban ") + (AirModel.CloudBaseAt(_wing.transform.position.x, _wing.transform.position.z) + SimEnvironment.SeaLevelM).ToString("F0") + " m");
            GUILayout.BeginHorizontal();
            AirModel.VarioSound = GUILayout.Toggle(AirModel.VarioSound, L.T(" Vario sesi"));
            AirModel.WindSound = GUILayout.Toggle(AirModel.WindSound, L.T(" Rüzgâr sesi"));
            GUILayout.EndHorizontal();
            // Yüzey ayrıntısı: en yüksekte bütün harita en keskin uydu görüntüsüyle (zoom 18) iner. Sonraki açılışta
            // geçerli olur; ilk açılışta indirme ve işleme uzun sürer (bir kez), ekran kartında ~700 MB yer tutar.
            bool hiNow = SatelliteTiles.NextQuality >= 1;
            bool hiNew = GUILayout.Toggle(hiNow, L.T(" Yüzey ayrıntısı en yüksek (uydu, bütün harita)"));
            if (hiNew != hiNow) SatelliteTiles.NextQuality = hiNew ? 1 : 0;
            if (SatelliteTiles.NextQuality != SatelliteTiles.Quality)
                GUILayout.Label(L.T("Yeniden başlatınca geçerli olur; ilk açılışta indirme uzun sürer."), _warn);

            // Kanat ve harness: yalnızca uçuşu ilgilendiren temel değerler.
            GUILayout.Space(4f);
            GUILayout.Label(L.T("Kanat  -  ") + Enzo3Data.ModelName + " " + p.sizeName, _head);
            Row(L.T("Alan"), p.specFlatAreaM2.ToString("F1") + L.T(" m² düz / ") + p.specProjectedAreaM2.ToString("F1") + L.T(" m² izd."));
            Row(L.T("Açıklık"), p.specFlatSpanM.ToString("F1") + L.T(" m düz / ") + p.specProjectedSpanM.ToString("F1") + L.T(" m izd."));
            Row(L.T("Ağırlık aralığı"), p.minFlightWeightKg.ToString("F0") + "-" + p.maxFlightWeightKg.ToString("F0") + L.T(" kg"));
            Row(L.T("Kanat yükü"), p.wingLoadingFlatKgM2.ToString("F2") + L.T(" kg/m² (düz)"));
            Row(L.T("Hızlandırıcı"), (_wing.speedBar * Enzo3Data.SpeedTravelMm).ToString("F0") + " / "
                                + Enzo3Data.SpeedTravelMm.ToString("F0") + L.T(" mm"));

            GUILayout.Space(4f);
            GUILayout.Label(L.T("Harness  -  ") + GenieRace5Data.ModelName + " " + hs.name, _head);
            Row(L.T("Pilot boyu"), (_wing.harnessSize == GenieRace5Size.XS
                ? "< " + hs.pilotMaxCm.ToString("F0")
                : hs.pilotMinCm.ToString("F0") + "-" + hs.pilotMaxCm.ToString("F0")) + L.T(" cm"));
            Row(L.T("Ağırlık"), hs.weightKg.ToString("F2") + L.T(" kg"));

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            _wing.showLines = GUILayout.Toggle(_wing.showLines, L.T(" Hatları göster"));
            _wing.showPilot = GUILayout.Toggle(_wing.showPilot, L.T(" Pilotu göster"));
            GUILayout.EndHorizontal();
            _wing.whiteLowerSurface = GUILayout.Toggle(_wing.whiteLowerSurface, L.T(" Alt yüzey beyaz"));
            GUILayout.BeginHorizontal();
            _wing.flipRightText = GUILayout.Toggle(_wing.flipRightText, L.T(" Sağ uç yazısını çevir"));
            _wing.flipLeftText = GUILayout.Toggle(_wing.flipLeftText, L.T(" Sol uç yazısını çevir"));
            GUILayout.EndHorizontal();
            GUILayout.Label(L.T("Fare: sol tuş = kaydır, sağ tuş = döndür, tekerlek = yakınlaş"), _small);
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint) _propsRect = GUILayoutUtility.GetLastRect();
        }

        float HavaRow(string label, float value, float min, float max, string shown)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _small, GUILayout.Width(86f));
            float v = GUILayout.HorizontalSlider(value, min, max, GUILayout.Height(18f));
            GUILayout.Label(shown, _small, GUILayout.Width(62f));
            GUILayout.EndHorizontal();
            // Sürgüye dokunulmadıysa değeri aynen bırak (saat kendi kendine akıyor).
            return Mathf.Abs(v - value) > 1e-4f ? v : value;
        }

        void Row(string key, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(key, _small, GUILayout.Width(118f));
            GUILayout.Label(value, _small);
            GUILayout.EndHorizontal();
        }

        float SliderRow(string label, float value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _text, GUILayout.Width(86f));
            value = GUILayout.HorizontalSlider(value, 0f, 1f, GUILayout.Height(18f));
            GUILayout.Label("%" + (value * 100f).ToString("F0"), _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            return value;
        }

        string SwatchRow(OzoneColour[] list, string selected)
        {
            string result = selected;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < list.Length; i++)
            {
                OzoneColour oc = list[i];
                bool on = oc.code == selected;
                Color oldBg = GUI.backgroundColor;
                Color oldContent = GUI.contentColor;
                GUI.backgroundColor = oc.color;
                float lum = 0.299f * oc.color.r + 0.587f * oc.color.g + 0.114f * oc.color.b;
                GUI.contentColor = lum > 0.55f ? Color.black : Color.white;
                if (GUILayout.Button(on ? "X" : "", _swatchStyle, GUILayout.Width(18f), GUILayout.Height(18f)))
                    result = oc.code;
                GUI.backgroundColor = oldBg;
                GUI.contentColor = oldContent;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            return result;
        }
    }
}
