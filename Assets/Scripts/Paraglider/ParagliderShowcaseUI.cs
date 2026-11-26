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
        [System.NonSerialized] bool _pinLeft, _pinRight;  // sağ tıkla sabitlenmiş çubuk

        [System.NonSerialized] Rect _panelRect, _propsRect;
        ParagliderWing _wing;
        [System.NonSerialized] WingManeuvers _man;
        [System.NonSerialized] FlightSim _sim;
        [System.NonSerialized] GUIStyle _title, _head, _text, _small, _warn, _swatchStyle, _box;
        [System.NonSerialized] GUIStyle _hudBox, _hudValue, _hudUnit, _hudCap, _hudStatus;
        [System.NonSerialized] Texture2D _swatch, _boxTex, _hudTex;
        [System.NonSerialized] bool _stylesReady;

        void Awake()
        {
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
            _hudTex = new Texture2D(1, 1);
            _hudTex.SetPixel(0, 0, new Color(0.04f, 0.06f, 0.09f, 0.42f));
            _hudTex.Apply();
            _hudBox = new GUIStyle(GUI.skin.box);
            _hudBox.normal.background = _hudTex;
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
                return;
            }
            if (_ringTex == null) _ringTex = CircleTexture(128, true);
            if (_knobTex == null) _knobTex = CircleTexture(64, false);
            const float rad = 62f;
            float cy = screenH - 96f - 16f - rad - 34f;
            Vector2 cl = new Vector2(screenW * 0.5f - 235f, cy);
            Vector2 cr = new Vector2(screenW * 0.5f + 235f, cy);
            Event e = Event.current;
            Vector2 mp = e.mousePosition;
            bool overL = (mp - cl).magnitude < rad * 1.25f, overR = (mp - cr).magnitude < rad * 1.25f;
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
            _stickHot = overL || overR || _dragStick != 0;

            DrawStick(cl, rad, _sim.StickLeft, "SOL FREN", _wing.leftBrake, _pinLeft, "W / S");
            DrawStick(cr, rad, _sim.StickRight, "SAĞ FREN", _wing.rightBrake, _pinRight, "↑ / ↓");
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
            GUI.Label(new Rect(c.x - rad, c.y + rad + 2f, rad * 2f, 16f), pinned ? "sabit (tıkla: bırak)" : keys, _hudCap);
        }

        /// <summary>Kontrolleri anlatan yardım penceresi (F1 ya da "Yardım" düğmesi).</summary>
        void DrawHelp(float screenW, float screenH)
        {
            const float w = 760f, h = 470f;
            Rect box = new Rect((screenW - w) * 0.5f, (screenH - h) * 0.5f, w, h);
            GUI.Box(box, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(box.x + 16f, box.y + 12f, w - 32f, h - 24f));
            GUILayout.BeginHorizontal();
            GUILayout.Label("Kontroller", _title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Kapat (F1)", GUILayout.Width(90f))) showHelp = false;
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();

            GUILayout.BeginVertical(GUILayout.Width(350f));
            GUILayout.Label("Gamepad", _head);
            HelpRow("Sol / sağ çubuk geri", "sol / sağ fren (ortada %8)");
            HelpRow("", "yarı çubuk ≈ %30, son kısım hızla %100");
            HelpRow("Çubuk ileri", "eller yukarı, fren %0");
            HelpRow("Sol çubuk sola, sağ çubuk sağa", "ağırlık kaydırma");
            HelpRow("Yön tuşu yukarı / aşağı", "hızlandırıcı artır / azalt");
            HelpRow("Yön tuşu sol / sağ", "kamerayı çevir");
            HelpRow("LT / RT", "kamera uzaklaş / yakınlaş");
            HelpRow("Start", "simülatörü başlat / durdur");
            HelpRow("Back", "başlangıç yüksekliğine dön");
            HelpRow("LB", "iki freni bırak");
            HelpRow("X / B", "soldan / sağdan kapanma");
            HelpRow("Y", "önden kapanma");
            HelpRow("RB", "stola gir");
            HelpRow("A", "düzelt");
            GUILayout.EndVertical();

            GUILayout.Space(20f);

            GUILayout.BeginVertical();
            GUILayout.Label("Gamepad yokken: klavye ve sanal çubuk", _head);
            HelpRow("S / W", "sol fren çek / eller yukarı");
            HelpRow("↓ / ↑", "sağ fren çek / eller yukarı");
            HelpRow("A,  →", "ağırlık sola (A), sağa (→)");
            HelpRow("Shift", "yarım girdi (%50)");
            HelpRow("E / Q", "hızlandırıcı artır / azalt");
            HelpRow("Boşluk", "simülatörü başlat / durdur");
            HelpRow("R", "başlangıç yüksekliğine dön");
            HelpRow("Sanal çubuk", "fareyle tut, aşağı çek = fren");
            HelpRow("Sağ tıkla bırak", "çubuğu olduğu yerde sabitle");
            GUILayout.Space(6f);
            GUILayout.Label("Her zaman", _head);
            HelpRow("Fare sol / sağ tuş", "kamerayı kaydır / döndür");
            HelpRow("Fare tekerleği", "yakınlaş / uzaklaş");
            HelpRow("Alt + Enter", "pencere / tam ekran");
            HelpRow("F1", "bu yardım");
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUILayout.Space(8f);
            GUILayout.Label("Termik: kırmızı sütunun içinde dönün; vario bip sesi tırmanmayı, sürekli alçak ton sert çöküşü "
                            + "bildirir. Spin: iki frenle yavaşlayın, sonra birini dibe çekin. Wingover: frenleri yaklaşık "
                            + "3 saniyede bir sağ-sol çekip bırakın.", _small);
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
            GUI.Box(box, GUIContent.none, _hudBox);

            bool run = _sim.running;
            float sink = _sim.SinkMs;
            Color warn = new Color(1f, 0.45f, 0.30f);
            // Hava hızı kanadın havaya göre hızıdır (rüzgârdan etkilenmez); yer hızı rüzgârla değişir:
            // karşı rüzgârda düşer, arka rüzgârda artar.
            HudCell(box, 0, cell, "HAVA HIZI", run ? _sim.AirSpeedKmh.ToString("F0") : "–", "km/h", Color.white);
            float gs = _sim.GroundSpeedKmh;
            HudCell(box, 1, cell, "YER HIZI", run ? gs.ToString("F0") : "–", "km/h",
                run && gs < 12f ? warn : new Color(0.35f, 0.85f, 1f));
            // Düşüş aşağı yönde pozitiftir; tırmanırken "+" ile gösterilir.
            HudCell(box, 2, cell, sink < -0.05f ? "TIRMANMA" : "DÜŞÜŞ",
                run ? (sink < -0.05f ? "+" : "") + Mathf.Abs(sink).ToString("F1") : "–", "m/s",
                sink > 5f ? warn : sink < -0.05f ? new Color(0.55f, 1f, 0.60f) : Color.white);
            HudCell(box, 3, cell, "SÜZÜLÜŞ (YER)", run && _sim.GlideRatio > 0.05f ? _sim.GlideRatio.ToString("F1") : "–", "", Color.white);
            float agl = _sim.HeightAboveGround;
            HudCell(box, 4, cell, "İRTİFA (DENİZ)", _sim.AltitudeAsl.ToString("F0"), "m", Color.white);
            HudCell(box, 5, cell, "YERDEN", agl.ToString("F0"), "m", run && agl < 50f ? warn : Color.white);
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.18f);
            for (int i = 1; i < 6; i++)
                GUI.DrawTexture(new Rect(box.x + cell * i, box.y + 12f, 1f, 52f), Texture2D.whiteTexture);
            GUI.color = old;
            // Alt satır: saat, rüzgâr, bulut tabanı, yer hızı.
            int hh = Mathf.FloorToInt(AirModel.TimeOfDay);
            int mm = Mathf.FloorToInt((AirModel.TimeOfDay - hh) * 60f);
            string info = hh.ToString("00") + ":" + mm.ToString("00")
                          + "   rüzgâr " + (run ? _sim.WindFromDegHere : AirModel.WindFromDeg).ToString("F0") + "° " + (run ? _sim.WindKmhHere : AirModel.WindKmh).ToString("F0") + " km/h"
                          + "   bulut tabanı " + (AirModel.CloudBase + SimEnvironment.SeaLevelM).ToString("F0") + " m"
                          + "   termik gücü %" + (AirModel.SolarFactor * AirModel.ThermalGain * 100f).ToString("F0");
            GUI.Label(new Rect(box.x, box.y + 70f, w, 20f), info, _hudCap);

            string status = null;
            Color sc = warn;
            if (run)
            {
                if (_sim.Stalled) status = "STOL";
                else if (_sim.Spinning) status = "SPİN";
                else if (_sim.StallProgress > 0.05f) { status = "STOLA %" + (_sim.StallProgress * 100f).ToString("F0"); sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.SpinWarning > 0.03f) { status = "TEK TARAF KOPUYOR %" + (_sim.SpinWarning * 100f).ToString("F0") + "  -  freni bırak"; sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.Spiral > 0.35f) { status = "SPİRAL"; sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.CloudDensity > 0.15f) { status = "BULUT İÇİNDE"; sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.Turbulence > 0.5f) { status = "TÜRBÜLANS"; sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.AirLiftMs > 1.0f) { status = "TERMİK  +" + _sim.AirLiftMs.ToString("F1") + " m/s hava"; sc = new Color(0.55f, 1f, 0.60f); }
            }
            else if (_sim.Landed)
            {
                bool hard = _sim.LandingSinkMs > 2.2f;
                status = (_sim.LandingSinkMs > 5f ? "ÇOK SERT İNİŞ" : hard ? "SERT İNİŞ" : "YUMUŞAK İNİŞ")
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

        /// <summary>
        /// Üst ortada rüzgâr göstergesi: daire kanadın burnuna göredir (yukarı = uçuş yönü). Ok rüzgârın
        /// estiği yönü gösterir (hava okun ucuna doğru akar); kırmızı çentik kuzeydir.
        /// </summary>
        void DrawWindIndicator(float screenW)
        {
            const float w = 168f, h = 150f;
            Rect box = new Rect(screenW * 0.5f - w - 4f, 10f, w, h);
            GUI.Box(box, GUIContent.none, _hudBox);
            GUI.Label(new Rect(box.x, box.y + 3f, w, 16f), "RÜZGÂR", _hudCap);
            float heading = _wing.transform.eulerAngles.y;
            bool live = _sim != null && _sim.running;
            float fromDeg = live ? _sim.WindFromDegHere : AirModel.WindFromDeg;
            float rel = Mathf.Repeat(fromDeg + 180f - heading + 180f, 360f) - 180f;   // okun dönüşü
            Vector2 c = new Vector2(box.center.x, box.y + 66f);
            const float r = 40f;
            Color old = GUI.color;
            Matrix4x4 m = GUI.matrix;
            // Daire: 36 kısa çizgi
            GUI.color = new Color(1f, 1f, 1f, 0.35f);
            for (int i = 0; i < 36; i++)
            {
                RotateGui(m, i * 10f, c);
                GUI.DrawTexture(new Rect(c.x - 2.5f, c.y - r - 1f, 5f, 1.5f), Texture2D.whiteTexture);
            }
            GUI.matrix = m;
            // Burun işareti (yukarı) ve kuzey çentiği
            GUI.color = new Color(1f, 1f, 1f, 0.8f);
            GUI.DrawTexture(new Rect(c.x - 1f, c.y - r - 7f, 2f, 7f), Texture2D.whiteTexture);
            RotateGui(m, -heading, c);
            GUI.color = new Color(1f, 0.35f, 0.30f);
            GUI.DrawTexture(new Rect(c.x - 2f, c.y - r - 2f, 4f, 9f), Texture2D.whiteTexture);
            GUI.matrix = m;
            // Ok: gövde + uç (hava okun ucuna doğru akar)
            bool calm = AirModel.WindKmh < 0.5f;
            if (!calm)
            {
                RotateGui(m, rel, c);
                GUI.color = new Color(0.35f, 0.85f, 1f);
                GUI.DrawTexture(new Rect(c.x - 2.5f, c.y - 18f, 5f, 48f), Texture2D.whiteTexture);
                for (int i = 0; i < 12; i++)
                {
                    float hw = 1f + i * 1.15f;
                    GUI.DrawTexture(new Rect(c.x - hw, c.y - 32f + i * 1.4f, 2f * hw, 1.5f), Texture2D.whiteTexture);
                }
                GUI.matrix = m;
            }
            GUI.color = old;
            float kmh = _sim != null && _sim.running ? _sim.WindKmhHere : AirModel.WindKmh;
            float cr = Mathf.Cos(rel * Mathf.Deg2Rad), sr = Mathf.Sin(rel * Mathf.Deg2Rad);
            string side = calm ? "sakin" : cr > 0.7f ? "arkadan" : cr < -0.7f ? "karşıdan" : sr > 0f ? "soldan" : "sağdan";
            _hudStatus.normal.textColor = new Color(0.35f, 0.85f, 1f);
            GUI.Label(new Rect(box.x, box.y + 110f, w, 20f), kmh.ToString("F0") + " km/h  " + side, _hudStatus);
            GUI.Label(new Rect(box.x, box.y + 129f, w, 16f), fromDeg.ToString("F0") + "° yönünden"
                + (live && _sim.GustKmh > 3f ? "   DARBE " + _sim.GustKmh.ToString("F0") : ""), _hudCap);
        }

        /// <summary>
        /// Rüzgâr göstergesinin sağında termik radarı: daire kanadın burnuna göredir (yukarı = uçuş yönü),
        /// kenarı 600 m'dir. Kırmızı nokta, en son içinde uçulan termiğin eksenini pilotun o anki
        /// yüksekliğinde gösterir (termik rüzgârla yattığı için yer irtifaya göre değişir).
        /// </summary>
        void DrawThermalRadar(float screenW)
        {
            const float w = 168f, h = 150f, range = 600f;
            Rect box = new Rect(screenW * 0.5f + 4f, 10f, w, h);
            GUI.Box(box, GUIContent.none, _hudBox);
            GUI.Label(new Rect(box.x, box.y + 3f, w, 16f), "SON TERMİK", _hudCap);
            Vector2 c = new Vector2(box.center.x, box.y + 66f);
            const float r = 40f;
            Color old = GUI.color;
            Matrix4x4 m = GUI.matrix;
            GUI.color = new Color(1f, 1f, 1f, 0.35f);
            for (int i = 0; i < 36; i++)
            {
                RotateGui(m, i * 10f, c);
                GUI.DrawTexture(new Rect(c.x - 2.5f, c.y - r - 1f, 5f, 1.5f), Texture2D.whiteTexture);
                if (i % 2 == 0) GUI.DrawTexture(new Rect(c.x - 1.5f, c.y - r * 0.5f, 3f, 1f), Texture2D.whiteTexture);
            }
            GUI.matrix = m;
            // Pilot: ortada, burnu yukarı bakan küçük işaret
            GUI.color = new Color(1f, 1f, 1f, 0.9f);
            GUI.DrawTexture(new Rect(c.x - 1f, c.y - 7f, 2f, 10f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - 5f, c.y - 1f, 10f, 2f), Texture2D.whiteTexture);

            Thermal t = _sim != null ? _sim.LastThermal : null;
            string line1 = "henüz termik yok", line2 = "bir termiğe girince işaretlenir";
            Color tc = new Color(1f, 1f, 1f, 0.7f);
            if (t != null)
            {
                Vector3 p = _wing.transform.position;
                float top = Mathf.Max(200f, AirModel.CloudBase - t.source.y);
                float zrel = Mathf.Clamp(p.y - t.source.y, 0f, top);
                Vector3 axis = AirModel.Center(t, zrel);
                float dx = axis.x - p.x, dz = axis.z - p.z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                float bearing = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg - _wing.transform.eulerAngles.y;
                float rad = AirModel.RadiusAt(t, zrel);
                bool inside = dist < rad;
                float now = t.strength * AirModel.SolarFactor * t.activity * AirModel.ThermalGain;
                // Termiğin çapı (soluk) ve ekseni (parlak nokta)
                float pr = Mathf.Min(1f, dist / range) * r;
                RotateGui(m, bearing, c);
                float size = Mathf.Clamp(rad / range * r * 2f, 6f, 30f);
                GUI.color = new Color(1f, 0.25f, 0.20f, 0.30f);
                GUI.DrawTexture(new Rect(c.x - size * 0.5f, c.y - pr - size * 0.5f, size, size), Texture2D.whiteTexture);
                GUI.color = dist > range ? new Color(1f, 0.55f, 0.45f) : new Color(1f, 0.25f, 0.20f);
                GUI.DrawTexture(new Rect(c.x - 3.5f, c.y - pr - 3.5f, 7f, 7f), Texture2D.whiteTexture);
                GUI.matrix = m;
                tc = inside ? new Color(0.55f, 1f, 0.60f) : new Color(1f, 0.55f, 0.45f);
                line1 = inside ? "içindesiniz  " + dist.ToString("F0") + " m" : dist.ToString("F0") + " m uzakta";
                line2 = now > 0.4f ? "çekirdek +" + now.ToString("F1") + " m/s" : "termik söndü";
            }
            GUI.color = old;
            _hudStatus.normal.textColor = tc;
            GUI.Label(new Rect(box.x, box.y + 110f, w, 20f), line1, _hudStatus);
            GUI.Label(new Rect(box.x, box.y + 129f, w, 16f), line2, _hudCap);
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

            float scale = Mathf.Max(1f, Screen.height / 900f);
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
                if (GUI.Button(new Rect(10f, 10f, 80f, 26f), "Panel")) showPanel = true;
                if (GUI.Button(new Rect(96f, 10f, 64f, 26f), "Çıkış")) Quit();
                if (GUI.Button(new Rect(166f, 10f, 70f, 26f), "Yardım")) showHelp = !showHelp;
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

        void DrawControls()
        {
            GUILayout.BeginVertical(_box, GUILayout.Width(PanelWidth));

            GUILayout.BeginHorizontal();
            GUILayout.Label(Enzo3Data.ModelName, _title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Yardım", GUILayout.Width(50f))) showHelp = !showHelp;
            if (GUILayout.Button("Gizle", GUILayout.Width(42f))) showPanel = false;
            Color quitBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(1f, 0.55f, 0.50f);
            if (GUILayout.Button("Çıkış", GUILayout.Width(42f))) Quit();
            GUI.backgroundColor = quitBg;
            GUILayout.EndHorizontal();

            // ---- Simülatör ----
            if (_sim != null)
            {
                Color oldBg = GUI.backgroundColor;
                GUI.backgroundColor = _sim.running ? new Color(1f, 0.45f, 0.35f) : new Color(0.45f, 1f, 0.55f);
                if (GUILayout.Button(_sim.running ? "Simülatörü durdur" : "Simülatörü başlat", GUILayout.Height(30f)))
                    _sim.Toggle();
                GUI.backgroundColor = oldBg;
                // Uçuş değerleri (hız, düşüş, süzülüş, yükseklik) ekranın altındaki göstergededir.
                string simText = _sim.running
                    ? "Uçuşta. Değerler ekranın altındaki göstergede."
                    : _sim.Landed ? (_sim.LandingSinkMs > 5f ? "ÇOK SERT İNİŞ" : _sim.LandingSinkMs > 2.2f ? "Sert iniş" : "Yumuşak iniş")
                        + " (düşüş " + _sim.LandingSinkMs.ToString("F1") + " m/s, hız " + _sim.LandingSpeedKmh.ToString("F0")
                        + " km/h). Başlatınca " + SimEnvironment.StartHeightAboveGround.ToString("F0") + " m yükseklikten devam eder."
                    : "Durdu.";
                GUILayout.Label(simText, _small);
                // Başlangıç yüksekliği: sürgü karesel, alçak değerlerde ince ayar verir. Değişince kanat oraya konur.
                GUILayout.BeginHorizontal();
                GUILayout.Label("Yükseklik", _text, GUILayout.Width(70f));
                float hMin = SimEnvironment.MinStartHeight, hMax = SimEnvironment.MaxStartHeight;
                float hT = Mathf.Sqrt(Mathf.Clamp01((SimEnvironment.StartHeightAboveGround - hMin) / (hMax - hMin)));
                float hNew = GUILayout.HorizontalSlider(hT, 0f, 1f, GUILayout.Height(18f));
                GUILayout.Label(SimEnvironment.StartHeightAboveGround.ToString("F0") + " m", _text, GUILayout.Width(56f));
                GUILayout.EndHorizontal();
                if (Mathf.Abs(hNew - hT) > 0.0005f)
                {
                    float h = hMin + (hMax - hMin) * hNew * hNew;
                    h = Mathf.Round(h / 10f) * 10f;
                    SimEnvironment.StartHeightAboveGround = Mathf.Clamp(h, hMin, hMax);
                    if (_man != null) _man.ResetHeight();
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label("Hassasiyet", _text, GUILayout.Width(70f));
                _sim.response = GUILayout.HorizontalSlider(_sim.response, 0.4f, 1.6f, GUILayout.Height(18f));
                GUILayout.Label("%" + (_sim.response * 100f).ToString("F0"), _text, GUILayout.Width(56f));
                GUILayout.EndHorizontal();
                GUILayout.Label(_sim.GamepadPresent ? "Gamepad bağlı" : "Gamepad yok: ekrandaki sanal çubuklar ve klavye etkin", _small);
            }

            // ---- Hava ----
            GUILayout.Label("Hava", _head);
            AirModel.ShowThermals = GUILayout.Toggle(AirModel.ShowThermals, " Termikleri göster (kırmızı)");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Termik/türb.", _text, GUILayout.Width(86f));
            AirModel.Intensity = Mathf.Round(GUILayout.HorizontalSlider(AirModel.Intensity, 0f, 1f, GUILayout.Height(18f)) * 20f) / 20f;
            GUILayout.Label("%" + (AirModel.Intensity * 100f).ToString("F0"), _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Rüzgâr", _text, GUILayout.Width(86f));
            AirModel.WindKmh = Mathf.Round(GUILayout.HorizontalSlider(AirModel.WindKmh, 0f, 40f, GUILayout.Height(18f)));
            GUILayout.Label(AirModel.WindKmh.ToString("F0") + " km/h", _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Rüzgâr yönü", _text, GUILayout.Width(86f));
            AirModel.WindFromDeg = Mathf.Round(GUILayout.HorizontalSlider(AirModel.WindFromDeg, 0f, 355f, GUILayout.Height(18f)) / 5f) * 5f;
            GUILayout.Label(AirModel.WindFromDeg.ToString("F0") + "°", _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Darbe", _text, GUILayout.Width(86f));
            AirModel.Gustiness = Mathf.Round(GUILayout.HorizontalSlider(AirModel.Gustiness, 0f, 1f, GUILayout.Height(18f)) * 20f) / 20f;
            GUILayout.Label("%" + (AirModel.Gustiness * 100f).ToString("F0"), _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            GUILayout.Label(AirModel.Intensity > 0.5f
                ? "Sert hava: termik kenarında ve lee tarafta kapanma olur."
                : AirModel.Intensity < 0.05f ? "Sakin hava: termik zayıf, türbülans yok."
                : "Normal gün: kapanma yok.", AirModel.Intensity > 0.5f ? _warn : _small);

            // ---- Kontroller ----
            // Gamepad bağlıyken frenler ve hızlandırıcı gamepad'dedir; bu bölüm gösterilmez.
            // Gamepad yokken uçuşta frenler sanal çubuklarla / klavyeyle verilir; sürgüler yalnızca dururken görünür.
            if (_sim == null || !_sim.GamepadPresent)
            {
                GUILayout.Label("Kontroller", _head);
                bool onB = _wing.speedBar > 0.02f;
                if (_sim == null || !_sim.running)
                {
                    _wing.leftBrake = SliderRow(onB ? "Sol B kolon" : "Sol fren", _wing.leftBrake);
                    _wing.rightBrake = SliderRow(onB ? "Sağ B kolon" : "Sağ fren", _wing.rightBrake);
                }
                _wing.speedBar = SliderRow("Hızlandırıcı", _wing.speedBar);
                GUILayout.Label(_sim != null && _sim.running
                    ? "Frenler: ekrandaki çubuklar ya da klavye (F1: yardım)"
                    : onB ? "Eller B tutamağında + ağırlık kaydırma" : "Eller frenlerde + ağırlık kaydırma", _small);
            }

            WingPhysicalProperties p = _wing.Properties;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Toplam ağırlık", _text, GUILayout.Width(100f));
            _wing.flightWeightKg = Mathf.Round(GUILayout.HorizontalSlider(_wing.flightWeightKg, 70f, 140f, GUILayout.Height(18f)));
            GUILayout.Label(_wing.flightWeightKg.ToString("F0") + " kg", _text, GUILayout.Width(52f));
            GUILayout.EndHorizontal();
            GUILayout.Label(p.sizeName + " beden: " + p.minFlightWeightKg.ToString("F0") + " - " + p.maxFlightWeightKg.ToString("F0")
                            + " kg   (üst limit " + p.maxFlightWeightKg.ToString("F0") + " kg)", p.withinWeightRange ? _small : _warn);

            DrawManeuvers();

            GUILayout.Space(8f);
            if (GUILayout.Button(showProperties ? "Beden, renk ve özellikleri gizle" : "Beden, renk ve özellikleri göster"))
                showProperties = !showProperties;

            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint) _panelRect = GUILayoutUtility.GetLastRect();
        }

        /// <summary>Beden, harness, renk ve kask seçimleri; özellikler kutusunun üstünde durur.</summary>
        void DrawSelections()
        {
            GUILayout.Label("Kanat bedeni", _head);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < Enzo3Data.Sizes.Length; i++)
            {
                bool on = (int)_wing.size == i;
                bool now = GUILayout.Toggle(on, Enzo3Data.Sizes[i].name, GUI.skin.button);
                if (now && !on) _wing.SetSize((Enzo3Size)i);
            }
            GUILayout.EndHorizontal();

            GUILayout.Label("Harness bedeni (Genie Race 5)", _head);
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
            GUILayout.Label("Renk  " + _wing.ColourReference, _head);
            _wing.zone1 = SwatchRow(OzoneColours.Zone1, OzoneColours.GetZone1(_wing.zone1).code);
            _wing.zone2 = SwatchRow(OzoneColours.Zone2, OzoneColours.GetZone2(_wing.zone2).code);

            GUILayout.Label("Kask rengi", _head);
            _wing.helmet = SwatchRow(OzoneColours.Helmet, OzoneColours.GetHelmet(_wing.helmet).code);
            GUILayout.Space(8f);
        }

        /// <summary>Sağ üst köşe: pilotun o an uyguladığı sol / sağ fren seviyesi.</summary>
        void DrawBrakeHud(float screenW)
        {
            const float w = 150f, h = 172f;
            Rect box = new Rect(screenW - w - 10f, 10f, w, h);
            GUI.Box(box, GUIContent.none, _box);
            GUI.Label(new Rect(box.x + 8f, box.y + 4f, w - 16f, 20f),
                _wing.BHandleMode > 0.5f ? "Pilot B kolon çekişi" : "Pilot freni", _head);
            DrawBrakeBar(new Rect(box.x + 22f, box.y + 28f, 40f, 76f), "Sol", _wing.leftBrake);
            DrawBrakeBar(new Rect(box.x + w - 62f, box.y + 28f, 40f, 76f), "Sağ", _wing.rightBrake);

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
            string wsText = Mathf.Abs(ws) < 0.03f ? "Ağırlık ortada"
                : "Ağırlık " + (ws < 0f ? "sola" : "sağa") + " %" + Mathf.RoundToInt(Mathf.Abs(ws) * 100f);
            GUI.Label(new Rect(box.x + 14f, bar.yMax + 2f, w - 28f, 20f), wsText, _small);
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
            // ---- Hazır hareketler: frenleri sim yönetir ----
            if (_sim != null)
            {
                GUILayout.Space(6f);
                GUILayout.Label("Hazır hareketler (sim yapar)", _head);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Wingover")) _sim.StartAuto(FlightSim.AutoManeuver.Wingover);
                if (GUILayout.Button("Spiral")) _sim.StartAuto(FlightSim.AutoManeuver.Spiral);
                if (GUILayout.Button("Spin")) _sim.StartAuto(FlightSim.AutoManeuver.Spin);
                GUILayout.EndHorizontal();
                if (_sim.Auto != FlightSim.AutoManeuver.None)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(_sim.AutoStatus ?? "", _small);
                    if (GUILayout.Button("İptal", GUILayout.Width(52f))) _sim.CancelAuto();
                    GUILayout.EndHorizontal();
                }
                else
                    GUILayout.Label("Simülatör kapalıysa başlatır. Çubuğu çekerseniz kontrol size geçer.", _small);
            }

            GUILayout.Space(6f);
            GUILayout.Label("Kapanma / stol simülasyonu", _head);
            if (_sim != null && _sim.running)
                GUILayout.Label("Simülatörde kurtarma sizde: frenlerle düzeltin.", _small);
            else
                _man.autoRecovery = GUILayout.Toggle(_man.autoRecovery, " Pilot kurtarma frenlerini uygulasın");

            _man.asymmetricLevel = LevelRow("Asimetrik", _man.asymmetricLevel, 0.2f, 0.8f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Soldan kapanma")) _man.Trigger(ManeuverKind.AsymmetricLeft);
            if (GUILayout.Button("Sağdan kapanma")) _man.Trigger(ManeuverKind.AsymmetricRight);
            GUILayout.EndHorizontal();

            _man.frontalLevel = LevelRow("Önden", _man.frontalLevel, 0.2f, 1f);
            if (GUILayout.Button("Önden kapanma")) _man.Trigger(ManeuverKind.Frontal);

            _man.stallLevel = LevelRow("Stol", _man.stallLevel, 0.3f, 1f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Stola gir")) _man.Trigger(ManeuverKind.FullStall);
            if (GUILayout.Button("Düzelt", GUILayout.Width(70f))) _man.Recover();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            string state = _man.Current == ManeuverKind.None ? "normal uçuş"
                : _man.Current == ManeuverKind.Frontal ? "önden kapanma"
                : _man.Current == ManeuverKind.FullStall ? "stol"
                : _man.Current == ManeuverKind.AsymmetricLeft ? "sol asimetrik" : "sağ asimetrik";
            GUILayout.Label("Yükseklik " + _man.HeightAboveGround.ToString("F0") + " m   düşüş "
                            + _man.SinkRate.ToString("F1") + " m/s   " + state, _small);
            GUILayout.EndHorizontal();
            if (GUILayout.Button(SimEnvironment.StartHeightAboveGround.ToString("F0") + " m yüksekliğe dön")) _man.ResetHeight();
        }

        float LevelRow(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label + " seviye", _text, GUILayout.Width(110f));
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
            GUILayout.Label("Kanat  -  " + Enzo3Data.ModelName + " " + p.sizeName, _head);
            Row("Sertifika", "CCC");
            Row("Hücre sayısı", Enzo3Data.Cells.ToString());
            Row("Düz alan", p.specFlatAreaM2.ToString("F1") + " m²");
            Row("İzdüşüm alanı", p.specProjectedAreaM2.ToString("F1") + " m²");
            Row("Düz açıklık", p.specFlatSpanM.ToString("F1") + " m");
            Row("İzdüşüm açıklığı", p.specProjectedSpanM.ToString("F1") + " m");
            Row("En-boy oranı", Enzo3Data.FlatAspectRatio.ToString("F2") + " düz / " + Enzo3Data.ProjectedAspectRatio.ToString("F1") + " izd.");
            Row("Kök veter", p.specRootChordM.ToString("F2") + " m");
            Row("Kanat ağırlığı", p.gliderWeightKg.ToString("F1") + " kg");
            Row("Ağırlık aralığı", p.minFlightWeightKg.ToString("F0") + "-" + p.maxFlightWeightKg.ToString("F0") + " kg");
            Row("Kanat yükü", p.wingLoadingFlatKgM2.ToString("F2") + " kg/m² (düz)");
            Row("Hat yük limiti", p.lineLoadLimitKg.ToString("F1") + " kg");
            Row("İç hacim", p.canopyVolumeM3.ToString("F1") + " m³ (" + p.enclosedAirMassKg.ToString("F1") + " kg hava)");
            Row("Atalet (kg·m²)", "yunus " + p.inertiaPitch.ToString("F0") + " / yatış " + p.inertiaRoll.ToString("F0")
                                  + " / sapma " + p.inertiaYaw.ToString("F0"));
            Row("Hızlandırıcı", (_wing.speedBar * Enzo3Data.SpeedTravelMm).ToString("F0") + " / "
                                + Enzo3Data.SpeedTravelMm.ToString("F0") + " mm");

            GUILayout.Space(6f);
            GUILayout.Label("Harness  -  " + GenieRace5Data.ModelName + " " + hs.name, _head);
            Row("Pilot boyu", (_wing.harnessSize == GenieRace5Size.XS
                ? "< " + hs.pilotMaxCm.ToString("F0")
                : hs.pilotMinCm.ToString("F0") + "-" + hs.pilotMaxCm.ToString("F0")) + " cm");
            Row("Ağırlık", hs.weightKg.ToString("F2") + " kg");
            Row("Karabina mesafesi", hs.carabinerDistanceCm.ToString("F0") + " cm");
            Row("Oturak", hs.seatWidthCm.ToString("F0") + " x " + hs.seatLengthCm.ToString("F0") + " cm");
            Row("Kurtarma kabı", GenieRace5Data.RescueContainers + " x " + hs.rescueVolumeCm3.ToString("F0") + " cm³");
            Row("Balast", hs.ballastLitres.ToString("F1") + " L");
            Row("Koruyucu", GenieRace5Data.Protector);
            Row("Azami askı yükü", GenieRace5Data.MaxClipInWeightKg.ToString("F0") + " kg");

            GUILayout.Space(6f);
            GUILayout.Label("Hava", _head);
            AirModel.TimeOfDay = HavaRow("Saat", AirModel.TimeOfDay, 7f, 20f,
                Mathf.FloorToInt(AirModel.TimeOfDay).ToString("00") + ":" + Mathf.FloorToInt((AirModel.TimeOfDay % 1f) * 60f).ToString("00"));
            Row("Termik gücü", "%" + (AirModel.SolarFactor * 100f).ToString("F0") + "   bulut tabanı " + (AirModel.CloudBase + SimEnvironment.SeaLevelM).ToString("F0") + " m");
            AirModel.VarioSound = GUILayout.Toggle(AirModel.VarioSound, " Vario sesi");
            if (!string.IsNullOrEmpty(Atmosphere.SourceReport)) GUILayout.Label(Atmosphere.SourceReport, _small);
            GUILayout.Space(6f);
            _wing.showLines = GUILayout.Toggle(_wing.showLines, " Hatları göster");
            _wing.showPilot = GUILayout.Toggle(_wing.showPilot, " Pilotu göster");
            _wing.whiteLowerSurface = GUILayout.Toggle(_wing.whiteLowerSurface, " Alt yüzey beyaz");
            GUILayout.Label("Fare: sol tuş = kaydır, sağ tuş = döndür, tekerlek = yakınlaş", _small);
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
