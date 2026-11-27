using System;
using System.Collections.Generic;
using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Gözlükteki (VR) arayüz. Ekran arayüzü (IMGUI) gözlükte çizilmediği için aynı işlevler dünya uzayında,
    /// pilot koltuğuna bağlı üç parça olarak kurulur:
    ///  - Gösterge: bakış hattının altında, her zaman görünür (hızlar, vario, süzülüş, irtifa, frenler, durum).
    ///  - Menü: önde, kol mesafesinde dokunmatik düğmeler; parmak ucu düğmenin içinden geçince basılmış olur.
    ///    Dört sayfa: Uçuş, Hareketler, Hava, Kanat. Sol kumandada Y ya da iki eli bir saniye birleştirmek açar / kapatır.
    ///    Menü açıkken eller fren sayılmaz (frenler dinlenme konumuna döner).
    ///  - Harita: solda, gerçek uydu görüntüsü üstünde paraşütün yeri ve yönü, altında koordinatlar.
    /// Gözlük yokken hiçbir şey kurmaz. El ve kumanda bilgisi VRBridge üzerinden gelir (bu dosya XR paketlerine bağlı değildir).
    /// </summary>
    public class VRMenu : MonoBehaviour
    {
        const float PanelW = 0.62f, PanelH = 0.49f;
        const float Cols = 12f, Rows = 10f;
        const int FontPx = 48;
        const double Lat0 = 36.540, Lon0 = 29.150, MLat = 111132.0;

        class Cell
        {
            public int page;                // -1 = her sayfada (sekmeler), -2 = kokpit panelindeki düğme
            public Transform owner;         // hücrenin durduğu yüzey (menü ya da gösterge)
            public Func<string> label;
            public Action press;
            public Func<Color> colour;
            public bool repeat;             // basılı tutunca yinelenir (+ / -)
            public GameObject go;
            public Material mat;
            public TextMesh text;
            public string shown;
            public Rect local;              // panel yerel uzayında (metre)
            public float textH;
        }

        readonly List<Cell> _cells = new List<Cell>();
        Transform _root, _menu, _hud, _map, _arrow;
        Material _mapMat;
        Shader _shader;
        Font _font;
        bool _open, _wasRunning;
        int _page;
        float _labelT, _hudT;
        // Dokunma durumu: el (0 sol, 1 sağ) + 2 x yüzey (0 menü, 1 kokpit paneli).
        readonly bool[] _armed = new bool[4];
        readonly Cell[] _held = new Cell[4];
        readonly float[] _holdT = new float[4];
        readonly Cell[] _hover = new Cell[4];
        readonly Cell[] _dwell = new Cell[4];
        readonly float[] _dwellT = new float[4];
        readonly bool[] _dwellDone = new bool[4];
        readonly bool[] _pinchPrev = new bool[4];
        float _idleT;

        ParagliderWing _wing;
        FlightSim _sim;
        WingManeuvers _man;
        ParagliderShowcaseUI _ui;

        readonly TextMesh[] _hudCap = new TextMesh[6];
        readonly TextMesh[] _hudVal = new TextMesh[6];
        TextMesh _hudLine1, _hudLine2, _mapText, _mapMissing;

        static readonly Color Panel = new Color(0.05f, 0.07f, 0.10f, 1f);        // saydam değil: gözlükte arkası karışıyordu
        static readonly Color Button = new Color(0.17f, 0.23f, 0.31f, 1f);
        static readonly Color Plain = new Color(0f, 0f, 0f, 0f);
        static readonly Color TabOn = new Color(0.16f, 0.42f, 0.74f, 0.98f);
        static readonly Color Green = new Color(0.16f, 0.52f, 0.26f, 0.98f);
        static readonly Color Red = new Color(0.70f, 0.20f, 0.15f, 0.98f);
        static readonly Color Orange = new Color(0.72f, 0.42f, 0.12f, 0.98f);
        static readonly Color Grey = new Color(0.30f, 0.30f, 0.30f, 1f);
        static readonly Color Warn = new Color(1f, 0.45f, 0.30f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            GameObject go = new GameObject("VRMenu");
            DontDestroyOnLoad(go);
            go.AddComponent<VRMenu>();
        }

        // ------------------------------------------------------------------ yapı taşları

        Material NewMaterial(Color c)
        {
            if (_shader == null)
            {
                _shader = Resources.Load<Shader>("Paraglider/VRPanel");
                if (_shader == null) _shader = Shader.Find("ParaglidingSim/VRPanel");
                if (_shader == null) _shader = Shader.Find("Sprites/Default");
            }
            Material m = new Material(_shader);
            m.color = c;
            return m;
        }

        Material Quad(Transform parent, string name, Vector3 pos, float w, float h, Color c, int order)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(w, h, 1f);
            Renderer r = go.GetComponent<Renderer>();
            Material m = NewMaterial(c);
            r.sharedMaterial = m;
            r.sortingOrder = order;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return m;
        }

        TextMesh Text(Transform parent, string name, Vector3 pos, float height, TextAnchor anchor, Color c)
        {
            if (_font == null)
            {
                try { _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
                catch (Exception) { _font = null; }
                if (_font == null) _font = Font.CreateDynamicFontFromOSFont("Arial", FontPx);
            }
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.font = _font;
            tm.fontSize = FontPx;
            tm.characterSize = height / (FontPx * 0.1f);
            tm.anchor = anchor;
            tm.alignment = anchor == TextAnchor.MiddleLeft || anchor == TextAnchor.UpperLeft ? TextAlignment.Left : TextAlignment.Center;
            tm.color = c;
            tm.text = "";
            Renderer r = go.GetComponent<Renderer>();
            if (_font != null) r.sharedMaterial = _font.material;
            r.sortingOrder = 30;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return tm;
        }

        /// <summary>Menüye bir hücre ekler; konum ve ölçü ızgara biriminde (12 sütun x 9 satır, satır 0 sekmelerdir).</summary>
        Cell Add(int page, float x, float y, float w, float h, Func<string> label, Action press, Func<Color> colour, bool repeat)
        {
            Cell c = new Cell();
            c.page = page;
            c.label = label;
            c.press = press;
            c.colour = colour;
            c.repeat = repeat;
            float cw = PanelW / Cols, ch = PanelH / Rows;
            float cx = (x + w * 0.5f) * cw - PanelW * 0.5f;
            float cy = PanelH * 0.5f - (y + h * 0.5f) * ch;
            float sw = w * cw - 0.006f, sh = h * ch - 0.006f;
            c.local = new Rect(cx - sw * 0.5f, cy - sh * 0.5f, sw, sh);
            c.owner = _menu;
            c.go = new GameObject("Cell");
            c.go.transform.SetParent(_menu, false);
            c.go.transform.localPosition = new Vector3(cx, cy, 0f);
            c.mat = Quad(c.go.transform, "Bg", new Vector3(0f, 0f, -0.001f), sw, sh, press != null ? Button : Plain, 20);
            c.textH = press != null ? 0.0135f : 0.0125f;
            c.text = Text(c.go.transform, "Text", new Vector3(0f, 0f, -0.003f), c.textH, TextAnchor.MiddleCenter, Color.white);
            _cells.Add(c);
            return c;
        }

        /// <summary>Kokpit panelindeki (gösterge) düğme; konum ve ölçü gösterge yerel uzayında (metre).</summary>
        void HudBtn(float cx, float cy, float w, float h, Func<string> label, Action press, Func<Color> colour)
        {
            Cell c = new Cell();
            c.page = -2;
            c.owner = _hud;
            c.label = label;
            c.press = press;
            c.colour = colour;
            c.local = new Rect(cx - w * 0.5f, cy - h * 0.5f, w, h);
            c.go = new GameObject("HudCell");
            c.go.transform.SetParent(_hud, false);
            c.go.transform.localPosition = new Vector3(cx, cy, 0f);
            c.mat = Quad(c.go.transform, "Bg", new Vector3(0f, 0f, -0.001f), w, h, Button, 20);
            c.textH = 0.019f;
            c.text = Text(c.go.transform, "Text", new Vector3(0f, 0f, -0.003f), c.textH, TextAnchor.MiddleCenter, Color.white);
            _cells.Add(c);
        }

        void Btn(int page, float x, float y, float w, Func<string> label, Action press, Func<Color> colour = null)
        {
            Add(page, x, y, w, 1f, label, press, colour, false);
        }

        /// <summary>Ad + değer ve yanında eksi / artı düğmeleri (sürgü yerine).</summary>
        void Step(int page, float y, string name, Func<string> value, Action dec, Action inc)
        {
            Add(page, 0f, y, 7f, 1f, () => L.T(name) + "    " + value(), null, null, false);
            Add(page, 7f, y, 2.5f, 1f, () => "-", dec, null, true);
            Add(page, 9.5f, y, 2.5f, 1f, () => "+", inc, null, true);
        }

        static string Pct(float v) { return "%" + (v * 100f).ToString("F0"); }
        static string OnOff(bool on) { return on ? L.T("açık") : L.T("kapalı"); }

        static string Clock(float hour)
        {
            int hh = Mathf.FloorToInt(hour);
            int mm = Mathf.FloorToInt((hour - hh) * 60f + 0.01f);
            return hh.ToString("00") + ":" + mm.ToString("00");
        }

        static float Snap(float v, float step, float min, float max)
        {
            return Mathf.Clamp(Mathf.Round(v / step) * step, min, max);
        }

        void ResetFlight()
        {
            if (_man != null) _man.ResetHeight();
            if (_sim != null) _sim.RepackReserve();
        }

        void StepHeight(float sign)
        {
            float h = SimEnvironment.StartHeightAboveGround;
            float step = h < 300f ? 10f : h < 1000f ? 50f : 100f;
            SimEnvironment.StartHeightAboveGround = Snap(h + sign * step, 10f, SimEnvironment.MinStartHeight, SimEnvironment.MaxStartHeight);
            ResetFlight();
        }

        void StepStartHour(float sign)
        {
            AirModel.StartHour = Snap(AirModel.StartHour + sign * 0.25f, 0.25f, 7f, 20f);
            if (_sim == null || !_sim.running) AirModel.TimeOfDay = AirModel.StartHour;
        }

        static string WeatherName()
        {
            float w = AirModel.Weather;
            return L.T(w < 0.15f ? "Açık" : w < 0.40f ? "Kümülüs" : w < 0.65f ? "Gelişen" : w < 0.90f ? "CB" : "Fırtına");
        }

        bool CanReserve { get { return _sim != null && _sim.running && !_sim.ReserveDeployed; } }
        bool CanRelease { get { return _sim != null && _sim.running && _sim.ReserveDeployed && _sim.ReserveOpen >= 0.9f && !_sim.MainReleased; } }

        void ReserveRow(int page, float y)
        {
            Btn(page, 0f, y, 6f, () => _sim != null && _sim.ReserveDeployed ? L.T("Yedek atıldı") : L.T("YEDEK AT"),
                () => { if (CanReserve) _sim.DeployReserve(); }, () => CanReserve ? Red : Grey);
            Btn(page, 6f, y, 6f, () => _sim != null && _sim.MainReleased ? L.T("Kanat bırakıldı") : L.T("ANA KANADI AT"),
                () => { if (CanRelease) _sim.ReleaseMain(); }, () => CanRelease ? Orange : Grey);
        }

        // ------------------------------------------------------------------ kurulum

        void Build()
        {
            _cells.Clear();
            _root = new GameObject("VRMenuRoot").transform;
            _root.SetParent(VRBridge.Origin, false);

            // ---- Menü: önde, biraz aşağıda, üstü geriye yatık ----
            _menu = new GameObject("Menu").transform;
            _menu.SetParent(_root, false);
            _menu.localPosition = new Vector3(0f, -0.10f, 0.47f);
            _menu.localRotation = Quaternion.Euler(18f, 0f, 0f);
            Quad(_menu, "Back", new Vector3(0f, 0f, 0.001f), PanelW + 0.02f, PanelH + 0.02f, Panel, 10);

            string[] tabs = { "Uçuş", "Hareketler", "Hava", "Kanat" };
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                string name = tabs[i];
                Btn(-1, i * 2.25f, 0f, 2.25f, () => L.T(name), () => SetPage(index), () => _page == index ? TabOn : Button);
            }
            Btn(-1, 9f, 0f, 3f, () => "X  " + L.T("Kapat"), () => SetOpen(false), () => Red);
            // Her sayfanın altında boydan boya ikinci bir kapatma düğmesi.
            Btn(-1, 0f, 9f, 12f, () => L.T("MENÜYÜ KAPAT"), () => SetOpen(false), () => Red);

            // ---- Sayfa 0: Uçuş ----
            Btn(0, 0f, 1f, 12f, () => _sim != null && _sim.running ? L.T("Simülatörü durdur") : L.T("Simülatörü başlat"),
                () => { if (_sim != null) _sim.Toggle(); }, () => _sim != null && _sim.running ? Red : Green);
            Btn(0, 0f, 2f, 6f, () => L.T("Başa dön"), ResetFlight);
            Btn(0, 6f, 2f, 6f, () => L.T("Görünümü ortala"), () => VRBridge.RecenterRequest = true);
            Btn(0, 0f, 3f, 6f, () => L.T("Denize git (Belcekız)"), () => { if (_ui != null) _ui.GoToSea(); });
            Btn(0, 6f, 3f, 6f, () => L.T("En yakın termiğe git"), () => { if (_ui != null) _ui.GoToThermal(); });
            Btn(0, 0f, 4f, 6f, () => MiniMap.Show ? L.T("Haritayı gizle") : L.T("Harita"), () => MiniMap.Show = !MiniMap.Show);
            Btn(0, 6f, 4f, 6f, () => L.T("Termikler: ") + OnOff(AirModel.ShowThermals), () => AirModel.ShowThermals = !AirModel.ShowThermals);
            Step(0, 5f, "Yükseklik", () => SimEnvironment.StartHeightAboveGround.ToString("F0") + " m", () => StepHeight(-1f), () => StepHeight(1f));
            Step(0, 6f, "Hızlandırıcı", () => _wing != null ? Pct(_wing.speedBar) : "", () => { if (_wing != null) _wing.speedBar = Snap(_wing.speedBar - 0.1f, 0.1f, 0f, 1f); },
                () => { if (_wing != null) _wing.speedBar = Snap(_wing.speedBar + 0.1f, 0.1f, 0f, 1f); });
            ReserveRow(0, 7f);
            Btn(0, 0f, 8f, 4f, () => L.T("Vario sesi: ") + OnOff(AirModel.VarioSound), () => AirModel.VarioSound = !AirModel.VarioSound);
            Btn(0, 4f, 8f, 4f, () => L.T("Rüzgâr sesi: ") + OnOff(AirModel.WindSound), () => AirModel.WindSound = !AirModel.WindSound);
            Btn(0, 8f, 8f, 4f, () => L.English ? "Türkçe" : "English", () => L.English = !L.English);

            // ---- Sayfa 1: Hareketler ----
            Add(1, 0f, 1f, 12f, 1f, () => L.T("Hazır hareketler (sim yapar)"), null, null, false);
            Btn(1, 0f, 2f, 3f, () => L.T("Wingover"), () => { if (_sim != null) _sim.StartAuto(FlightSim.AutoManeuver.Wingover); });
            Btn(1, 3f, 2f, 3f, () => L.T("Spiral"), () => { if (_sim != null) _sim.StartAuto(FlightSim.AutoManeuver.Spiral); });
            Btn(1, 6f, 2f, 3f, () => L.T("Spin"), () => { if (_sim != null) _sim.StartAuto(FlightSim.AutoManeuver.Spin); });
            Btn(1, 9f, 2f, 3f, () => L.T("İptal"), () => { if (_sim != null) _sim.CancelAuto(); },
                () => _sim != null && _sim.Auto != FlightSim.AutoManeuver.None ? Orange : Grey);
            Add(1, 0f, 3f, 12f, 1f, () => _sim != null && _sim.Auto != FlightSim.AutoManeuver.None ? (_sim.AutoStatus ?? "") : "", null, null, false);
            Btn(1, 0f, 4f, 12f, () => L.T("Pilot kurtarma frenleri: ") + OnOff(_man != null && _man.autoRecovery),
                () => { if (_man != null) _man.autoRecovery = !_man.autoRecovery; });
            Btn(1, 0f, 5f, 3.5f, () => L.T("Asimetrik") + " " + L.T("Sol"), () => { if (_man != null) _man.Trigger(ManeuverKind.AsymmetricLeft); });
            Btn(1, 3.5f, 5f, 3.5f, () => L.T("Asimetrik") + " " + L.T("Sağ"), () => { if (_man != null) _man.Trigger(ManeuverKind.AsymmetricRight); });
            Level(1, 5f, () => _man != null ? _man.asymmetricLevel : 0f, v => { if (_man != null) _man.asymmetricLevel = v; }, 0.2f, 0.8f);
            Btn(1, 0f, 6f, 7f, () => L.T("Önden") + " " + L.T("Başlat"), () => { if (_man != null) _man.Trigger(ManeuverKind.Frontal); });
            Level(1, 6f, () => _man != null ? _man.frontalLevel : 0f, v => { if (_man != null) _man.frontalLevel = v; }, 0.2f, 1f);
            Btn(1, 0f, 7f, 3.5f, () => L.T("Stol") + " " + L.T("Gir"), () => { if (_man != null) _man.Trigger(ManeuverKind.FullStall); });
            Btn(1, 3.5f, 7f, 3.5f, () => L.T("Düzelt"), () => { if (_man != null) _man.Recover(); });
            Level(1, 7f, () => _man != null ? _man.stallLevel : 0f, v => { if (_man != null) _man.stallLevel = v; }, 0.3f, 1f);
            ReserveRow(1, 8f);

            // ---- Sayfa 2: Hava ----
            Step(2, 1f, "Başlangıç saati", () => Clock(AirModel.StartHour), () => StepStartHour(-1f), () => StepStartHour(1f));
            Step(2, 2f, "Saat (şu an)", () => Clock(AirModel.TimeOfDay), () => AirModel.TimeOfDay = Snap(AirModel.TimeOfDay - 0.25f, 0.25f, 7f, 20f),
                () => AirModel.TimeOfDay = Snap(AirModel.TimeOfDay + 0.25f, 0.25f, 7f, 20f));
            Step(2, 3f, "Termik/türb.", () => Pct(AirModel.Intensity), () => AirModel.Intensity = Snap(AirModel.Intensity - 0.05f, 0.05f, 0f, 1f),
                () => AirModel.Intensity = Snap(AirModel.Intensity + 0.05f, 0.05f, 0f, 1f));
            Step(2, 4f, "Rüzgâr", () => AirModel.WindKmh.ToString("F0") + L.T(" km/h"), () => AirModel.WindKmh = Snap(AirModel.WindKmh - 1f, 1f, 0f, 40f),
                () => AirModel.WindKmh = Snap(AirModel.WindKmh + 1f, 1f, 0f, 40f));
            Step(2, 5f, "Rüzgâr yönü", () => AirModel.WindFromDeg.ToString("F0") + "°", () => AirModel.WindFromDeg = Mathf.Repeat(Mathf.Round(AirModel.WindFromDeg / 5f) * 5f - 5f, 360f),
                () => AirModel.WindFromDeg = Mathf.Repeat(Mathf.Round(AirModel.WindFromDeg / 5f) * 5f + 5f, 360f));
            Step(2, 6f, "Darbe", () => Pct(AirModel.Gustiness), () => AirModel.Gustiness = Snap(AirModel.Gustiness - 0.05f, 0.05f, 0f, 1f),
                () => AirModel.Gustiness = Snap(AirModel.Gustiness + 0.05f, 0.05f, 0f, 1f));
            Step(2, 7f, "Hava durumu", WeatherName, () => AirModel.Weather = Snap(AirModel.Weather - 0.05f, 0.05f, 0f, 1f),
                () => AirModel.Weather = Snap(AirModel.Weather + 0.05f, 0.05f, 0f, 1f));
            Add(2, 0f, 8f, 12f, 1f, () => _wing == null ? "" : L.T("temmuz") + L.T("   bulut tabanı ")
                + (AirModel.CloudBaseAt(_wing.transform.position.x, _wing.transform.position.z) + SimEnvironment.SeaLevelM).ToString("F0") + " m"
                + L.T("   termik gücü %") + (AirModel.SolarFactor * AirModel.ThermalGain * 100f).ToString("F0"), null, null, false);

            // ---- Sayfa 3: Kanat ----
            Step(3, 1f, "Toplam ağırlık", () => _wing != null ? _wing.flightWeightKg.ToString("F0") + L.T(" kg") : "",
                () => { if (_wing != null) _wing.flightWeightKg = Snap(_wing.flightWeightKg - 1f, 1f, 70f, 140f); },
                () => { if (_wing != null) _wing.flightWeightKg = Snap(_wing.flightWeightKg + 1f, 1f, 70f, 140f); });
            Step(3, 2f, "Hassasiyet", () => _sim != null ? Pct(_sim.response) : "",
                () => { if (_sim != null) _sim.response = Snap(_sim.response - 0.1f, 0.1f, 0.4f, 1.6f); },
                () => { if (_sim != null) _sim.response = Snap(_sim.response + 0.1f, 0.1f, 0.4f, 1.6f); });
            Btn(3, 0f, 3f, 6f, () => L.T("Hatlar: ") + OnOff(_wing != null && _wing.showLines), () => { if (_wing != null) _wing.showLines = !_wing.showLines; });
            Btn(3, 6f, 3f, 6f, () => L.T("Alt yüzey beyaz: ") + OnOff(_wing != null && _wing.whiteLowerSurface),
                () => { if (_wing != null) _wing.whiteLowerSurface = !_wing.whiteLowerSurface; });
            Add(3, 0f, 5f, 12f, 1f, () => L.T("Beden ve renk seçimi ekran arayüzündedir."), null, null, false);
            Add(3, 0f, 6f, 12f, 1f, () => L.T("Fren: eller göz hizasında %0, kalçada %100."), null, null, false);
            Add(3, 0f, 7f, 12f, 1f, () => L.T("Ağırlık: başı yana eğ.  A: başlat / durdur."), null, null, false);
            Add(3, 0f, 8f, 12f, 1f, () => L.T("Menü: Y ya da elleri 1 sn birleştir."), null, null, false);

            // ---- Gösterge: bakış hattının altında, öne yatık ----
            const float hudW = 0.50f, hudH = 0.20f;
            _hud = new GameObject("Hud").transform;
            _hud.SetParent(_root, false);
            // Gösterge kokpit kabartısının üstünde, gözün 50 cm önünde ve 11° altında durur, yüzü göze dönüktür. Koltuğa
            // sabittir (başla birlikte dönmez): başını çevirince yerinde kalır, önüne bakınca hep aynı yerdedir.
            // Yeri her karede kokpit panelinden alınır (UpdateHud); bu değerler yalnızca kanat bulunamazsa geçerlidir.
            _hud.localPosition = new Vector3(0f, -0.30f, 0.60f);
            _hud.localRotation = Quaternion.Euler(40f, 0f, 0f);
            Quad(_hud, "Back", new Vector3(0f, 0f, 0.001f), hudW, hudH, Panel, 10);
            float cell = hudW / 6f;
            for (int i = 0; i < 6; i++)
            {
                float x = (i + 0.5f) * cell - hudW * 0.5f;
                _hudCap[i] = Text(_hud, "Cap", new Vector3(x, 0.084f, -0.002f), 0.0075f, TextAnchor.MiddleCenter, new Color(0.75f, 0.80f, 0.86f));
                _hudVal[i] = Text(_hud, "Val", new Vector3(x, 0.058f, -0.002f), 0.024f, TextAnchor.MiddleCenter, Color.white);
            }
            _hudLine1 = Text(_hud, "Line1", new Vector3(0f, 0.022f, -0.002f), 0.0095f, TextAnchor.MiddleCenter, new Color(0.85f, 0.88f, 0.92f));
            _hudLine2 = Text(_hud, "Line2", new Vector3(0f, -0.004f, -0.002f), 0.0125f, TextAnchor.MiddleCenter, Warn);
            // Panelin alt sırasında iki dokunmatik düğme: başlat / durdur ve menü (aç / kapat). Parmak ucuyla
            // dokunulur; el buraya uzanırken o elin freni değişmez (VRBridge.HandBusy).
            HudBtn(-0.125f, -0.058f, 0.235f, 0.066f,
                () => _sim != null && _sim.running ? L.T("DURDUR") : L.T("BAŞLAT"),
                () => { if (_sim != null) _sim.Toggle(); }, () => _sim != null && _sim.running ? Red : Green);
            HudBtn(0.125f, -0.058f, 0.235f, 0.066f,
                () => _open ? L.T("MENÜYÜ KAPAT") : L.T("MENÜ"), () => SetOpen(!_open), () => _open ? Orange : Button);

            // ---- Harita: solda, pilota dönük ----
            const float mapS = 0.22f;
            _map = new GameObject("Map").transform;
            _map.SetParent(_root, false);
            _map.localPosition = new Vector3(-0.40f, -0.30f, 0.36f);
            _map.localRotation = Quaternion.Euler(38f, -40f, 0f);
            Quad(_map, "Back", new Vector3(0f, -0.018f, 0.001f), mapS + 0.014f, mapS + 0.052f, Panel, 10);
            _mapMat = Quad(_map, "Image", Vector3.zero, mapS, mapS, Color.white, 20);
            _mapMissing = Text(_map, "Missing", new Vector3(0f, 0f, -0.002f), 0.010f, TextAnchor.MiddleCenter, Color.white);
            GameObject arrowGo = new GameObject("Arrow");
            _arrow = arrowGo.transform;
            _arrow.SetParent(_map, false);
            Material am = Quad(_arrow, "ArrowQuad", new Vector3(0f, 0f, -0.002f), 0.022f, 0.022f, Color.white, 25);
            am.mainTexture = ArrowTexture();
            _mapText = Text(_map, "Coords", new Vector3(0f, -mapS * 0.5f - 0.019f, -0.002f), 0.0085f, TextAnchor.MiddleCenter, Color.white);

            SetOpen(false);
            RefreshLabels();
        }

        void Level(int page, float y, Func<float> get, Action<float> set, float min, float max)
        {
            Add(page, 7f, y, 1.5f, 1f, () => "-", () => set(Snap(get() - 0.05f, 0.05f, min, max)), null, true);
            Add(page, 8.5f, y, 2f, 1f, () => Pct(get()), null, null, false);
            Add(page, 10.5f, y, 1.5f, 1f, () => "+", () => set(Snap(get() + 0.05f, 0.05f, min, max)), null, true);
        }

        /// <summary>Yukarı bakan ok (beyaz kenarlı kırmızı üçgen); MiniMap ile aynı biçim.</summary>
        static Texture2D ArrowTexture()
        {
            const int n = 32;
            Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            Color32[] pix = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float t = (n - 1 - y) / (float)(n - 4);
                    float halfW = 12f * t;
                    float dx = Mathf.Abs(x - (n - 1) * 0.5f);
                    bool inside = y >= 3 && dx <= halfW && !(y < 10 && dx < (10 - y) * 1.2f);
                    bool core = inside && dx <= halfW - 2.5f && y >= 6;
                    pix[y * n + x] = core ? new Color32(235, 40, 30, 255) : inside ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            tex.SetPixels32(pix);
            tex.Apply();
            return tex;
        }

        void SetOpen(bool open)
        {
            _open = open;
            VRBridge.MenuOpen = open;
            if (_menu != null) _menu.gameObject.SetActive(open);
            // Menü yüzeyinin dokunma durumu sıfırlanır (kokpit panelininki kalır: düğmeye basan parmak hâlâ orada).
            _armed[0] = _armed[1] = false;
            _held[0] = _held[1] = null;
            _dwell[0] = _dwell[1] = null;
            if (open) SetPage(_page);
        }

        void SetPage(int page)
        {
            _page = page;
            for (int i = 0; i < _cells.Count; i++)
                _cells[i].go.SetActive(_cells[i].page < 0 || _cells[i].page == page);
            RefreshLabels();
        }

        // ------------------------------------------------------------------ her kare

        void RefreshLabels()
        {
            for (int i = 0; i < _cells.Count; i++)
            {
                Cell c = _cells[i];
                if (c.page >= 0 && c.page != _page) continue;
                string s;
                try { s = c.label != null ? c.label() : ""; }
                catch (Exception) { s = ""; }
                if (s == null) s = "";
                if (s != c.shown)
                {
                    c.shown = s;
                    c.text.text = s;
                    // Sığmayan yazı küçültülür (harf genişliği ~ yüksekliğin 0.55 katı).
                    float est = s.Length * 0.55f * c.textH;
                    float k = est > c.local.width * 0.94f ? c.local.width * 0.94f / est : 1f;
                    c.text.transform.localScale = new Vector3(k, k, 1f);
                }
                Color col = c.colour != null ? c.colour() : c.press != null ? Button : Plain;
                int hv = c.press != null ? Array.IndexOf(_hover, c) : -1;
                if (hv >= 0)
                {
                    // Üstündeyken açılır; beklerken basılana kadar giderek beyazlaşır (ne zaman basılacağı görünsün).
                    float fill = 0f;
                    for (int d = 0; d < 4; d++)
                        if (_dwell[d] == c && !_dwellDone[d]) fill = Mathf.Max(fill, Mathf.Clamp01(_dwellT[d] / 0.6f));
                    col = Color.Lerp(col, Color.white, 0.25f + 0.55f * fill);
                }
                c.mat.color = col;
            }
        }

        Cell CellAt(Vector3 p, Transform owner)
        {
            for (int i = 0; i < _cells.Count; i++)
            {
                Cell c = _cells[i];
                if (c.press == null || c.owner != owner || (c.page >= 0 && c.page != _page)) continue;
                if (c.local.Contains(new Vector2(p.x, p.y))) return c;
            }
            return null;
        }

        void Fire(Cell c)
        {
            try { c.press(); }
            catch (Exception e) { Debug.LogException(e); }
            _labelT = 0f;
        }

        /// <summary>
        /// Bir parmak ucunun bir yüzeyle (menü ya da kokpit paneli) ilişkisi. Derinlik aranmaz: parmak ucu, GÖZDEN
        /// bakıldığında hangi düğmenin üstünde görünüyorsa o düğmeyi işaret eder (gözden parmak ucuna giden ışın
        /// yüzeyle kesiştirilir; uçtaki mavi nokta da tam o düğmenin üstünde görünür). İşaret edilen düğme açılır.
        /// Basma: işaret ederken 0,6 s beklemek (düğme beyazlaşır), ya da başparmakla işaret parmağını sıkıştırmak
        /// (kumandada tetik), ya da yüzeye gerçekten dokunmak. Kullanıcı iki kez "elle basma kontrolleri kötü" dedi:
        /// el takibinin derinlik hatası yüzünden parmak yüzeyi bulamıyordu.
        /// maxFront: parmak yüzeyin en çok bu kadar önünde olabilir (yerel birim). Kokpit panelinde küçüktür ki
        /// fren çeken el yanlışlıkla düğmeye basmasın.
        /// </summary>
        Cell Poke(int idx, Transform owner, bool valid, Vector3 tipLocal, bool pinch, float maxFront, float dt)
        {
            bool pinchDown = pinch && !_pinchPrev[idx];
            _pinchPrev[idx] = pinch;
            if (!valid || owner == null || !owner.gameObject.activeInHierarchy)
            {
                _held[idx] = null;
                _dwell[idx] = null;
                return null;
            }
            Vector3 t = owner.InverseTransformPoint(VRBridge.Origin.TransformPoint(tipLocal));
            Vector3 e = owner.InverseTransformPoint(VRBridge.Origin.TransformPoint(VRBridge.EyeLocal));
            // Panelin önü -z yönüdür. Gözden parmağa giden ışının z = 0 düzlemini kestiği nokta:
            Vector3 hit = t;
            float dz = t.z - e.z;
            if (dz > 1e-4f && e.z < 0f) hit = e + (t - e) * (-e.z / dz);
            Cell c = t.z > -maxFront && t.z < 0.14f ? CellAt(hit, owner) : null;
            if (t.z < -0.030f)
            {
                _armed[idx] = true;
                if (_held[idx] != null && _held[idx] != c) _held[idx] = null;
            }
            if (c != _dwell[idx])
            {
                _dwell[idx] = c;
                _dwellT[idx] = 0f;
                _dwellDone[idx] = false;
            }
            if (c == null)
            {
                _held[idx] = null;
                return null;
            }
            bool touching = t.z > -0.020f;
            bool fire = false;
            if (pinchDown) fire = true;
            else if (touching && _armed[idx] && !_dwellDone[idx]) fire = true;
            else if (!_dwellDone[idx])
            {
                _dwellT[idx] += dt;
                _labelT = 0f;                       // dolma rengi her karede yenilensin
                if (_dwellT[idx] > 0.6f) fire = true;
            }
            if (fire)
            {
                _armed[idx] = false;
                _dwellDone[idx] = true;
                _held[idx] = c;
                _holdT[idx] = 0f;
                Fire(c);
            }
            else if (_held[idx] == c && c.repeat)
            {
                // + / - düğmeleri: üstünde kaldıkça yinelenir
                _holdT[idx] += dt;
                if (_holdT[idx] > 0.5f)
                {
                    _holdT[idx] -= 0.15f;
                    Fire(c);
                }
            }
            return c;
        }

        /// <summary>Parmak ucu kokpit panelinin (düğmelerinin) yakınında mı?</summary>
        bool NearHud(bool valid, Vector3 tipLocal)
        {
            if (!valid || _hud == null) return false;
            Vector3 p = _hud.InverseTransformPoint(VRBridge.Origin.TransformPoint(tipLocal));
            return Mathf.Abs(p.x) < 0.33f && Mathf.Abs(p.y) < 0.20f && p.z > -0.18f && p.z < 0.10f;
        }

        void Update()
        {
            if (!VRBridge.Active || VRBridge.Origin == null)
            {
                VRBridge.MenuRequest = false;
                if (_root != null && _root.gameObject.activeSelf) _root.gameObject.SetActive(false);
                return;
            }
            ParagliderWing wing = ParagliderWing.Instance;
            if (wing == null) return;
            if (wing != _wing)
            {
                _wing = wing;
                _sim = wing.GetComponent<FlightSim>();
                _man = wing.GetComponent<WingManeuvers>();
                _ui = wing.GetComponent<ParagliderShowcaseUI>();
            }
            if (_root == null) Build();
            if (_root.parent != VRBridge.Origin) _root.SetParent(VRBridge.Origin, false);
            if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);

            if (VRBridge.MenuRequest)
            {
                VRBridge.MenuRequest = false;
                SetOpen(!_open);
            }
            // Simülasyon başlayınca menü kendiliğinden kapanır (eller frene dönsün, önün açılsın).
            bool running = _sim != null && _sim.running;
            if (running && !_wasRunning && _open) SetOpen(false);
            _wasRunning = running;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            for (int i = 0; i < 4; i++)
            {
                bool left = (i & 1) == 0;
                bool menuSurface = i < 2;
                Cell h = menuSurface && !_open ? null
                    : Poke(i, menuSurface ? _menu : _hud, left ? VRBridge.TipLValid : VRBridge.TipRValid,
                        left ? VRBridge.TipL : VRBridge.TipR, left ? VRBridge.PinchL : VRBridge.PinchR,
                        menuSurface ? 0.40f : 0.14f, dt);
                if (h != _hover[i]) _labelT = 0f;
                _hover[i] = h;
            }
            // Menü kullanılmıyorsa (hiçbir parmak bir düğmeyi işaret etmiyorsa) 3 saniye sonra kendiliğinden kapanır.
            if (_open)
            {
                _idleT = _hover[0] != null || _hover[1] != null ? 0f : _idleT + dt;
                if (_idleT > 3f) SetOpen(false);
            }
            else _idleT = 0f;
            PlaceHud();
            VRBridge.HandBusyL = NearHud(VRBridge.TipLValid, VRBridge.TipL);
            VRBridge.HandBusyR = NearHud(VRBridge.TipRValid, VRBridge.TipR);
            _labelT -= dt;
            if (_labelT <= 0f)
            {
                _labelT = 0.2f;
                RefreshLabels();
            }
            _hudT -= dt;
            if (_hudT <= 0f)
            {
                _hudT = 0.1f;
                UpdateHud();
                UpdateMap();
            }
        }

        void UpdateHud()
        {
            if (_sim == null || _wing == null) return;
            bool run = _sim.running;
            float sink = _sim.SinkMs;
            float gs = _sim.GroundSpeedKmh;
            float agl = _sim.HeightAboveGround;
            SetHud(0, L.T("HAVA HIZI"), run ? _sim.AirSpeedKmh.ToString("F0") : "–", Color.white);
            SetHud(1, L.T("YER HIZI"), run ? gs.ToString("F0") : "–", run && gs < 12f ? Warn : new Color(0.35f, 0.85f, 1f));
            SetHud(2, sink < -0.05f ? L.T("TIRMANMA") : L.T("DÜŞÜŞ"),
                run ? (sink < -0.05f ? "+" : sink > 0.05f ? "-" : "") + Mathf.Abs(sink).ToString("F1") : "–",
                sink > 5f ? Warn : sink < -0.05f ? new Color(0.55f, 1f, 0.60f) : Color.white);
            SetHud(3, L.T("SÜZÜLÜŞ (YER)"), run && _sim.GlideRatio > 0.05f ? _sim.GlideRatio.ToString("F1") : "–", Color.white);
            SetHud(4, L.T("İRTİFA (DENİZ)"), _sim.AltitudeAsl.ToString("F0"), Color.white);
            SetHud(5, L.T("YERDEN"), agl.ToString("F0"), run && agl < 50f ? Warn : Color.white);

            _hudLine1.text = Clock(AirModel.TimeOfDay)
                + L.T("   rüzgâr ") + (run ? _sim.WindFromDegHere : AirModel.WindFromDeg).ToString("F0") + "° "
                + (run ? _sim.WindKmhHere : AirModel.WindKmh).ToString("F0") + L.T(" km/h")
                + "     " + L.T("fren") + " " + Pct(_wing.leftBrake) + " / " + Pct(_wing.rightBrake)
                + "     " + L.T("hız") + " " + Pct(_wing.speedBar);

            string status = null;
            Color sc = Warn;
            if (run)
            {
                if (_sim.ReserveDeployed) { status = _sim.ReserveOpen < 0.98f ? L.T("YEDEK AÇILIYOR") : L.T("YEDEK PARAŞÜTTE") + "   " + sink.ToString("F1") + " m/s"; sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.Stalled) status = _sim.Backfly > 0.5f ? L.T("GERİ UÇUŞ (BACKFLY)") : _sim.Parachutal > 0.5f ? L.T("PARAŞÜTAL STOL  -  elleri tamamen kaldır") : L.T("STOL");
                else if (_sim.Spinning) status = L.T("SPİN");
                else if (_sim.StallProgress > 0.05f) { status = L.T("STOLA %") + (_sim.StallProgress * 100f).ToString("F0"); sc = new Color(1f, 0.80f, 0.30f); }
                else if (_sim.Auto != FlightSim.AutoManeuver.None) { status = _sim.AutoStatus; sc = new Color(0.75f, 0.90f, 1f); }
            }
            if (string.IsNullOrEmpty(status))
            {
                sc = new Color(0.70f, 0.76f, 0.82f);
                string sat = SatelliteTiles.StatusText;
                status = !string.IsNullOrEmpty(sat) ? sat
                    : _open ? ""
                    : L.T("Düğmeyi parmağınla göster: bekle ya da sıkıştır.");
            }
            _hudLine2.text = status ?? "";
            _hudLine2.color = sc;
        }

        /// <summary>
        /// Gösterge kokpit alet panelinin üstünde durur: panelle aynı eğimde, yüzü pilota dönük. Yeri HER KARE ve
        /// koltuğa GÖRE (yerel) verilir: panel de göz noktası da kanada sabit olduğu için bu değer kare içinde
        /// kanat hareket etse de doğru kalır. (Eskiden saniyede 10 kez dünya konumu yazılıyordu; uçarken gösterge
        /// panelin üstünde kayıyor, geride kalıyordu.)
        /// </summary>
        void PlaceHud()
        {
            if (_wing == null || _hud == null) return;
            Vector3 hp;
            Quaternion hr;
            _wing.CockpitPanelWorld(out hp, out hr);
            Vector3 seatPos = VRBridge.SeatPositionNow != null ? VRBridge.SeatPositionNow() : VRBridge.SeatPosition;
            Quaternion seatRot = VRBridge.SeatRotationNow != null ? VRBridge.SeatRotationNow() : VRBridge.SeatRotation;
            Quaternion inv = Quaternion.Inverse(seatRot);
            _hud.localPosition = inv * (hp - seatPos);
            _hud.localRotation = inv * hr;
            _hud.localScale = Vector3.one * 0.72f;
        }

        void SetHud(int i, string caption, string value, Color c)
        {
            _hudCap[i].text = caption;
            _hudVal[i].text = value;
            _hudVal[i].color = c;
        }

        void UpdateMap()
        {
            bool show = MiniMap.Show;
            if (_map.gameObject.activeSelf != show) _map.gameObject.SetActive(show);
            if (!show || _wing == null) return;
            const float mapS = 0.22f;
            Vector3 p = _wing.transform.position;
            float half = SimEnvironment.TerrainSize * 0.5f;
            float cx = 0f, cz = 0f;
            if (Mathf.Abs(p.x) > half * 0.95f || Mathf.Abs(p.z) > half * 0.95f) { cx = p.x; cz = p.z; }
            Texture2D far = SimEnvironment.FarTexture;
            if (far != null)
            {
                float fh = SimEnvironment.FarHalf;
                if (_mapMat.mainTexture != far) _mapMat.mainTexture = far;
                _mapMat.mainTextureOffset = new Vector2((cx - half + fh) / (2f * fh), (cz - half + fh) / (2f * fh));
                _mapMat.mainTextureScale = new Vector2(half / fh, half / fh);
                _mapMat.color = Color.white;
                _mapMissing.text = "";
            }
            else
            {
                _mapMat.color = new Color(0.12f, 0.16f, 0.20f, 1f);
                _mapMissing.text = L.English ? "Map image not downloaded yet" : "Harita görüntüsü henüz inmedi";
            }
            // Kuzey yukarıda, doğu sağda; ok uçuş yönüne döner (pusula açısı saat yönünde olduğu için eksi).
            float ux = Mathf.Clamp01((p.x - cx + half) / (2f * half)) - 0.5f;
            float uy = Mathf.Clamp01((p.z - cz + half) / (2f * half)) - 0.5f;
            _arrow.localPosition = new Vector3(ux * mapS, uy * mapS, 0f);
            _arrow.localRotation = Quaternion.Euler(0f, 0f, -_wing.transform.eulerAngles.y);

            double lat = Lat0 + p.z / MLat;
            double lon = Lon0 + p.x / (111320.0 * Math.Cos(Lat0 * Math.PI / 180.0));
            string ns = L.English ? "N" : "K", ew = L.English ? "E" : "D";
            float agl = p.y - SimEnvironment.SurfaceHeight(p.x, p.z);
            _mapText.text = lat.ToString("F5") + "° " + ns + "    " + lon.ToString("F5") + "° " + ew + "\n"
                + (L.English ? "Altitude " : "İrtifa ") + p.y.ToString("F0") + " m    "
                + (L.English ? "above ground " : "yerden ") + agl.ToString("F0") + " m";
        }
    }
}
