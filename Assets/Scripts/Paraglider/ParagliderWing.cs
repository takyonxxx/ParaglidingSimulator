using System.Collections.Generic;
using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Ozone Enzo 3 kanadının parametrik 3B modeli: kanopi, hatlar, kolonlar ve pilot yer tutucusu.
    /// Beden ve renk seçilebilir; fren ve hızlandırıcı girdileri geometriye yansır.
    /// Nesnenin orijini iki karabinanın orta noktasıdır (X sağ, Y yukarı, Z ileri).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class ParagliderWing : MonoBehaviour
    {
        [Header("Model")]
        public Enzo3Size size = Enzo3Size.M;
        [Tooltip("Toplam uçuş ağırlığı (pilot + tüm ekipman + kanat), kg")]
        public float flightWeightKg = 115f;
        [Tooltip("GIN Genie Race 5 harness bedeni; karabina mesafesi kanat geometrisine yansır")]
        public GenieRace5Size harnessSize = GenieRace5Size.M;

        [Header("Renk (Ozone renk referansı: Zone 1 / Zone 2)")]
        [Tooltip("Zone 1 harf kodu: R O U Y H X I B A P W G L T")]
        // Renk ve yazı seçenekleri sahneye kaydedilmez: Unity editöründe açık duran sahne eski değerleri
        // hafızasında tutar ve koddaki varsayılanı ezer. Kaydedilmeyince her açılışta buradaki değer geçerlidir.
        [System.NonSerialized] public string zone1 = OzoneColours.StandardZone1;
        [Tooltip("Zone 2 harf kodu: R O U Y H I A W L")]
        [System.NonSerialized] public string zone2 = OzoneColours.StandardZone2;
        [Tooltip("Açıksa alt yüzey beyaz, kapalıysa üst yüzeyle aynı bölge renklerinde çizilir")]
        [System.NonSerialized] public bool whiteLowerSurface = true;
        [Tooltip("Sağ / sol uçtaki yazıyı 180° çevirir (ayna görüntüsü olmaz)")]
        [System.NonSerialized] public bool flipRightText = false;
        [System.NonSerialized] public bool flipLeftText = false;
        [Tooltip("Kask rengi kodu: R O Y G B W A K")]
        public string helmet = "R";
        [Tooltip("Yedek paraşüt rengi kodu: Y O W R L G")]
        public string reserveColour = OzoneColours.DefaultReserve;

        [Header("Kontroller (0..1)")]
        [Range(0f, 1f)] public float leftBrake = 0f;
        [Range(0f, 1f)] public float rightBrake = 0f;
        [Range(0f, 1f)] public float speedBar = 0f;

        [Header("Görsel")]
        [Range(0f, 2f)] public float ballooning = 1f;
        [Tooltip("Hatların görsel yarıçapı (mm). Gerçek hatlar 0.3-0.8 mm yarıçaplıdır; uzaktan görünmesi için kalınlaştırılır.")]
        [Range(0.5f, 8f)] public float lineRadiusMm = 2.5f;
        public bool showLines = true;
        public bool showPilot = true;
        /// <summary>
        /// Birinci şahıs (gözlük): kamera pilotun gözündedir. Harness, gövde, kollar, eller ve fren tutamakları
        /// çizilir; yalnızca baş (kask, yüz, boyun) çizilmez ki kamera onun içinde kalmasın. Tutamaklar ve eller
        /// görüş alanına girsin diye biraz öne ve içe alınır.
        /// </summary>
        [System.NonSerialized] public bool firstPerson;

        /// <summary>Kapanma / stol durumu ve kanopi duruşu. WingManeuvers tarafından her karede yazılır.</summary>
        [System.NonSerialized] public CanopyState canopyState = CanopyState.Normal;
        /// <summary>Frenlerden bağımsız ek ağırlık kaydırma (-1 sol .. +1 sağ); kurtarma hareketleri kullanır.</summary>
        [System.NonSerialized] public float extraWeightShift;
        /// <summary>
        /// Ana kanat pilotdan ayrıldı (yedek altında karabinalardan bırakıldı): kanopi, hatlar ve kolonlar
        /// çizilmez; yalnızca pilot ve harness kalır.
        /// </summary>
        [System.NonSerialized] public bool mainReleased;
        /// <summary>Eller yukarı (0..1): frenler tamamen boş, eller makaraya kadar kalkar, fren hatları bombe yapar.</summary>
        [System.NonSerialized] public float leftHandUp;
        [System.NonSerialized] public float rightHandUp;

        /// <summary>Son hesaplanan fiziksel özellikler.</summary>
        public WingPhysicalProperties Properties { get { return _properties; } }
        /// <summary>Son hesaplanan geometri (kaburga çerçeveleri).</summary>
        public Enzo3Geometry Geometry { get { return _geometry; } }

        const string CanopyName = "__Canopy";
        const string LinesName = "__Lines";
        const string PilotName = "__Pilot";

        // Kanopi alt-mesh indeksleri
        const int SubZone1 = 0;
        const int SubZone2 = 1;
        const int SubLower1 = 2;
        const int SubLower2 = 3;
        const int SubInlet = 4;
        const int SubLogo = 5;         // alt yüzeydeki yazı ve amblem
        const int CanopySubCount = 6;
        /// <summary>Zone 1 / Zone 2 sınırının veter oranı (hücum kenarından).</summary>
        const float ZoneSplit = 0.50f;

        // Hat alt-mesh indeksleri
        const int SubLine = 0;
        const int SubBrakeLine = 1;
        const int SubRiserA = 2;
        const int SubRiserB = 3;
        const int SubArm = 4;
        const int SubSkin = 5;
        const int SubScreen = 6;
        const int SubVisor = 7;
        const int SubRed = 8;          // harness üzerindeki beyaz yazı (ad eski, renk beyaz)
        const int LineSubCount = 12;
        const int SubYellow = 10;       // B kolonu tutamağı: kahverengi ahşap çubuk (ad eski)
        const int SubMetal = 11;        // hızlı bağlantılar (maillon), kilit bileziği
        const int SubCarab = 9;        // karabina (koyu kırmızı eloksal alüminyum)

        // Üst yüzey: firar kenarından hücum kenarına (u), sonra alt yüzey: hücum kenarından firar kenarına.
        static readonly float[] UpperU =
            { 1f, 0.95f, 0.88f, 0.80f, 0.70f, 0.60f, 0.50f, 0.40f, 0.30f, 0.22f, 0.16f, 0.10f, 0.05f, 0.02f, 0.005f };
        static readonly float[] LowerU =
        {
            0.01f, 0.02f, Enzo3Data.InletTop, Enzo3Data.InletBottom, 0.08f, 0.14f, 0.25f, 0.40f,
            0.50f, 0.60f, 0.70f, 0.80f, 0.90f, 1f
        };

        // Bir hücre içindeki ara kesitlerin konumu (0 = kaburga). Hava girişi 1. ve 2. dilimde açıktır;
        // kaburgaya bitişik dar dilimler kumaş olarak kalır, böylece hücre ağızları tek tek görünür.
        static readonly float[] CellT = { 0f, 0.12f, 0.5f, 0.88f };

        /// <summary>Sahnedeki etkin kanat.</summary>
        public static ParagliderWing Instance { get; private set; }

        WingPhysicalProperties _properties;
        Enzo3Geometry _geometry;
        GameObject _canopyGo, _linesGo, _pilotGo;
        Mesh _canopyMesh, _linesMesh, _harnessMesh, _helmetMesh;
        Material _stripeMat, _helmetMat, _darkMat;
        Transform _helmet;
        Material[] _canopyMats, _lineMats;
        Material _pilotMat;
        int _lastHash;
        bool _built;

        void OnEnable()
        {
            Instance = this;
            Rebuild();
        }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
            Cleanup();
        }

        void OnValidate()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += DelayedRebuild;
#endif
        }

        void DelayedRebuild()
        {
            if (this == null) return;
            if (!isActiveAndEnabled) return;
            Rebuild();
        }

        void Update()
        {
            if (!_built || StateHash() != _lastHash) Rebuild();
        }

        int StateHash()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + (int)size;
                h = h * 31 + Mathf.RoundToInt(flightWeightKg * 10f);
                h = h * 31 + (int)harnessSize;
                h = h * 31 + (zone1 != null ? zone1.GetHashCode() : 0);
                h = h * 31 + (zone2 != null ? zone2.GetHashCode() : 0);
                h = h * 31 + (whiteLowerSurface ? 1 : 0);
                h = h * 31 + (flipRightText ? 2 : 0) + (flipLeftText ? 4 : 0);
                h = h * 31 + (helmet != null ? helmet.GetHashCode() : 0);
                h = h * 31 + Mathf.RoundToInt(leftBrake * 500f);
                h = h * 31 + Mathf.RoundToInt(rightBrake * 500f);
                h = h * 31 + Mathf.RoundToInt(speedBar * 500f);
                h = h * 31 + Mathf.RoundToInt(ballooning * 100f);
                h = h * 31 + Mathf.RoundToInt(lineRadiusMm * 100f);
                h = h * 31 + (showLines ? 1 : 0);
                h = h * 31 + (showPilot ? 1 : 0) + (firstPerson ? 2 : 0);
                h = h * 31 + (mainReleased ? 7 : 0);
                h = h * 31 + Mathf.RoundToInt(extraWeightShift * 500f);
                h = h * 31 + Mathf.RoundToInt(leftHandUp * 200f);
                h = h * 31 + Mathf.RoundToInt(rightHandUp * 200f);
                h = h * 31 + Mathf.RoundToInt(canopyState.collapseLeft * 400f);
                h = h * 31 + Mathf.RoundToInt(canopyState.collapseRight * 400f);
                h = h * 31 + Mathf.RoundToInt(canopyState.frontal * 400f);
                h = h * 31 + Mathf.RoundToInt(canopyState.stall * 400f);
                h = h * 31 + Mathf.RoundToInt(canopyState.pulse * 60f);
                h = h * 31 + canopyState.attitude.GetHashCode();
                return h;
            }
        }

        /// <summary>Ozone renk referansı, ör. "Y/U".</summary>
        public string ColourReference
        {
            get { return OzoneColours.GetZone1(zone1).code + "/" + OzoneColours.GetZone2(zone2).code; }
        }

        /// <summary>Yedek kolonunun harnese bağlandığı nokta (omuz askısı), kanat yerel uzayında.</summary>
        public Vector3 ReserveAnchorLocal(int side)
        {
            return PilotToWing(ShoulderLocal(side) + HarnessUp * 0.05f - HarnessDir * 0.04f);
        }

        /// <summary>
        /// Ana kanadı bırakır: o anki kanopi biçiminin bir kopyası pilotdan ayrılıp rüzgârla uzaklaşır,
        /// pilot üzerinde kanat ve hat kalmaz.
        /// </summary>
        public void ReleaseMain()
        {
            if (mainReleased) return;
            if (Application.isPlaying && _canopyGo != null && _canopyMesh != null && _canopyMesh.vertexCount > 0)
            {
                GameObject g = new GameObject("ReleasedCanopy");
                g.transform.SetPositionAndRotation(_canopyGo.transform.position, _canopyGo.transform.rotation);
                Mesh copy = Instantiate(_canopyMesh);
                copy.hideFlags = HideFlags.None;
                g.AddComponent<MeshFilter>().sharedMesh = copy;
                MeshRenderer mr = g.AddComponent<MeshRenderer>();
                mr.sharedMaterials = _canopyMats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                g.AddComponent<ReleasedCanopy>().mesh = copy;
            }
            mainReleased = true;
        }

        /// <summary>Bedeni değiştirir ve uçuş ağırlığını o bedenin aralığına çeker.</summary>
        public void SetSize(Enzo3Size newSize)
        {
            size = newSize;
            flightWeightKg = OptimumWeightKg(size);
        }

        /// <summary>
        /// Beden seçilince atanan toplam uçuş ağırlığı: Enzo 3 tablosundaki sertifikalı aralığın üst limiti.
        /// </summary>
        public static float OptimumWeightKg(Enzo3Size s)
        {
            return Enzo3Data.Get(s).maxFlightWeightKg;
        }

        /// <summary>0 = eller frenlerde, 1 = eller B kolonu tutamaklarında (hızlandırıcı basılıyken).</summary>
        public float BHandleMode
        {
            get { return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(speedBar / 0.08f)); }
        }

        /// <summary>Ağırlık kaydırma: -1 tam sol, +1 tam sağ (sağ/sol girdilerinin farkı).</summary>
        public float WeightShift
        {
            get { return Mathf.Clamp(rightBrake - leftBrake + extraWeightShift, -1f, 1f); }
        }

        const float PilotRollDeg = 12f;
        const float PilotShiftM = 0.07f;

        /// <summary>
        /// Pilotun göz noktası (dünya uzayı). VR kamerası buraya oturtulur: başın merkezinin biraz önü ve üstü.
        /// Birinci şahısta pilot gövde boyunca geride oturur (PilotBackT), göz de onunla gelir.
        /// </summary>
        public Vector3 PilotEyeWorld
        {
            get
            {
                Vector3 headL = HarnessPoint(PilotHeadT + PilotBackT, PilotHeadRef + PilotUpRef, 0f);
                return transform.TransformPoint(PilotToWing(headL + HarnessUp * 0.06f + HarnessDir * (firstPerson ? 0.09f : 0.03f)));
            }
        }

        Vector3 PilotToWing(Vector3 p)
        {
            float ws = WeightShift;
            return new Vector3(ws * PilotShiftM, 0f, 0f) + Quaternion.Euler(0f, 0f, -ws * PilotRollDeg) * p;
        }

        // ------------------------------------------------------------------ kurulum

        public void Rebuild()
        {
            EnsureObjects();
            float mode = BHandleMode;
            _geometry = Enzo3Geometry.Build(size, leftBrake * (1f - mode), rightBrake * (1f - mode), speedBar,
                GenieRace5Data.Get(harnessSize).carabinerDistanceCm / 100f * (DesktopPilotView ? 1.28f : 1f),
                leftBrake * mode, rightBrake * mode, WeightShift, canopyState);
            _properties = _geometry.ComputeProperties(flightWeightKg);
            if (mainReleased) { if (_canopyMesh != null) _canopyMesh.Clear(); }
            else BuildCanopy();
            BuildLines();
            BuildHarness();
            ApplyColors();
            if (_linesGo != null) _linesGo.SetActive(showLines);
            if (_pilotGo != null)
            {
                _pilotGo.SetActive(showPilot);
                float wsNow = WeightShift;
                _pilotGo.transform.localPosition = new Vector3(wsNow * PilotShiftM, 0f, 0f);
                _pilotGo.transform.localRotation = Quaternion.Euler(0f, 0f, -wsNow * PilotRollDeg);
            }
            _lastHash = StateHash();
            _built = true;
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        void Cleanup()
        {
            _built = false;
            Kill(_canopyMesh);
            Kill(_linesMesh);
            _canopyMesh = null;
            _linesMesh = null;
            if (_canopyMats != null) for (int i = 0; i < _canopyMats.Length; i++) Kill(_canopyMats[i]);
            if (_lineMats != null) for (int i = 0; i < _lineMats.Length; i++) Kill(_lineMats[i]);
            Kill(_pilotMat);
            Kill(_stripeMat);
            Kill(_helmetMat);
            Kill(_darkMat);
            _helmetMat = null;
            _darkMat = null;
            Kill(_harnessMesh);
            Kill(_helmetMesh);
            _helmetMesh = null;
            _stripeMat = null;
            _harnessMesh = null;
            _helmet = null;
            _canopyMats = null;
            _lineMats = null;
            _pilotMat = null;
            // Üretilmiş çocukları (önceki oturumdan kalanlar dahil) temizle.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform c = transform.GetChild(i);
                if (c.name == CanopyName || c.name == LinesName || c.name == PilotName) Kill(c.gameObject);
            }
            _canopyGo = null;
            _linesGo = null;
            _pilotGo = null;
        }

        const HideFlags GenFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;

        GameObject MakeChild(string childName)
        {
            Transform existing = transform.Find(childName);
            if (existing != null) Kill(existing.gameObject);
            GameObject go = new GameObject(childName);
            go.hideFlags = GenFlags;
            go.transform.SetParent(transform, false);
            return go;
        }

        static Material NewMaterial(float smoothness)
        {
            Material m = null;
            Material template = Resources.Load<Material>("Paraglider/WingCloth");
            if (template != null)
            {
                m = new Material(template);
            }
            else
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                m = new Material(sh);
            }
            m.hideFlags = GenFlags;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            return m;
        }

        /// <summary>URP Lit malzemesini yarı saydam (alfa karışımlı) hale getirir.</summary>
        internal static void MakeTransparent(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            SetColor(m, c);
        }

        static void SetTex(Material m, Texture t)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", t);
        }

        // Enzo 3 deseni: renk sınırının veter oranı (hücum kenarından), yarı açıklık oranına göre.
        // Sınırın önü (hücum kenarı tarafı) Zone 1, arkası Zone 2 rengidir. Tam ortada Zone 2 rengi sivri bir
        // V ile hücum kenarına doğru iner; iki yanında Zone 1 veterin yarısını biraz geçen düz bir omuz
        // yapar; yarı açıklığın ~%57'sinde firar kenarına ve uca doğru uzanan tek bir sivri boynuz vardır;
        // boynuzdan sonra Zone 1 hücum kenarı boyunca incelerek uca kadar sürer.
        static readonly float[] PatternEta =
            { 0f, 0.012f, 0.03f, 0.06f, 0.10f, 0.16f, 0.25f, 0.35f, 0.44f, 0.50f, 0.54f, 0.565f, 0.578f, 0.592f, 0.62f, 0.70f, 0.80f, 0.90f, 1f };
        static readonly float[] PatternU =
            { 0.20f, 0.33f, 0.44f, 0.52f, 0.57f, 0.60f, 0.60f, 0.58f, 0.57f, 0.60f, 0.67f, 0.74f, 0.80f, 0.50f, 0.42f, 0.34f, 0.26f, 0.18f, 0.10f };

        static float PatternSplit(float eta)
        {
            eta = Mathf.Clamp01(eta);
            for (int i = 1; i < PatternEta.Length; i++)
                if (eta <= PatternEta[i])
                    return Mathf.Lerp(PatternU[i - 1], PatternU[i], (eta - PatternEta[i - 1]) / (PatternEta[i] - PatternEta[i - 1]));
            return 0.10f;
        }

        readonly Texture2D[] _patternTex = new Texture2D[2];
        readonly Color[] _patternC1 = new Color[2], _patternC2 = new Color[2];

        /// <summary>
        /// Desen dokusu. lower = false: üst yüzey, tam renk. lower = true: beyaz alt yüzey; kumaş incedir ve
        /// hafif saydamdır, üst yüzeyin deseni içinden soluk bir gölge gibi görünür. Hücum kenarı şeridi ve
        /// kanat uçları alt yüzeyde de üst yüzeyin rengindedir (kumaş hücum kenarından alta döner).
        /// </summary>
        Texture2D PatternTexture(Color c1, Color c2, bool lower)
        {
            int slot = lower ? 1 : 0;
            if (_patternTex[slot] != null && _patternC1[slot] == c1 && _patternC2[slot] == c2) return _patternTex[slot];
            const int w = 1024, h = 256;
            if (_patternTex[slot] == null)
            {
                Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
                tex.name = lower ? "WingPatternLower" : "WingPattern";
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.anisoLevel = 4;
                tex.hideFlags = HideFlags.HideAndDontSave;
                _patternTex[slot] = tex;
            }
            Color white = new Color(0.96f, 0.96f, 0.95f);
            Color32[] pix = new Color32[w * h];
            for (int x = 0; x < w; x++)
            {
                float eta = Mathf.Abs(2f * (x + 0.5f) / w - 1f);
                float split = PatternSplit(eta);
                float tip = Mathf.Clamp01((eta - 0.955f) / 0.012f);            // uç: renkli
                for (int y = 0; y < h; y++)
                {
                    float u = (y + 0.5f) / h;
                    float k = Mathf.Clamp01((u - split) * h * 0.5f + 0.5f);      // sınırda bir piksellik yumuşak geçiş
                    Color c = Color.Lerp(c1, c2, k);
                    if (lower)
                    {
                        float band = Mathf.Clamp01((0.055f - u) / 0.012f);        // hücum kenarı şeridi: renkli
                        // İçinden görünen desen: firar kenarına doğru (kumaşlar birbirine yaklaşır) biraz artar.
                        float show = 0.14f + 0.10f * u;
                        c = Color.Lerp(Color.Lerp(white, c, show), c, Mathf.Max(band, tip));
                    }
                    pix[y * w + x] = c;
                }
            }
            _patternTex[slot].SetPixels32(pix);
            _patternTex[slot].Apply(true);
            _patternC1[slot] = c1;
            _patternC2[slot] = c2;
            return _patternTex[slot];
        }

        static void SetColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        void EnsureObjects()
        {
            if (_canopyGo == null)
            {
                _canopyGo = MakeChild(CanopyName);
                MeshFilter mf = _canopyGo.AddComponent<MeshFilter>();
                MeshRenderer mr = _canopyGo.AddComponent<MeshRenderer>();
                _canopyMesh = new Mesh();
                _canopyMesh.name = "Enzo3Canopy";
                _canopyMesh.hideFlags = GenFlags;
                mf.sharedMesh = _canopyMesh;
                _canopyMats = new Material[CanopySubCount];
                for (int i = 0; i < CanopySubCount; i++) _canopyMats[i] = NewMaterial(0.25f);
                mr.sharedMaterials = _canopyMats;
            }
            if (_linesGo == null)
            {
                _linesGo = MakeChild(LinesName);
                MeshFilter mf = _linesGo.AddComponent<MeshFilter>();
                MeshRenderer mr = _linesGo.AddComponent<MeshRenderer>();
                _linesMesh = new Mesh();
                _linesMesh.name = "Enzo3Lines";
                _linesMesh.hideFlags = GenFlags;
                mf.sharedMesh = _linesMesh;
                _lineMats = new Material[LineSubCount];
                for (int i = 0; i < LineSubCount; i++) _lineMats[i] = NewMaterial(0.1f);
                mr.sharedMaterials = _lineMats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (_pilotGo == null)
            {
                _pilotGo = MakeChild(PilotName);
                MeshFilter mf = _pilotGo.AddComponent<MeshFilter>();
                MeshRenderer mr = _pilotGo.AddComponent<MeshRenderer>();
                _harnessMesh = new Mesh();
                _harnessMesh.name = "GenieRace5";
                _harnessMesh.hideFlags = GenFlags;
                mf.sharedMesh = _harnessMesh;
                _pilotMat = NewMaterial(0.3f);
                _stripeMat = NewMaterial(0.3f);
                SetColor(_pilotMat, new Color(0.25f, 0.26f, 0.29f));   // koyu antrasit (melanj gri) gövde
                _darkMat = NewMaterial(0.15f);
                SetColor(_darkMat, new Color(0.05f, 0.05f, 0.06f));    // siyah neopren etek, dikişler
                SetColor(_stripeMat, new Color(0.86f, 0.07f, 0.10f));  // kırmızı şerit
                mr.sharedMaterials = new Material[] { _pilotMat, _stripeMat, _darkMat };
                _helmet = AddPrimitive(_pilotGo.transform, PrimitiveType.Sphere, "Helmet",
                    Vector3.zero, Vector3.zero, new Vector3(0.25f, 0.25f, 0.25f));
                _helmetMat = NewMaterial(0.6f);
                MeshRenderer hmr = _helmet.GetComponent<MeshRenderer>();
                if (hmr != null) hmr.sharedMaterials = new Material[] { _helmetMat, _darkMat };
                _helmetMesh = new Mesh();
                _helmetMesh.name = "Helmet";
                _helmetMesh.hideFlags = GenFlags;
                MeshFilter hmf = _helmet.GetComponent<MeshFilter>();
                if (hmf != null) hmf.sharedMesh = _helmetMesh;
                _helmet.localPosition = Vector3.zero;
                _helmet.localRotation = Quaternion.identity;
                _helmet.localScale = Vector3.one;
            }
        }

        // ------------------------------------------------------------------ harness (GIN Genie Race 5)

        // GIN Genie Race 5 gövde profili (M beden, metre). t = 0 burun (ayak ucu) .. 1 kuyruk ucu.
        // Yükseklikler "referans hattına" göredir: referans = pilotun önündeki kokpit üst yüzeyi.
        // Değerler üreticinin yandan çekilmiş uçuş fotoğrafındaki orantılardan ölçülmüştür (tahmini):
        //  - küt, yuvarlak burun; üst hat kokpite doğru yükselir
        //  - kokpitin arkasında pilotun oturduğu alçak açıklık (t 0.38-0.50)
        //  - başın hemen arkasında başlayan, üstü düze yakın, uzun kuyruk kaportası
        //  - kaporta yukarıdan bakınca incelir ve dikey bir kenarla biter
        // Referans hattı (yükseklik 0) = yandaki kırmızı şerit. Değerler üreticinin yandan çekilmiş
        // uçuş fotoğrafından, şeride göre ölçülmüştür (boy 2.73 m kabul edilerek). Şerit burunda
        // gövdenin ortasından, kuyrukta alt kenarından geçer.
        static readonly float[] HarnessT   = { 0f,     0.012f, 0.03f,  0.068f, 0.185f, 0.30f,  0.36f,  0.41f,  0.445f, 0.525f, 0.565f, 0.60f,  0.75f,  1f };
        static readonly float[] HarnessTop = { 0.07f,  0.11f,  0.14f,  0.16f,  0.26f,  0.36f,  0.41f,  0.40f,  0.21f,  0.21f,  0.44f,  0.46f,  0.42f,  0.37f };
        static readonly float[] HarnessBot = { -0.07f, -0.10f, -0.12f, -0.16f, -0.21f, -0.24f, -0.245f,-0.25f, -0.25f, -0.25f, -0.21f, -0.18f, -0.13f, -0.005f };
        static readonly float[] HarnessW   = { 0.16f,  0.22f,  0.26f,  0.30f,  0.40f,  0.48f,  0.52f,  0.54f,  0.54f,  0.54f,  0.52f,  0.50f,  0.30f,  0.035f };
        /// <summary>Kesit süper-elips üssü (2 = elips; büyüdükçe köşeler dolgunlaşır).</summary>
        const float HarnessSectionPower = 2.78f;

        static float SegSlope(float[] xs, float[] ys, int i)
        {
            return (ys[i + 1] - ys[i]) / Mathf.Max(xs[i + 1] - xs[i], 1e-5f);
        }

        // Monoton kübik (PCHIP) düğüm eğimi: taşma ve dalgalanma yapmaz.
        static float KnotSlope(float[] xs, float[] ys, int k)
        {
            int n = xs.Length;
            if (k <= 0) return SegSlope(xs, ys, 0);
            if (k >= n - 1) return SegSlope(xs, ys, n - 2);
            float d0 = SegSlope(xs, ys, k - 1);
            float d1 = SegSlope(xs, ys, k);
            if (d0 * d1 <= 0f) return 0f;
            float h0 = xs[k] - xs[k - 1];
            float h1 = xs[k + 1] - xs[k];
            float w1 = 2f * h1 + h0;
            float w2 = h1 + 2f * h0;
            return (w1 + w2) / (w1 / d0 + w2 / d1);
        }

        /// <summary>Düğümlerden geçen pürüzsüz, taşmasız eğri.</summary>
        static float Profile(float[] xs, float[] ys, float t)
        {
            int n = xs.Length;
            if (t <= xs[0]) return ys[0];
            if (t >= xs[n - 1]) return ys[n - 1];
            int i = 0;
            while (i < n - 2 && t > xs[i + 1]) i++;
            float h = Mathf.Max(xs[i + 1] - xs[i], 1e-5f);
            float u = Mathf.Clamp01((t - xs[i]) / h);
            float m0 = KnotSlope(xs, ys, i) * h;
            float m1 = KnotSlope(xs, ys, i + 1) * h;
            float u2 = u * u;
            float u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * ys[i] + (u3 - 2f * u2 + u) * m0
                   + (-2f * u3 + 3f * u2) * ys[i + 1] + (u3 - u2) * m1;
        }

        const float HarnessPitchDeg = -2f;
        /// <summary>Karabinaların bulunduğu istasyon ve karabinaların referans hattına göre yüksekliği.</summary>
        const float HarnessCarabinerT = 0.43f;
        const float HarnessCarabinerRef = 0.27f;

        static Vector3 HarnessDir
        {
            get { return new Vector3(0f, Mathf.Sin(HarnessPitchDeg * Mathf.Deg2Rad), Mathf.Cos(HarnessPitchDeg * Mathf.Deg2Rad)); }
        }

        static Vector3 HarnessUp
        {
            get { Vector3 d = HarnessDir; return new Vector3(0f, d.z, -d.y); }
        }

        float HarnessScale { get { return GenieRace5Data.Get(harnessSize).seatWidthCm / 33f; } }

        /// <summary>
        /// Harness yerel uzayında nokta: t istasyonu, referans hattına göre yükseklik (m) ve yana ofset (m).
        /// Orijin (0,0,0) iki karabinanın orta noktasıdır.
        /// </summary>
        Vector3 HarnessPoint(float t, float refHeight, float x)
        {
            GenieRace5Spec hs = GenieRace5Data.Get(harnessSize);
            float k = HarnessScale;
            return HarnessDir * ((HarnessCarabinerT - t) * hs.bodyLengthM)
                   + HarnessUp * ((refHeight - HarnessCarabinerRef) * k)
                   + new Vector3(x * k, 0f, 0f);
        }

        /// <summary>Harness gövdesinin t istasyonundaki merkez, genişlik ve yüksekliği (kanat yerel uzayı).</summary>
        void HarnessFrame(float t, out Vector3 center, out float w, out float h)
        {
            float k = HarnessScale;
            float top = Profile(HarnessT, HarnessTop, t);
            float bot = Profile(HarnessT, HarnessBot, t);
            w = Profile(HarnessT, HarnessW, t) * k;
            // Masaüstü pilot bakışı: koza karabinaların hizasında genişler (kolonlar gövdeden çıksın, arada boşluk
            // kalmasın; gerçek kozada kokpitin iki yanı kolonlara kadar yükselir).
            if (DesktopPilotView)
            {
                float bump = Mathf.Clamp01(1f - Mathf.Abs(t - 0.44f) / 0.11f);
                w *= 1f + 0.24f * bump * bump * (3f - 2f * bump);
            }
            h = Mathf.Max(0.02f, top - bot) * k;
            center = HarnessPoint(t, 0.5f * (top + bot), 0f) - HarnessUp * NoseDrop(t);
        }

        /// <summary>Masaüstü / telefon pilot bakışı (gözlük değil): gözlükteki yerleşim dondurulduğu için ayrı tutulur.</summary>
        bool DesktopPilotView { get { return firstPerson && !VRBridge.Active; } }

        /// <summary>
        /// Masaüstü pilot bakışında kozanın ön yarısı aşağı iner ve burnu aşağı eğilir (kullanıcı: "ön görünümü biraz
        /// aşağı indir, burnunu biraz aşağı eğ"): pilotun önünden (t = 0,52) buruna doğru artan düşüş, burunda ~24 cm
        /// (yaklaşık 8° eğim + 4 cm genel iniş). Gözlükte ve dış görünüşte sıfırdır.
        /// </summary>
        float NoseDrop(float t)
        {
            if (!DesktopPilotView) return 0f;
            float u = Mathf.Clamp01((0.52f - t) / 0.52f);
            return 0.31f * u + 0.04f * Mathf.Clamp01(u * 8f);
        }

        static void AddCapTri(Vector3[] verts, List<int> list, int c, int a, int b, Vector3 inside)
        {
            Vector3 n = Vector3.Cross(verts[a] - verts[c], verts[b] - verts[c]);
            Vector3 outward = verts[c] - inside;
            if (Vector3.Dot(n, outward) >= 0f)
            {
                list.Add(c); list.Add(a); list.Add(b);
            }
            else
            {
                list.Add(c); list.Add(b); list.Add(a);
            }
        }

        // Birinci şahısta kozanın üst yarısının basıklığı. Gözlükte 0,40 (kullanıcı orayı dondurdu); masaüstü /
        // telefon pilot bakışında daha alçak (kullanıcı: "harnes ucu biraz aşağı insin").
        float HarnessDeckK { get { return VRBridge.Active ? 0.40f : 0.24f; } }

        void BuildHarness()
        {
            if (_harnessMesh == null) return;
            const int stations = 110;
            const int ring = 24;
            Vector3 up = HarnessUp;
            Vector3 right = Vector3.right;

            List<Vector3> verts = new List<Vector3>(stations * ring + 600);
            Vector3[] centers = new Vector3[stations];
            for (int s = 0; s < stations; s++)
            {
                float t = s / (float)(stations - 1);
                Vector3 c;
                float w, h;
                HarnessFrame(t, out c, out w, out h);
                centers[s] = c;
                for (int j = 0; j < ring; j++)
                {
                    float a = j * (2f * Mathf.PI / ring);
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    float ex = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), 2f / HarnessSectionPower);
                    float ey = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), 2f / HarnessSectionPower);
                    // Birinci şahıs: kozanın üst yarısı basıktır (yüksekliğin %40'ı). Tam yüksekliğiyle burun
                    // görüşün ortasına kadar çıkıyor, üstü açılınca da içi görünüyordu; basık ve kapalı bir güverte
                    // olarak görüşün altında kalır.
                    if (firstPerson && sa > 0f) ey *= HarnessDeckK;
                    verts.Add(c + right * (0.5f * w * ex) + up * (0.5f * h * ey));
                }
            }

            List<int> body = new List<int>(stations * ring * 6);
            List<int> stripe = new List<int>(2048);
            List<int> dark = new List<int>(4096);
            int ms = stations / 2;
            Vector3 qa = verts[ms * ring];
            Vector3 qb = verts[ms * ring + 1];
            Vector3 qc = verts[(ms + 1) * ring + 1];
            bool flip = Vector3.Dot(Vector3.Cross(qb - qa, qc - qa), qa - centers[ms]) < 0f;
            for (int s = 0; s < stations - 1; s++)
            {
                float t = (s + 0.5f) / (stations - 1);
                // Pilot açıklığının çevresi (üst yarı) siyah neopren etek; burun başlığı da koyu.
                bool skirtZone = t > 0.425f && t < 0.555f;
                bool noseCap = t < 0.022f;
                for (int j = 0; j < ring; j++)
                {
                    int j1 = (j + 1) % ring;
                    int a = s * ring + j;
                    int b = s * ring + j1;
                    int c = (s + 1) * ring + j1;
                    int d = (s + 1) * ring + j;
                    bool upper = j >= 1 && j <= 10;
                    // Birinci şahıs: koza kapalı bir borudur ve pilot kabuğun içinden geçer; içeriden bakınca
                    // kabuğun üst yarısı pilotun gövdesini, omuzlarını ve üst kollarını örtüyordu. Kokpitin
                    // arkasında üst yarı çizilmez: pilot açık bir teknede oturur gibi kendi gövdesini görür.
                    if (firstPerson && upper && t > 0.445f) continue;
                    AddQuad((skirtZone && upper) || noseCap ? dark : body, a, b, c, d, flip);
                }
            }

            // Burun ve kuyruk uçlarını kapat
            int noseC = verts.Count;
            verts.Add(centers[0]);
            int tailC = verts.Count;
            verts.Add(centers[stations - 1]);
            Vector3[] capVerts = verts.ToArray();
            for (int j = 0; j < ring; j++)
            {
                int j1 = (j + 1) % ring;
                AddCapTri(capVerts, dark, noseC, j, j1, centers[1]);
                AddCapTri(capVerts, body, tailC, (stations - 1) * ring + j, (stations - 1) * ring + j1, centers[stations - 2]);
            }

            // Kırmızı şerit: burundan kuyruğa ince bant; kuyruk ucunda genişleyip kırmızı blok olur.
            AddHarnessRibbon(verts, stripe, 0.022f, 0.992f, 0f, 0f, 0.010f, 0.010f);
            AddHarnessRibbon(verts, stripe, 0.86f, 0.992f, 0f, 0f, 0.012f, 0.050f);
            // Kuyruk kaportasındaki yatay dikiş çizgileri (şişme bölmeler)
            if (!firstPerson)       // kuyruk kaportasının üstü birinci şahısta çizilmez; dikişleri de
                for (int q = 1; q <= 5; q++)
                    AddHarnessRibbon(verts, dark, 0.585f, 0.995f, q / 6f, 1f, 0.004f, 0.004f);
            // Burun üstündeki havalandırma ızgarası
            AddHarnessRibbon(verts, dark, 0.06f, 0.16f, 0.80f, 1f, 0.018f, 0.018f);

            _harnessMesh.Clear();
            _harnessMesh.SetVertices(verts);
            _harnessMesh.subMeshCount = 3;
            _harnessMesh.SetTriangles(body, 0);
            _harnessMesh.SetTriangles(stripe, 1);
            _harnessMesh.SetTriangles(dark, 2);
            _harnessMesh.RecalculateNormals();
            _harnessMesh.RecalculateBounds();
        }

        /// <summary>
        /// Gövde yüzeyinin hemen dışına, boyuna uzanan ince bir bant ekler (iki yanda).
        /// Yükseklik: mode = 0 ise referans hattına göre sabit (level, metre);
        /// mode = 1 ise alt-üst arasındaki oran (level 0..1).
        /// </summary>
        void AddHarnessRibbon(List<Vector3> verts, List<int> tris, float t0, float t1, float level, float mode,
            float halfStart, float halfEnd)
        {
            const int steps = 60;
            Vector3 up = HarnessUp;
            Vector3 right = Vector3.right;
            float k = HarnessScale;
            int prevRow = -1;
            for (int i = 0; i <= steps; i++)
            {
                float f = i / (float)steps;
                float t = Mathf.Lerp(t0, t1, f);
                Vector3 c;
                float w, h;
                HarnessFrame(t, out c, out w, out h);
                float top = Profile(HarnessT, HarnessTop, t);
                float bot = Profile(HarnessT, HarnessBot, t);
                float refH = mode > 0.5f ? Mathf.Lerp(bot, top, level) : level;
                float half = Mathf.Lerp(halfStart, halfEnd, f) * k;
                float yMid = (refH - 0.5f * (top + bot)) * k;
                int row = verts.Count;
                for (int e = 0; e < 2; e++)
                {
                    float yOff = yMid + (e == 0 ? -half : half);
                    float yn = Mathf.Clamp(Mathf.Abs(yOff) / Mathf.Max(0.5f * h, 1e-4f), 0f, 0.995f);
                    float xr = 0.5f * w * Mathf.Pow(1f - Mathf.Pow(yn, HarnessSectionPower), 1f / HarnessSectionPower) + 0.004f;
                    float yc = Mathf.Clamp(yOff, -0.5f * h, 0.5f * h);
                    if (firstPerson && yc > 0f) yc *= HarnessDeckK;        // basık üst yarının yüzeyinde kalsın
                    verts.Add(c + up * yc + right * xr);
                    verts.Add(c + up * yc - right * xr);
                }
                if (prevRow >= 0)
                {
                    tris.Add(prevRow); tris.Add(row + 2); tris.Add(prevRow + 2);
                    tris.Add(prevRow); tris.Add(row); tris.Add(row + 2);
                    tris.Add(prevRow + 1); tris.Add(prevRow + 3); tris.Add(row + 3);
                    tris.Add(prevRow + 1); tris.Add(row + 3); tris.Add(row + 1);
                }
                prevRow = row;
            }
        }

        Transform AddPrimitive(Transform parent, PrimitiveType type, string partName, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = partName;
            go.hideFlags = GenFlags;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Kill(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = _pilotMat;
            return go.transform;
        }

        void ApplyColors()
        {
            Color c1 = OzoneColours.GetZone1(zone1).color;
            Color c2 = OzoneColours.GetZone2(zone2).color;
            Color white = new Color(0.95f, 0.95f, 0.95f);
            if (_canopyMats != null)
            {
                // Renk sınırı düz bir çizgi değildir: Enzo 3 deseni (sivri boynuzlu dalga) dokuyla çizilir.
                Texture2D pattern = PatternTexture(c1, c2, false);
                Texture2D lowPattern = whiteLowerSurface ? PatternTexture(c1, c2, true) : pattern;
                Color full = Color.white;
                SetTex(_canopyMats[SubZone1], pattern); SetColor(_canopyMats[SubZone1], full);
                SetTex(_canopyMats[SubZone2], pattern); SetColor(_canopyMats[SubZone2], full);
                SetTex(_canopyMats[SubLower1], lowPattern); SetColor(_canopyMats[SubLower1], full);
                SetTex(_canopyMats[SubLower2], lowPattern); SetColor(_canopyMats[SubLower2], full);
                // Hücre ağzı bir boşluktur: içeriden kanat kumaşının gölgede kalan iç yüzü görünür.
                Color inner = whiteLowerSurface ? white : c1;
                SetColor(_canopyMats[SubInlet], new Color(inner.r * 0.55f, inner.g * 0.55f, inner.b * 0.55f, 1f));
                // Yazı ve amblem: beyaz / açık renkli alt yüzeyde siyah, koyu / canlı renkte beyaz.
                Color lowA = whiteLowerSurface ? white : c1, lowB = whiteLowerSurface ? white : c2;
                float lum = 0.5f * (0.299f * (lowA.r + lowB.r) + 0.587f * (lowA.g + lowB.g) + 0.114f * (lowA.b + lowB.b));
                SetColor(_canopyMats[SubLogo], lum > 0.62f ? new Color(0.04f, 0.04f, 0.05f) : new Color(0.97f, 0.97f, 0.97f));
            }
            SetColor(_helmetMat, OzoneColours.GetHelmet(helmet).color);
            if (_lineMats != null)
            {
                SetColor(_lineMats[SubLine], new Color(0.80f, 0.74f, 0.55f));      // kılıfsız aramid
                SetColor(_lineMats[SubBrakeLine], new Color(0.42f, 0.90f, 0.16f)); // fren hattı: açık yeşil (Enzo 3 fotoğrafı)
                SetColor(_lineMats[SubRiserA], new Color(0.12f, 0.33f, 0.85f));    // renkli (mavi) A kolonu
                SetColor(_lineMats[SubRiserB], new Color(0.12f, 0.12f, 0.14f));
                SetColor(_lineMats[SubArm], new Color(0.20f, 0.30f, 0.45f));       // pilot ceketi
                SetColor(_lineMats[SubSkin], new Color(0.87f, 0.66f, 0.52f));      // ten rengi
                SetColor(_lineMats[SubScreen], new Color(0.62f, 0.80f, 0.70f));    // alet ekranı
                SetColor(_lineMats[SubRed], new Color(0.95f, 0.95f, 0.93f));       // harness yazısı (beyaz)
                SetColor(_lineMats[SubYellow], new Color(0.45f, 0.24f, 0.13f));    // ahşap tutamak (kahverengi)
                SetColor(_lineMats[SubMetal], new Color(0.62f, 0.63f, 0.65f));
                if (_lineMats[SubMetal].HasProperty("_Metallic")) _lineMats[SubMetal].SetFloat("_Metallic", 0.8f);
                if (_lineMats[SubMetal].HasProperty("_Smoothness")) _lineMats[SubMetal].SetFloat("_Smoothness", 0.75f);
                SetColor(_lineMats[SubCarab], new Color(0.52f, 0.05f, 0.06f));     // karabina: koyu kırmızı
                if (_lineMats[SubCarab].HasProperty("_Metallic")) _lineMats[SubCarab].SetFloat("_Metallic", 0.55f);
                if (_lineMats[SubCarab].HasProperty("_Smoothness")) _lineMats[SubCarab].SetFloat("_Smoothness", 0.70f);
                // Aynalı mavi gözlük camı: opak, metalik, çok parlak (gökyüzünü yansıtır).
                SetColor(_lineMats[SubVisor], new Color(0.10f, 0.50f, 0.95f));
                if (_lineMats[SubVisor].HasProperty("_Metallic")) _lineMats[SubVisor].SetFloat("_Metallic", 0.85f);
                if (_lineMats[SubVisor].HasProperty("_Smoothness")) _lineMats[SubVisor].SetFloat("_Smoothness", 0.96f);
            }
        }

        // ------------------------------------------------------------------ kanopi

        void BuildCanopy()
        {
            RibFrame[] ribs = _geometry.ribs;
            int cells = ribs.Length - 1;
            int nSub = CellT.Length;
            int sections = cells * nSub + 1;
            int nU = UpperU.Length;
            int nL = LowerU.Length;
            int ring = nU + 1 + nL;

            Vector3[] verts = new Vector3[sections * ring + 2];
            // Desen dokusu için: x = açıklık boyunca konum (0 sol uç, 1 sağ uç), y = veter oranı.
            Vector2[] uvs = new Vector2[sections * ring + 2];
            float halfSpanM = Mathf.Max(_geometry.halfSpan, 0.01f);
            List<int>[] tris = new List<int>[CanopySubCount];
            for (int i = 0; i < CanopySubCount; i++) tris[i] = new List<int>();

            for (int sec = 0; sec < sections; sec++)
            {
                int cell = Mathf.Min(sec / nSub, cells - 1);
                int j = sec - cell * nSub;
                float t = j < nSub ? CellT[j] : 1f;
                RibFrame f = (j == 0) ? ribs[cell] : RibFrame.Lerp(ribs[cell], ribs[cell + 1], t);
                float cellW = Mathf.Abs(ribs[cell + 1].s - ribs[cell].s);
                float bulge = 4f * t * (1f - t) * 0.09f * ballooning * cellW / Mathf.Max(f.chord, 0.01f)
                              * (1f - Mathf.Clamp01(f.deflate));

                int o = sec * ring;
                float spanU = Mathf.Clamp01(0.5f + 0.5f * f.s / halfSpanM);
                for (int i = 0; i < nU; i++) uvs[o + i] = new Vector2(spanU, UpperU[i]);
                uvs[o + nU] = new Vector2(spanU, 0f);
                for (int i = 0; i < nL; i++) uvs[o + nU + 1 + i] = new Vector2(spanU, LowerU[i]);
                for (int i = 0; i < nU; i++)
                {
                    float u = UpperU[i];
                    float v = WingAirfoil.Upper(u) + bulge * BalloonShape(u);
                    WingAirfoil.ApplyFlap(ref u, ref v, f.brakeDeg);
                    WingAirfoil.ApplyCollapse(ref u, ref v, f.foldU, f.foldAng, f.deflate);
                    verts[o + i] = f.Point(u, v);
                }
                {
                    float u0 = 0f;
                    float v0 = WingAirfoil.Upper(0f);
                    WingAirfoil.ApplyCollapse(ref u0, ref v0, f.foldU, f.foldAng, f.deflate);
                    verts[o + nU] = f.Point(u0, v0);
                }
                for (int i = 0; i < nL; i++)
                {
                    float u = LowerU[i];
                    float v = WingAirfoil.Lower(u, f.inletOpen);
                    if (u > Enzo3Data.InletBottom) v -= 0.6f * bulge * BalloonShape(u);
                    WingAirfoil.ApplyFlap(ref u, ref v, f.brakeDeg);
                    WingAirfoil.ApplyCollapse(ref u, ref v, f.foldU, f.foldAng, f.deflate);
                    verts[o + nU + 1 + i] = f.Point(u, v);
                }
            }

            // Sarım yönü kontrolü: merkezdeki bir üst yüzey dörtgeninin normali yukarı bakmalı.
            bool flip;
            {
                int sec = sections / 2;
                int o = sec * ring;
                Vector3 a = verts[o + 6];
                Vector3 b = verts[o + 7];
                Vector3 c = verts[o + ring + 7];
                flip = Vector3.Cross(b - a, c - a).y < 0f;
            }

            for (int sec = 0; sec < sections - 1; sec++)
            {
                int cell = sec / nSub;
                float open = 0.5f * (ribs[cell].inletOpen + ribs[cell + 1].inletOpen);
                for (int strip = 0; strip < ring - 1; strip++)
                {
                    int sub;
                    if (strip < nU)
                    {
                        // üst yüzey: şerit, UpperU[strip] (firar tarafı) ile bir sonraki nokta arasında
                        sub = UpperU[strip] > ZoneSplit + 0.0001f ? SubZone2 : SubZone1;
                    }
                    else
                    {
                        int li = strip - nU; // şerit, LowerU[li-1] ile LowerU[li] arasında (li = 0: hücum kenarı)
                        int jj = sec - cell * nSub;
                        if (li == 3 && open > 0.5f && jj >= 1 && jj <= 2) sub = SubInlet;
                        else sub = LowerU[li] > ZoneSplit + 0.0001f ? SubLower2 : SubLower1;
                    }
                    int a = sec * ring + strip;
                    int b = a + 1;
                    int c = b + ring;
                    int d = a + ring;
                    AddQuad(tris[sub], a, b, c, d, flip);
                }
            }

            // Uç kapakları
            int capL = sections * ring;
            int capR = capL + 1;
            uvs[capL] = new Vector2(0f, 0.5f);
            uvs[capR] = new Vector2(1f, 0.5f);
            AddCap(verts, tris[SubLower1], 0, ring, capL, -1f);
            AddCap(verts, tris[SubLower1], (sections - 1) * ring, ring, capR, 1f);

            // Alt yüzeydeki yazılar: kumaşın o anki biçimine oturur, kapanmada onunla birlikte buruşur.
            {
                if (_decalV == null) _decalV = new List<Vector3>(2048);
                _decalV.Clear();
                BuildDecals(_decalV, tris[SubLogo], verts.Length);
                if (_decalV.Count > 0)
                {
                    Vector3[] all = new Vector3[verts.Length + _decalV.Count];
                    verts.CopyTo(all, 0);
                    _decalV.CopyTo(all, verts.Length);
                    verts = all;
                    Vector2[] allUv = new Vector2[verts.Length];
                    uvs.CopyTo(allUv, 0);
                    uvs = allUv;
                }
            }

            _canopyMesh.Clear();
            _canopyMesh.vertices = verts;
            _canopyMesh.uv = uvs;
            _canopyMesh.subMeshCount = CanopySubCount;
            for (int i = 0; i < CanopySubCount; i++) _canopyMesh.SetTriangles(tris[i], i);
            _canopyMesh.RecalculateNormals();
            _canopyMesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------ kanat yazıları

        List<Vector3> _decalV;

        // Harfler sivri uçlu "bıçak" darbelerinden oluşur (Enzo 3 logosundaki hat tarzı): her darbe bir
        // eğridir (başlangıç, kontrol, bitiş noktası) ve iki ucunda sıfıra inen bir kalınlığı vardır.
        // Değerler: x0, y0, xk, yk, x1, y1, kalınlık (harf yüksekliğinin oranı). Harf kutusu 0..1.
        static readonly Dictionary<char, float[][]> BladeGlyphs = new Dictionary<char, float[][]>
        {
            // E: sağ üstten sola doğru inen uzun kavis, sol uçtan sağa süpüren alt kol, kısa orta çizgi.
            { 'E', new[] { new[] { 1.05f, 0.95f, 0.35f, 0.98f, -0.05f, 0.30f, 0.16f },
                           new[] { -0.05f, 0.32f, 0.30f, 0.02f, 1.00f, 0.05f, 0.13f },
                           new[] { 0.25f, 0.55f, 0.55f, 0.60f, 0.85f, 0.56f, 0.11f } } },
            // N: sol gövde, soldan taşan uçla başlayan çapraz, harfin üstüne taşan sivri sağ gövde.
            { 'N', new[] { new[] { 0.05f, 0.00f, 0.12f, 0.50f, 0.20f, 0.95f, 0.14f },
                           new[] { -0.05f, 0.92f, 0.40f, 0.75f, 0.72f, 0.00f, 0.17f },
                           new[] { 0.70f, 0.00f, 0.80f, 0.60f, 0.98f, 1.25f, 0.14f } } },
            // Z: soldan taşan üst kol, çapraz, sağa uzun süpüren alt kol.
            { 'Z', new[] { new[] { -0.05f, 0.82f, 0.45f, 1.00f, 1.00f, 0.98f, 0.14f },
                           new[] { 1.00f, 0.98f, 0.55f, 0.55f, 0.12f, 0.05f, 0.17f },
                           new[] { 0.10f, 0.08f, 0.60f, -0.02f, 1.25f, 0.10f, 0.14f } } },
            { 'O', new[] { new[] { 0.50f, 1.00f, -0.15f, 0.50f, 0.50f, 0.00f, 0.17f },
                           new[] { 0.50f, 1.00f, 1.15f, 0.50f, 0.50f, 0.00f, 0.17f } } },
            // 3: düz üst kol, içe kırılan köşe, sola doğru sivrilen büyük alt kavis.
            { '3', new[] { new[] { 0.00f, 0.98f, 0.55f, 1.08f, 0.95f, 0.95f, 0.12f },
                           new[] { 0.95f, 0.95f, 0.75f, 0.70f, 0.40f, 0.55f, 0.14f },
                           new[] { 0.40f, 0.55f, 1.30f, 0.45f, -0.05f, 0.00f, 0.17f } } },
        };

        // Ozone yazı markası ("OZONE"): geniş, eşit kalınlıkta, küt uçlu harfler (yazı düzleminde sağa yatırılır).
        static readonly Dictionary<char, float[][]> WordGlyphs = new Dictionary<char, float[][]>
        {
            { 'O', new[] { new[] { 0.50f, 0.90f, -0.22f, 0.90f, 0.06f, 0.50f, 0.20f, 3f },
                           new[] { 0.06f, 0.50f, -0.22f, 0.10f, 0.50f, 0.10f, 0.20f, 3f },
                           new[] { 0.50f, 0.10f, 1.22f, 0.10f, 0.94f, 0.50f, 0.20f, 3f },
                           new[] { 0.94f, 0.50f, 1.22f, 0.90f, 0.50f, 0.90f, 0.20f, 3f } } },
            { 'Z', new[] { new[] { 0.00f, 0.90f, 0.50f, 0.90f, 1.00f, 0.90f, 0.20f, 3f },
                           new[] { 1.00f, 0.90f, 0.50f, 0.50f, 0.00f, 0.10f, 0.20f, 3f },
                           new[] { 0.00f, 0.10f, 0.50f, 0.10f, 1.00f, 0.10f, 0.20f, 3f } } },
            { 'N', new[] { new[] { 0.06f, 0.00f, 0.06f, 0.50f, 0.06f, 1.00f, 0.20f, 3f },
                           new[] { 0.06f, 1.00f, 0.50f, 0.50f, 0.94f, 0.00f, 0.20f, 3f },
                           new[] { 0.94f, 0.00f, 0.94f, 0.50f, 0.94f, 1.00f, 0.20f, 3f } } },
            { 'E', new[] { new[] { 0.06f, 0.00f, 0.06f, 0.50f, 0.06f, 1.00f, 0.20f, 3f },
                           new[] { 0.06f, 0.90f, 0.50f, 0.90f, 1.00f, 0.90f, 0.20f, 3f },
                           new[] { 0.06f, 0.50f, 0.45f, 0.50f, 0.85f, 0.50f, 0.20f, 3f },
                           new[] { 0.06f, 0.10f, 0.50f, 0.10f, 1.00f, 0.10f, 0.20f, 3f } } },
        };

        // Ozone amblemi: yatık oval halka (sol alt ve sağ üst yanı kalın, araları ince) ve içinde, uçları
        // halkaya karışan Z. Kutu 0..1. Sekizinci değer uç biçimi: 0 iki ucu sivri, 1 başı küt, 2 sonu küt,
        // 3 iki ucu küt (kütler komşu darbeyle birleşir).
        static readonly float[][] OzoneEmblem =
        {
            new[] { 0.28f, 0.95f, 0.02f, 0.92f, 0.02f, 0.48f, 0.20f, 2f },     // halka: sol üst
            new[] { 0.02f, 0.48f, 0.02f, 0.03f, 0.72f, 0.05f, 0.20f, 1f },     // halka: sol alt, alta doğru incelir
            new[] { 0.72f, 0.05f, 0.98f, 0.08f, 0.98f, 0.52f, 0.20f, 2f },     // halka: sağ alt
            new[] { 0.98f, 0.52f, 0.98f, 0.97f, 0.28f, 0.95f, 0.20f, 1f },     // halka: sağ üst, üste doğru incelir
            new[] { 0.20f, 0.76f, 0.55f, 0.84f, 0.90f, 0.86f, 0.12f, 2f },     // Z: üst kol
            new[] { 0.90f, 0.86f, 0.50f, 0.50f, 0.10f, 0.14f, 0.15f, 3f },     // Z: çapraz
            new[] { 0.10f, 0.14f, 0.45f, 0.16f, 0.80f, 0.24f, 0.12f, 1f },     // Z: alt kol
        };

        /// <summary>
        /// Alt yüzeyde, açıklık boyunca s (m, sol -, sağ +) ve veter oranı u noktasının hemen dışındaki nokta.
        /// outward: yüzeyden dışarı (üst yüzeyden uzağa) doğru birim yön.
        /// </summary>
        Vector3 LowerSkin(float s, float u, float lift, out Vector3 outward)
        {
            RibFrame[] ribs = _geometry.ribs;
            int lo = 0, hi = ribs.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (ribs[mid].s <= s) lo = mid; else hi = mid;
            }
            float span = ribs[hi].s - ribs[lo].s;
            RibFrame f = RibFrame.Lerp(ribs[lo], ribs[hi], span > 1e-5f ? Mathf.Clamp01((s - ribs[lo].s) / span) : 0f);
            float ul = Mathf.Clamp(u, 0.02f, 0.98f), vl = WingAirfoil.Lower(ul, f.inletOpen);
            float uu = ul, vu = WingAirfoil.Upper(ul);
            WingAirfoil.ApplyFlap(ref ul, ref vl, f.brakeDeg);
            WingAirfoil.ApplyCollapse(ref ul, ref vl, f.foldU, f.foldAng, f.deflate);
            WingAirfoil.ApplyFlap(ref uu, ref vu, f.brakeDeg);
            WingAirfoil.ApplyCollapse(ref uu, ref vu, f.foldU, f.foldAng, f.deflate);
            Vector3 pl = f.Point(ul, vl), pu = f.Point(uu, vu);
            outward = pl - pu;
            float m = outward.magnitude;
            outward = m > 1e-4f ? outward / m : Vector3.down;
            return pl + outward * lift;
        }

        float ChordAt(float s)
        {
            RibFrame[] ribs = _geometry.ribs;
            int lo = 0, hi = ribs.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (ribs[mid].s <= s) lo = mid; else hi = mid;
            }
            float span = ribs[hi].s - ribs[lo].s;
            return Mathf.Lerp(ribs[lo].chord, ribs[hi].chord, span > 1e-5f ? Mathf.Clamp01((s - ribs[lo].s) / span) : 0f);
        }

        /// <summary>
        /// Bıçak darbelerini bir yüzeye işler. Darbe noktaları önce metre cinsinden düz bir yazı düzlemine
        /// (a: yazı yönü, b: harfin üstü) yerleşir, map bu düzlemi kanat yüzeyine taşır. İki yüzü de çizilir.
        /// </summary>
        static void AddBlades(List<Vector3> v, List<int> t, int baseIndex, float[][] strokes,
            float ox, float gw, float gh, System.Func<float, float, Vector3> map)
        {
            const int seg = 9;
            for (int si = 0; si < strokes.Length; si++)
            {
                float[] k = strokes[si];
                int first = baseIndex + v.Count;
                for (int i = 0; i <= seg; i++)
                {
                    float q = i / (float)seg, iq = 1f - q;
                    float px = ox + gw * (iq * iq * k[0] + 2f * iq * q * k[2] + q * q * k[4]);
                    float py = gh * (iq * iq * k[1] + 2f * iq * q * k[3] + q * q * k[5]);
                    float tx = gw * (2f * iq * (k[2] - k[0]) + 2f * q * (k[4] - k[2]));
                    float ty = gh * (2f * iq * (k[3] - k[1]) + 2f * q * (k[5] - k[3]));
                    float tl = Mathf.Sqrt(tx * tx + ty * ty);
                    if (tl < 1e-6f) { tx = 1f; ty = 0f; tl = 1f; }
                    int cap = k.Length > 7 ? (int)k[7] : 0;
                    float qq = cap == 3 ? 0.5f : cap == 1 ? 0.5f + 0.5f * q : cap == 2 ? 0.5f * q : q;
                    float hw = 0.5f * k[6] * gh * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * qq)), 0.7f);   // sin(pi) tam 0 değil, eksi çıkabilir: üs NaN verir
                    float nx = -ty / tl * hw, ny = tx / tl * hw;
                    v.Add(map(px + nx, py + ny));
                    v.Add(map(px - nx, py - ny));
                }
                // Arka yüz ayrı köşelerle çizilir: aynı köşeleri iki sarım yönünde kullanmak normalleri
                // sıfırlar ve yüzey ışıkta parlayıp kararır.
                int back = baseIndex + v.Count;
                int count = 2 * (seg + 1);
                for (int i = 0; i < count; i++) v.Add(v[first - baseIndex + i]);
                for (int i = 0; i < seg; i++)
                {
                    int a = first + 2 * i, b = a + 1, c = a + 2, d = a + 3;
                    t.Add(a); t.Add(b); t.Add(c); t.Add(b); t.Add(d); t.Add(c);
                    a = back + 2 * i; b = a + 1; c = a + 2; d = a + 3;
                    t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d);
                }
            }
        }

        /// <summary>
        /// Alt yüzeydeki yazılar. Her iki uçta veter boyunca (90° dönük) "ENZO 3": harflerin üstü kanat
        /// ucuna bakar (sağ uçta ENZO 3, sol uçta OZONE). Ortada, hücum kenarının hemen gerisinde Ozone amblemi. Yazı yönü her yerde
        /// alttan bakana düz (ayna görüntüsü olmadan) okunacak şekilde seçilir.
        /// </summary>
        void BuildDecals(List<Vector3> v, List<int> t, int baseIndex)
        {
            if (_geometry == null || _geometry.ribs == null || _geometry.ribs.Length < 4) return;
            const float lift = 0.022f;
            float half = _geometry.halfSpan;
            // Harfler geniş ve sağa yatıktır; süslü uçlar komşu harfin üstüne taşar (logodaki gibi).
            const float advance = 1.25f, glyphW = 1.15f, tall = 1.0f, shear = 0.30f;

            for (int sd = -1; sd <= 1; sd += 2)
            {
                // Gerçek kanattaki gibi: pilotun sağ ucunda "ENZO 3"; sol ucunda başında küçük amblemiyle
                // Ozone yazı markası.
                // Uçuştaki kanadın alttan fotoğrafına göre: pilotun sağ ucunda ENZO 3, sol ucunda başında
                // amblemiyle Ozone yazısı. İkisi de hücum kenarından firar kenarına doğru okunur.
                bool word = sd < 0;
                string text = word ? "OZONE" : "ENZO 3";
                const float emblemW = 2.0f, wordStart = 2.4f, wordAdvance = 1.2f, wordGlyphW = 1.0f;
                float unitsWide = 0f;
                for (int i = 0; i < text.Length; i++) unitsWide += text[i] == ' ' ? 0.5f : advance;
                unitsWide -= advance - glyphW;
                if (word) unitsWide = wordStart + (text.Length - 1) * wordAdvance + wordGlyphW;
                float sC = sd * 0.80f * half;
                float chord = ChordAt(sC);
                float length = 0.72f * chord;                // yazının boyu: fotoğraftaki gibi veterin çoğunu kaplar
                float unit = length / unitsWide;             // bir harf kutusunun eni (m)
                float height = unit * tall;
                int side = sd;
                // Harf üstünün baktığı yön (+ = pilotun sağı). Çevirme seçeneği yazıyı 180° döndürür.
                // Harflerin üstü iki uçta da pilotun soluna bakar: sağ uçta kanat ortasına, sol uçta kanat ucuna.
                // Harflerin üstü iki uçta da kanat ortasına bakar. Düz okunan yazıda bu, yönü belirler: sağ uçta
                // ENZO 3 hücum kenarından başlar ("3" arkada); sol uçta amblem arkada, yazı öne doğru okunur.
                float top = -sd * ((sd > 0 ? flipRightText : flipLeftText) ? -1f : 1f);
                // Yön denemesi: alttan bakana düz (ayna görüntüsü olmadan) okunmalı. Kamera için sağ x üst =
                // ileri (bakış yönü) olduğundan, yazı yönü x harf üstü bakandan UZAĞA (yüzeyin içine) dönük
                // olmalıdır; dışarı dönükse yazı ayna görüntüsüdür ve yön çevrilir.
                float dir = 1f;
                {
                    Vector3 o0, o1;
                    Vector3 p0 = LowerSkin(sC, 0.5f, lift, out o0);
                    Vector3 pa = LowerSkin(sC, 0.5f + 0.1f, lift, out o1);
                    Vector3 pb = LowerSkin(sC + top * 0.2f, 0.5f, lift, out o1);
                    if (Vector3.Dot(Vector3.Cross(pa - p0, pb - p0), o0) > 0f) dir = -1f;
                }
                float dirA = dir;
                System.Func<float, float, Vector3> map = (am, bm) =>
                {
                    Vector3 o;
                    float sheared = am + shear * (bm - 0.5f * height);       // eğik (italik) yazı
                    // Harflerin üstü iki uçta da aynı yöne (pilotun sağına) bakar: iki yazı da aynı yönde,
                    // firar kenarından hücum kenarına doğru okunur; soldaki baş aşağı durmaz.
                    return LowerSkin(sC + top * (bm - 0.5f * height), 0.5f + dirA * (sheared - 0.5f * length) / chord, lift, out o);
                };
                float x = 0f;
                if (word)
                {
                    AddBlades(v, t, baseIndex, OzoneEmblem, 0f, emblemW * unit, 0.9f * unit, map);
                    x = wordStart;
                    for (int i = 0; i < text.Length; i++)
                    {
                        float[][] ws;
                        if (WordGlyphs.TryGetValue(text[i], out ws))
                            AddBlades(v, t, baseIndex, ws, x * unit, wordGlyphW * unit, 0.8f * unit, map);
                        x += wordAdvance;
                    }
                    continue;
                }
                for (int i = 0; i < text.Length; i++)
                {
                    float[][] strokes;
                    if (BladeGlyphs.TryGetValue(text[i], out strokes))
                        AddBlades(v, t, baseIndex, strokes, x * unit, glyphW * unit, height, map);
                    x += text[i] == ' ' ? 0.5f : advance;
                }
            }

            // Ortada Ozone logosu: önde (hücum kenarı tarafında) oval amblem, arkasında küçük "OZONE" yazısı.
            // Logonun üstü hücum kenarına bakar (yazı amblemin altında kalır, gerçek kanattaki gibi).
            {
                float chord = ChordAt(0f);
                float width = 0.26f * chord, height = width / 2.3f;   // gerçek kanattaki gibi küçük
                const float wAdvance = 1.2f, wGlyph = 1.0f;
                float wUnit = width / (4f * wAdvance + wGlyph);
                float wordH = 0.8f * wUnit, gap = 0.45f * wUnit;
                float dir = 1f;
                Vector3 o0, o1;
                Vector3 p0 = LowerSkin(0f, 0.20f, lift, out o0);
                Vector3 pa = LowerSkin(0.2f, 0.20f, lift, out o1);
                Vector3 pb = LowerSkin(0f, 0.12f, lift, out o1);
                const float u0 = 0.13f;                     // logonun ön kenarı: hücum kenarından biraz geride
                float total = wordH + gap + height;
                if (Vector3.Dot(Vector3.Cross(pa - p0, pb - p0), o0) > 0f) dir = -1f;
                float dirA = dir;
                System.Func<float, float, Vector3> wordMap = (am, bm) =>
                {
                    Vector3 o;
                    float sheared = am + 0.30f * (bm - 0.5f * wordH);
                    return LowerSkin(dirA * (sheared - 0.5f * width), u0 + (total - bm) / chord, lift, out o);
                };
                System.Func<float, float, Vector3> map = (am, bm) =>
                {
                    Vector3 o;
                    return LowerSkin(dirA * (am - 0.5f * width), u0 + (total - (wordH + gap + bm)) / chord, lift, out o);
                };
                const string word = "OZONE";
                for (int i = 0; i < word.Length; i++)
                {
                    float[][] ws;
                    if (WordGlyphs.TryGetValue(word[i], out ws))
                        AddBlades(v, t, baseIndex, ws, i * wAdvance * wUnit, wGlyph * wUnit, wordH, wordMap);
                }
                AddBlades(v, t, baseIndex, OzoneEmblem, 0f, width, height, map);
            }
        }

        static float BalloonShape(float u)
        {
            return Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Clamp01(u))), 0.6f);
        }

        static void AddQuad(List<int> list, int a, int b, int c, int d, bool flip)
        {
            if (!flip)
            {
                list.Add(a); list.Add(b); list.Add(c);
                list.Add(a); list.Add(c); list.Add(d);
            }
            else
            {
                list.Add(a); list.Add(c); list.Add(b);
                list.Add(a); list.Add(d); list.Add(c);
            }
        }

        static void AddCap(Vector3[] verts, List<int> list, int start, int ring, int centerIndex, float outwardX)
        {
            Vector3 center = Vector3.zero;
            for (int i = 0; i < ring; i++) center += verts[start + i];
            center /= ring;
            verts[centerIndex] = center;
            for (int i = 0; i < ring; i++)
            {
                int a = start + i;
                int b = start + (i + 1) % ring;
                Vector3 nrm = Vector3.Cross(verts[a] - center, verts[b] - center);
                if (nrm.x * outwardX >= 0f)
                {
                    list.Add(centerIndex); list.Add(a); list.Add(b);
                }
                else
                {
                    list.Add(centerIndex); list.Add(b); list.Add(a);
                }
            }
        }

        // ------------------------------------------------------------------ hatlar

        List<Vector3> _lv;
        List<int>[] _lt;

        void BuildLines()
        {
            if (_lv == null) _lv = new List<Vector3>(4096);
            _lv.Clear();
            if (_lt == null)
            {
                _lt = new List<int>[LineSubCount];
                for (int i = 0; i < LineSubCount; i++) _lt[i] = new List<int>(4096);
            }
            for (int i = 0; i < LineSubCount; i++) _lt[i].Clear();

            if (!mainReleased)
            {
                BuildSide(1);
                BuildSide(-1);
            }
            else if (showPilot)
            {
                // Kanat yok: eller kokpitin üstünde, yedeğin kolonlarına yakın durur.
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 rest = PilotToWing(ShoulderLocal(side) + HarnessDir * 0.30f - HarnessUp * 0.16f
                                               - new Vector3(side * 0.06f, 0f, 0f));
                    BuildArm(side, rest, Vector3.right, 0.4f);
                }
            }
            if (showPilot) BuildPilotBody();
            BuildLabels();

            _linesMesh.Clear();
            _linesMesh.SetVertices(_lv);
            _linesMesh.subMeshCount = LineSubCount;
            for (int i = 0; i < LineSubCount; i++) _linesMesh.SetTriangles(_lt[i], i);
            _linesMesh.RecalculateNormals();
            _linesMesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------ yazılar

        // Basit çizgi yazı tipi: her harf 0..1 x 0..1 kutusunda çoklu çizgilerden oluşur (x, y çiftleri).
        // Üreticilerin logo çizimleri kopyalanmaz; yalnızca model ve marka adı düz harflerle yazılır.
        static readonly Dictionary<char, float[][]> Glyphs = new Dictionary<char, float[][]>
        {
            { 'E', new[] { new[] { 1f, 1f, 0f, 1f, 0f, 0f, 1f, 0f }, new[] { 0f, 0.5f, 0.8f, 0.5f } } },
            { 'N', new[] { new[] { 0f, 0f, 0f, 1f, 1f, 0f, 1f, 1f } } },
            { 'Z', new[] { new[] { 0f, 1f, 1f, 1f, 0f, 0f, 1f, 0f } } },
            { 'O', new[] { new[] { 0f, 0f, 0f, 1f, 1f, 1f, 1f, 0f, 0f, 0f } } },
            { '3', new[] { new[] { 0f, 1f, 1f, 1f, 1f, 0f, 0f, 0f }, new[] { 0.3f, 0.5f, 1f, 0.5f } } },
            { 'G', new[] { new[] { 1f, 1f, 0f, 1f, 0f, 0f, 1f, 0f, 1f, 0.5f, 0.5f, 0.5f } } },
            { 'I', new[] { new[] { 0.5f, 0f, 0.5f, 1f } } },
            { 'R', new[] { new[] { 0f, 0f, 0f, 1f, 1f, 1f, 1f, 0.5f, 0f, 0.5f }, new[] { 0.4f, 0.5f, 1f, 0f } } },
            { 'A', new[] { new[] { 0f, 0f, 0.5f, 1f, 1f, 0f }, new[] { 0.25f, 0.5f, 0.75f, 0.5f } } },
            { 'C', new[] { new[] { 1f, 1f, 0f, 1f, 0f, 0f, 1f, 0f } } },
            { '5', new[] { new[] { 1f, 1f, 0f, 1f, 0f, 0.5f, 1f, 0.5f, 1f, 0f, 0f, 0f } } },
        };

        delegate Vector3 LabelMap(float gx, float gy);

        /// <summary>
        /// Yazıyı ince borulardan çizer. map: yazı düzlemindeki (gx: 0..1 yazı boyunca, gy: 0..1 harf
        /// yüksekliği) noktayı uzaya taşır; eğri yüzeyi izlemesi için her çizgi parçalara bölünür.
        /// </summary>
        void AddLabel(string text, LabelMap map, float radius, int sub, float slant)
        {
            const float advance = 1.38f;
            float total = text.Length * advance - (advance - 1f);
            for (int ci = 0; ci < text.Length; ci++)
            {
                float[][] strokes;
                if (!Glyphs.TryGetValue(text[ci], out strokes)) continue;      // boşluk ve bilinmeyenler atlanır
                for (int si = 0; si < strokes.Length; si++)
                {
                    float[] st = strokes[si];
                    for (int k = 0; k + 3 < st.Length; k += 2)
                    {
                        const int parts = 3;
                        Vector3 prev = Vector3.zero;
                        for (int q = 0; q <= parts; q++)
                        {
                            float f = q / (float)parts;
                            float lx = Mathf.Lerp(st[k], st[k + 2], f), ly = Mathf.Lerp(st[k + 1], st[k + 3], f);
                            Vector3 pt = map((ci * advance + lx + slant * ly) / (total + slant), ly);
                            if (q > 0) AddTube(prev, pt, radius, radius, sub, 4);
                            prev = pt;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Harness üzerindeki yazılar (kanat üzerinde yazı yoktur). Harnesin iki yanında, kırmızı şeridin üstünde burna yakın marka adı
        /// ve kuyruğa yakın küçük model adı (beyaz). Yazılar yüzeyle birlikte hareket eder (fren, kapanma).
        /// </summary>
        void BuildLabels()
        {
            if (_geometry == null) return;
            if (!showPilot) return;
            float k = HarnessScale;
            for (int side = -1; side <= 1; side += 2)
            {
                int sd = side;
                // Dışarıdan bakınca soldan sağa okunsun: sağ yanda yazı buruna doğru, sol yanda kuyruğa doğru ilerler.
                // Marka adı burna yakın, model adı kuyruğa yakın; ikisi de kırmızı şeridin hemen üstünde, beyaz.
                AddLabel("GIN", (gx, gy) => HarnessSide(sd > 0 ? Mathf.Lerp(0.165f, 0.095f, gx) : Mathf.Lerp(0.095f, 0.165f, gx),
                    Mathf.Lerp(0.022f, 0.082f, gy), sd), 0.0050f, SubRed, 0.15f);
                AddLabel("GENIE RACE", (gx, gy) => HarnessSide(sd > 0 ? Mathf.Lerp(0.775f, 0.665f, gx) : Mathf.Lerp(0.665f, 0.775f, gx),
                    Mathf.Lerp(0.018f, 0.050f, gy), sd), 0.0032f, SubRed, 0.15f);
            }
        }

        /// <summary>
        /// Harness gövdesinin yan yüzeyinde nokta (kanat yerel uzayı): t istasyonu, referans hattına göre
        /// yükseklik ve taraf. Kesit süper-elips olduğu için o yükseklikteki yarı genişlik hesaplanır.
        /// </summary>
        Vector3 HarnessSide(float t, float refHeight, int side)
        {
            float k = HarnessScale;
            float top = Profile(HarnessT, HarnessTop, t), bot = Profile(HarnessT, HarnessBot, t);
            float w = Profile(HarnessT, HarnessW, t);
            float halfH = Mathf.Max(0.01f, 0.5f * (top - bot));
            float dv = Mathf.Clamp(Mathf.Abs(refHeight - 0.5f * (top + bot)) / halfH, 0f, 0.98f);
            float half = 0.5f * w * Mathf.Pow(1f - Mathf.Pow(dv, HarnessSectionPower), 1f / HarnessSectionPower);
            // Birinci şahısta üst yarı basıktır: yazı da aynı oranda iner (yoksa yüzeyden kopup havada dik durur).
            float mid = 0.5f * (top + bot);
            float outH = firstPerson && refHeight > mid ? mid + (refHeight - mid) * HarnessDeckK : refHeight;
            return PilotToWing(HarnessPoint(t, outH, side * (half + 0.004f / Mathf.Max(k, 0.5f))) - HarnessUp * NoseDrop(t));
        }

        // Hat ağacı düğümü. Düğümün adı, o düğüme ULAŞAN hattın adıdır (Enzo 3 Rigging Diagram).
        class LNode
        {
            public string name;
            public float frac;
            public bool leaf;
            public Vector3 tab;
            public LNode[] kids;
            public Vector3 sum;
            public int count;
            public Vector3 Centroid { get { return count > 0 ? sum / count : tab; } }
        }

        /// <summary>Bir hat parçasının adı ve modeldeki boyu (sağ taraf).</summary>
        public struct LineInfo
        {
            public string name;
            public float lengthM;
        }

        /// <summary>Sağ yarının hat parçaları, rigging diyagramındaki adlarıyla.</summary>
        public List<LineInfo> LineSegments { get { return _lineInfo; } }
        readonly List<LineInfo> _lineInfo = new List<LineInfo>(160);
        int _side = 1;

        LNode Leaf(string name, float rib, float u)
        {
            LNode n = new LNode();
            n.name = name;
            n.leaf = true;
            n.tab = _geometry.LowerSurfacePoint(rib, _side, u);
            n.sum = n.tab;
            n.count = 1;
            return n;
        }

        static LNode Join(string name, float frac, params LNode[] kids)
        {
            LNode n = new LNode();
            n.name = name;
            n.frac = frac;
            n.kids = kids;
            for (int i = 0; i < kids.Length; i++)
            {
                n.sum += kids[i].sum;
                n.count += kids[i].count;
            }
            return n;
        }

        // A hattı: kaburgada Aa ve Ab bağlantılarına çatallanır (A1 -> A1a, A1b).
        LNode AFork(string name, int rib)
        {
            return Join(name, 0.80f,
                Leaf(name + "a", rib, Enzo3Data.Interp3(rib, Enzo3Data.TabAa)),
                Leaf(name + "b", rib, Enzo3Data.Interp3(rib, Enzo3Data.TabAb)));
        }

        LNode A(string name, int rib)
        {
            return Leaf(name, rib, Enzo3Data.Interp3(rib, Enzo3Data.TabAa));
        }

        LNode B(string name, int rib)
        {
            return Leaf(name, rib, Enzo3Data.Interp3(rib, Enzo3Data.TabB));
        }

        LNode C(string name, int rib)
        {
            return Leaf(name, rib, Enzo3Data.TabC);
        }

        LNode K(string name, float rib)
        {
            return Leaf(name, rib, 1f);
        }

        static readonly float[] DepthRadius = { 1.00f, 0.80f, 0.65f, 0.55f, 0.50f, 0.45f };

        float _brakeSlack;

        void Emit(Vector3 from, LNode n, int depth, float radius, int sub)
        {
            float rad = radius * DepthRadius[Mathf.Min(depth, DepthRadius.Length - 1)];
            Vector3 to = n.leaf ? n.tab : Vector3.Lerp(from, n.Centroid, n.frac);
            if (sub == SubBrakeLine && _brakeSlack > 0.002f)
            {
                // Boş fren hattı hava akımıyla geriye doğru bombe yapar.
                const int parts = 6;
                float bow = _brakeSlack * (to - from).magnitude;
                Vector3 dir = new Vector3(0f, -0.25f, -1f).normalized;
                Vector3 prev = from;
                for (int k = 1; k <= parts; k++)
                {
                    float t = k / (float)parts;
                    Vector3 pt = Vector3.Lerp(from, to, t) + dir * (bow * Mathf.Sin(Mathf.PI * t));
                    AddSegment(prev, pt, rad, sub);
                    prev = pt;
                }
            }
            else AddSegment(from, to, rad, sub);
            if (_side > 0)
            {
                LineInfo li;
                li.name = n.name;
                li.lengthM = (to - from).magnitude;
                _lineInfo.Add(li);
            }
            if (n.leaf) return;
            for (int i = 0; i < n.kids.Length; i++) Emit(to, n.kids[i], depth + 1, radius, sub);
        }

        /// <summary>
        /// Bir yarının hatlarını Enzo 3 Rigging Diagram'daki sıra ve dallanmayla üretir.
        /// Kaburga numaraları diyagramdan (merkezden uca 1..51) okunmuştur.
        /// </summary>
        void BuildSide(int side)
        {
            _side = side;
            if (side > 0) _lineInfo.Clear();
            Enzo3Geometry g = _geometry;
            Vector3 carab = side > 0 ? g.carabinerRight : g.carabinerLeft;
            float r = lineRadiusMm / 1000f;

            // ---- A1 kolonu: AR1, AR2 ----
            LNode ar1 = Join("AR1", 0.58f,
                Join("AM1", 0.50f, AFork("A1", 3), AFork("A2", 7)),
                Join("AM2", 0.50f, AFork("A3", 11), AFork("A4", 15)));
            LNode ar2 = Join("AR2", 0.58f,
                Join("AM3", 0.50f, AFork("A5", 20), AFork("A6", 24)),
                Join("AM4", 0.50f, AFork("A7", 28), AFork("A8", 32)));

            // ---- A2 kolonu (Baby A): AR3 ve stabilo (ARL4 -> ARU4) ----
            LNode ar3 = Join("AR3", 0.55f,
                Join("AM5", 0.45f,
                    Join("AMU1", 0.50f, A("A9", 37), A("A10", 38)),
                    Join("AMU2", 0.50f, A("A11", 41), A("A12", 42))),
                Join("AM6", 0.65f, A("A13", 45), A("A14", 46)));
            LNode arl4 = Join("ARL4", 0.45f,
                Join("ARU4", 0.75f,
                    Leaf("A15", 49, 0.22f), Leaf("A16", 51, 0.30f),
                    Leaf("B24", 49, 0.60f), Leaf("B25", 51, 0.62f)));

            // ---- B kolonu: BR1, BR2, BR3 ----
            LNode br1 = Join("BR1", 0.58f,
                Join("BM1", 0.45f,
                    Join("BMUL1", 0.45f,
                        Join("BMU1", 0.50f, B("B1", 2), B("B2", 3)),
                        Join("CMU1", 0.50f, C("C1", 2), C("C2", 3))),
                    Join("BMUL2", 0.45f,
                        Join("BMU2", 0.50f, B("B3", 6), B("B4", 7)),
                        Join("CMU2", 0.50f, C("C3", 6), C("C4", 7)))),
                Join("BM2", 0.45f,
                    Join("BMUL3", 0.55f, B("B5", 10), B("B6", 11)),
                    Join("BMUL4", 0.55f, B("B7", 14), B("B8", 15))));
            LNode br2 = Join("BR2", 0.58f,
                Join("BM3", 0.45f,
                    Join("BMUL5", 0.55f, B("B9", 19), B("B10", 20)),
                    Join("BMUL6", 0.55f, B("B11", 23), B("B12", 24))),
                Join("BM4", 0.45f,
                    Join("BMUL7", 0.55f, B("B13", 27), B("B14", 28)),
                    Join("BMUL8", 0.55f, B("B15", 31), B("B16", 32))));
            LNode br3 = Join("BR3", 0.58f,
                Join("BM5", 0.45f,
                    Join("BMUL9", 0.55f, B("B17", 36), B("B18", 37), B("B19", 38)),
                    Join("BMUL10", 0.55f, B("B20", 41), B("B21", 42))),
                Join("BM6", 0.65f, B("B22", 45), B("B23", 46)));

            // ---- Fren: KRL (tutamak) -> KRU -> KML1, KML2 ----
            LNode kru = Join("KRU", 0.22f,
                Join("KML1", 0.35f,
                    Join("KM1", 0.45f,
                        Join("KMU1", 0.55f, K("K1", 4f), K("K2", 7.5f)),
                        Join("KMU2", 0.55f, K("K3", 11f), K("K4", 14.5f))),
                    Join("KM2", 0.45f,
                        Join("KMU3", 0.55f, K("K5", 19f), K("K6", 22.5f)),
                        Join("KMU4", 0.55f, K("K7", 26f), K("K8", 29.5f)))),
                Join("KML2", 0.50f,
                    Join("KMU5", 0.60f, K("K9", 34f), K("K10", 37.5f)),
                    Join("KMU6", 0.60f, K("K11", 41.5f), K("K12", 45f), K("K13", 49f))));

            // ---- Kolonlar: 2 kolonlu (2-liner) yapı - önde A1 + A2 (Baby A), arkada tutamaklı B ----
            float mode = BHandleMode;
            float input = Mathf.Clamp01(side > 0 ? rightBrake : leftBrake);
            float brakeIn = input * (1f - mode);
            float bPull = input * mode;
            float accel = Enzo3Data.SpeedTravelMm / 1000f * Mathf.Clamp01(speedBar);
            float lenA1 = Enzo3Data.RiserA1Mm / 1000f - accel;
            float lenA2 = Enzo3Data.RiserA2Mm / 1000f - accel;
            float lenB = Enzo3Data.RiserBMm / 1000f;
            Vector3 cA1 = (ar1.sum + ar2.sum) / (ar1.count + ar2.count);
            Vector3 cB = (br1.sum + br2.sum + br3.sum) / (br1.count + br2.count + br3.count);
            // Kolon uçları görsel olarak ayrışsın diye A öne, B arkaya hafifçe açılır.
            // Gerçekte kolonlar dar bir demet halinde, neredeyse paralel durur (kullanıcının uçuş fotoğrafları): uçlar
            // yalnızca hatların açısı kadar ayrılır. Eskiden uçlar ayrıca 14 cm açılıyordu (yelpaze gibi görünüyordu).
            // Gözlükte eski açıklık korunur (oradaki yerleşim donduruldu).
            float spread = VRBridge.Active ? 1f : 0.25f;
            Vector3 topA1 = carab + (cA1 - carab).normalized * lenA1 + new Vector3(0f, 0f, 0.06f * spread);
            Vector3 topA2 = carab + (ar3.Centroid - carab).normalized * lenA2 + new Vector3(side * 0.035f * spread, 0f, 0.06f * spread);
            // B kolonu aşağı değil geriye, pilota doğru çekilir: kolonun ucu geriye gelir, tutamakta kırılır.
            Vector3 topB = carab + (cB - carab).normalized * lenB + new Vector3(0f, 0f, -0.08f * spread)
                           + new Vector3(0f, -0.030f, -0.110f) * bPull;
            // Masaüstü pilot bakışı: koza bu bakışta aşağıda olduğu için karabina ile koza arasındaki omuz çok uzun
            // duruyordu. Karabina 15 cm aşağıda çizilir, kolonlar o kadar uzar (uçları ve hatlar yerinde kalır);
            // omuz kısalır.
            if (DesktopPilotView) carab += new Vector3(0f, -0.15f, 0f);
            // Kayış kalınlığı: gerçek kolon kayışı dardır (12-14 mm).
            float rr = VRBridge.Active ? Mathf.Max(0.009f, r * 3f) : Mathf.Max(0.0065f, r * 2.2f);
            Vector3 split = Vector3.Lerp(carab, topA1, 0.45f);
            // Karabina ve harnese inen ana askı kayışları (kalça ve omuz kayışı)
            if (VRBridge.Active)
                AddTube(carab + new Vector3(0f, -0.045f, 0f), carab + new Vector3(0f, 0.03f, 0f), rr * 1.6f, rr * 1.6f, SubRiserB, 6);
            {
                // Karabina, kokpitin yanında gövde üstündeki yuvadan çıkar; kayışlar gövdeye iner.
                Vector3 hipAnchor = PilotToWing(HarnessPoint(0.43f, 0.19f, side * 0.21f));
                Vector3 shoulderAnchor = PilotToWing(HarnessPoint(0.48f, 0.23f, side * 0.17f));
                Vector3 legAnchor = PilotToWing(HarnessPoint(0.41f, 0.19f, side * 0.21f));
                Vector3 clip = carab + new Vector3(0f, -0.045f, 0f);
                if (DesktopPilotView)
                {
                    // Kayışlar yerine kozadan karabinaya yükselen kalın bir omuz: kolon gövdeye birleşir. (Koza bu
                    // bakışta basık ve aşağıda olduğu için üç kayış havada çatal gibi duruyordu.)
                    Vector3 fc;
                    float fw, fh;
                    HarnessFrame(0.445f, out fc, out fw, out fh);
                    Vector3 foot = PilotToWing(fc + new Vector3(side * 0.40f * fw, 0f, 0f));
                    Vector3 mid2 = Vector3.Lerp(foot, clip, 0.55f) + new Vector3(side * 0.02f, 0f, 0f);
                    // İnce bir omuz (kullanıcı ilk halini çok geniş buldu); ucu karabinanın alt yarısını içine alır.
                    Vector3 sock = carab + new Vector3(0f, -0.030f, 0f);
                    AddSphere(foot, 0.095f, SubRiserB);
                    AddTube(foot, mid2, 0.092f, 0.052f, SubRiserB, 14);
                    AddSphere(mid2, 0.052f, SubRiserB);
                    AddTube(mid2, sock, 0.052f, 0.036f, SubRiserB, 12);
                    AddSphere(sock, 0.036f, SubRiserB);
                }
                else
                {
                    AddTube(clip, hipAnchor, rr * 1.2f, rr * 1.2f, SubRiserB, 6);
                    AddTube(clip, shoulderAnchor, rr, rr, SubRiserB, 6);
                    AddTube(clip, legAnchor, rr, rr, SubRiserB, 6);
                }
            }
            if (!VRBridge.Active)
            {
                // Karabina: açık renk (gümüş) alüminyum D halka, öne-arkaya duran düşey düzlemde. (Hat ağında kırmızı
                // malzeme yok: SubRed'in adı eski, rengi beyazdır. Kırmızı istenirse yeni bir alt ağ gerekir.) Alt yarısı kozanın kumaşı
                // (omuz) içinde kalır, üst yarısı ve kilit bileziği görünür; kolon halkası içinden geçer.
                const int cn = 12;
                Vector3 cc = carab + new Vector3(0f, -0.004f, 0f);
                Vector3 prev = Vector3.zero;
                for (int ci = 0; ci <= cn; ci++)
                {
                    float ca = ci * (2f * Mathf.PI / cn);
                    // D biçimi: arka kenar düz, ön kenar kavisli
                    float cz = Mathf.Cos(ca), cy = Mathf.Sin(ca);
                    Vector3 pt = cc + new Vector3(0f, 0.052f * cy, (cz < 0f ? 0.020f : 0.034f) * cz);
                    if (ci > 0) AddTube(prev, pt, 0.0065f, 0.0065f, SubCarab, 6);
                    prev = pt;
                }
                // Kilit bileziği (gümüş vidalı kapak) arka düz kenarda
                AddTube(cc + new Vector3(0f, -0.012f, -0.020f), cc + new Vector3(0f, 0.030f, -0.020f), 0.0095f, 0.0095f, SubMetal, 8);
            }
            if (!VRBridge.Active)
            {
                // Kolonlar karabinanın ÜSTÜNDEN çıkar (dikişli halka karabinanın üst kavisine asılıdır); eskiden
                // karabinanın ortasından / dibinden başlıyor, dibine bağlıymış gibi duruyordu.
                carab += new Vector3(0f, 0.044f, 0f);
                split = Vector3.Lerp(carab, topA1, 0.45f);      // Baby A'nın ayrıldığı yer yeni başlangıca göre
                AddTube(carab + new Vector3(0f, -0.014f, 0f), carab + new Vector3(0f, 0.040f, 0f), rr * 1.5f, rr * 1.15f, SubRiserB, 8);
            }
            // ---- Enzo 3 kolonu (Ozone'un kolon çizimine göre): bütün kayışlar koyu gri / siyah; yalnızca A kolonunun
            // üst kısmında mavi kılıf vardır. Her kolonun ucunda gri hızlı bağlantı (maillon) ve siyah lastik kapağı
            // bulunur. B kolonunun tutamağı sarı kayıştan üçgen bir halkadır.
            Vector3 dA1 = (topA1 - carab).normalized;
            AddTube(carab, topA1, rr, rr, SubRiserB, 6);
            AddTube(Vector3.Lerp(carab, topA1, 0.62f), Vector3.Lerp(carab, topA1, 0.90f), rr * 1.18f, rr * 1.18f, SubRiserA, 8);
            AddMaillon(topA1, dA1);
            AddMaillon(topA2, (topA2 - split).normalized);
            if (!VRBridge.Active)
            {
                // Hızlandırıcı (speed) ipi: kozanın karabinanın önündeki deliğinden çıkan beyaz ip, kolonun önünden
                // yukarı çıkıp kancayla A kolonundaki makara sistemine bağlanır. Hızlandırıcıya basınca A kolonu
                // kısalır (topA1 aşağı gelir); ip de onunla birlikte kısalır.
                // Alt ucu omuzun ön yüzüne girer (masaüstü pilot bakışında omuz vardır); havada kalmaz.
                Vector3 eyelet = carab + new Vector3(side * 0.006f, -0.144f, 0.040f);
                // Kolondaki sistem: A kolonunun ortasında ve Baby A'nın ucunun altında birer siyah makara; beyaz ip
                // ikisinin arasında zikzak yapar, serbest ucu kancayla (Brummel) kozadan gelen ipe bağlanır.
                Vector3 hook = Vector3.Lerp(carab, topA1, 0.27f) + new Vector3(side * 0.006f, 0f, 0.035f);
                Vector3 pMid = Vector3.Lerp(carab, topA1, 0.56f) + new Vector3(side * 0.012f, 0f, -0.020f);
                Vector3 pTop = topA2 - (topA2 - split).normalized * 0.075f;
                Vector3 pEnd = Vector3.Lerp(carab, topA1, 0.66f) + new Vector3(side * 0.010f, 0f, -0.012f);
                AddTube(eyelet, hook, 0.0016f, 0.0016f, SubRed, 4);                  // koza ipi
                AddSphere(hook, 0.0045f, SubMetal);                                  // kanca (Brummel)
                AddTube(hook, pMid, 0.0016f, 0.0016f, SubRed, 4);
                AddTube(pMid, pTop, 0.0016f, 0.0016f, SubRed, 4);
                AddTube(pTop + new Vector3(side * 0.008f, 0f, 0f), pEnd, 0.0016f, 0.0016f, SubRed, 4);
                AddTube(pMid + new Vector3(-0.007f, 0f, 0f), pMid + new Vector3(0.007f, 0f, 0f), 0.013f, 0.013f, SubRiserB, 10);   // makara
                AddTube(pTop + new Vector3(-0.007f, 0f, 0f), pTop + new Vector3(0.007f, 0f, 0f), 0.013f, 0.013f, SubRiserB, 10);   // makara
            }
            AddTube(split, topA2, rr * 0.75f, rr * 0.75f, SubRiserB, 6);
            Vector3 bHandle = Vector3.Lerp(carab, topB, firstPerson ? 0.74f : 0.62f) + new Vector3(0f, -0.015f, -0.075f) * bPull;
            AddTube(carab, bHandle, rr, rr, SubRiserB, 6);
            AddTube(bHandle, topB, rr, rr, SubRiserB, 6);
            // A-B sınırlayıcı kayış (140 mm) ve B kolonu tutamağı
            AddTube(Vector3.Lerp(carab, topA1, 0.80f), Vector3.Lerp(carab, topB, 0.80f), rr * 0.4f, rr * 0.4f, SubRiserB, 4);
            AddMaillon(topB, (topB - bHandle).normalized);
            // B tutamağı: kahverengi ahşap T çubuk (kullanıcının Enzo 3 kolon fotoğrafı), kolona dik durur; el burayı
            // kavrar. Kolona kısa siyah bir kayışla bağlıdır.
            {
                Vector3 hL = bHandle + new Vector3(-0.058f, 0f, 0f), hR = bHandle + new Vector3(0.058f, 0f, 0f);
                AddTube(hL, hR, 0.0155f, 0.0155f, SubYellow, 10);
                AddSphere(hL, 0.0150f, SubYellow);
                AddSphere(hR, 0.0150f, SubYellow);
                AddTube(bHandle, Vector3.Lerp(bHandle, topB, 0.25f), rr * 1.25f, rr, SubRiserB, 6);
            }

            Emit(topA1, ar1, 0, r, SubLine);
            Emit(topA1, ar2, 0, r, SubLine);
            Emit(topA2, ar3, 0, r, SubLine);
            Emit(topA2, arl4, 0, r * 0.8f, SubLine);
            Emit(topB, br1, 0, r, SubLine);
            Emit(topB, br2, 0, r, SubLine);
            Emit(topB, br3, 0, r, SubLine);

            // ---- Fren: firar kenarından gelen hat B kolonundaki makaradan geçip tutamağa iner ----
            Vector3 pulleyBase = Vector3.Lerp(carab, topB, 0.88f);
            Vector3 pulley = pulleyBase + new Vector3(side * 0.05f, 0f, -0.06f);
            AddTube(pulleyBase, pulley, 0.005f, 0.005f, SubRiserB, 4);
            // Fren çekildikçe el gövdeye yakın kalarak aşağı iner (makaranın altından göğüs/bel hizasına),
            // kozanın hemen dışında ve omzun biraz önünde durur; kollar yana açılmaz.
            float handX = Mathf.Lerp(pulley.x, carab.x + side * 0.085f, brakeIn);
            // Birinci şahıs: eller ve tutamaklar gözün önüne gelsin (yaklaşık 30 cm ileride, omuz genişliğinde).
            // Pilot geriye alındıkça eller onunla gelir (fren ipi makaradan ele eğik iner); kolonlar ileride kalır.
            float fpForward = firstPerson ? 0.06f - (PilotBackT - 0.12f) * GenieRace5Data.Get(harnessSize).bodyLengthM : 0f;
            if (firstPerson) handX *= 0.90f;
            // Eller yukarı: fren tamamen boşalır, el makaranın hizasına kadar kalkar.
            float handUp = Mathf.Clamp01(side > 0 ? rightHandUp : leftHandUp) * (1f - mode)
                           * (1f - Mathf.Clamp01(brakeIn * 5f));
            Vector3 handOnBrake = new Vector3(handX, pulley.y - (firstPerson ? 0.07f : 0.14f) - 0.56f * brakeIn + 0.17f * handUp,
                pulley.z - 0.02f + 0.05f * brakeIn + 0.03f * handUp + fpForward);
            _brakeSlack = 0.030f * (1f - Mathf.Clamp01(brakeIn * 4f)) + 0.085f * handUp;
            Vector3 toggleFree = pulley + new Vector3(0f, -0.12f, 0f);
            Vector3 toggle = Vector3.Lerp(handOnBrake, toggleFree, mode);
            AddTube(toggle, pulley, r * 1.2f, r * 1.2f, SubBrakeLine, 3);   // KRL
            // Fren tutamağı: siyah dolgulu halka, üstünde mavi kayış (Enzo 3). Yan kayışlar mavi, kavranan alt kısım
            // siyah dolgu ve ortasında mavi şerit.
            AddTube(toggle + new Vector3(0f, -0.09f, -0.03f), toggle, 0.0075f, 0.0075f, SubRiserA, 5);
            AddTube(toggle + new Vector3(0f, -0.09f, 0.03f), toggle, 0.0075f, 0.0075f, SubRiserA, 5);
            AddTube(toggle + new Vector3(0f, -0.09f, -0.038f), toggle + new Vector3(0f, -0.09f, 0.038f), 0.013f, 0.013f, SubRiserB, 8);
            AddTube(toggle + new Vector3(0f, -0.09f, -0.014f), toggle + new Vector3(0f, -0.09f, 0.014f), 0.0138f, 0.0138f, SubRiserA, 8);
            Emit(pulley, kru, 0, r, SubBrakeLine);
            _brakeSlack = 0f;

            if (showPilot)
            {
                // El: normal uçuşta fren tutamağında, hızlandırıcı basılıyken B kolonu tutamağında.
                // Fren tutamağının alt çubuğu Z ekseninde, B tutamağı X eksenindedir; el bu çubuğu kavrar.
                Vector3 grip = Vector3.Lerp(handOnBrake + new Vector3(0f, -0.09f, 0f), bHandle, mode);
                Vector3 gripAxis = Vector3.Slerp(Vector3.forward, Vector3.right, mode).normalized;
                BuildArm(side, grip, gripAxis, brakeIn);
            }
        }

        // ------------------------------------------------------------------ pilot gövdesi

        const float UpperArmLen = 0.30f;
        const float ForeArmLen = 0.27f;

        // Pilotun gövdedeki yeri (istasyon, referans hattına göre yükseklik) - yandan fotoğrafa göre.
        const float PilotHipT = 0.40f, PilotHipRef = -0.05f;
        const float PilotShoulderT = 0.487f, PilotShoulderRef = 0.27f;
        const float PilotHeadT = 0.522f, PilotHeadRef = 0.475f;
        const float PilotShoulderHalf = 0.195f;
        /// <summary>
        /// Birinci şahısta pilot gövde boyunca bu kadar geride oturur (istasyon farkı; M bedende ~16 cm).
        /// Dışarıdan görünüşte pilot karabinaların hemen arkasında dik oturur: baş kolonlarla aynı hizadadır,
        /// kokpit de yüzün 15 cm önündedir. Gözlükte bu, kolonların ve ellerin görüş alanının dışında (başın
        /// yanında) kalması, kokpitin de yüze yapışması demekti. Gerçek kozada pilot yatık oturur, karabinalar
        /// göğsün önündedir; birinci şahısta ona yaklaşılır: kolonlar ~45 cm ileride, 27° yanda görünür.
        /// </summary>
        float PilotBackT { get { return firstPerson ? 0.12f : 0f; } }      // deneme: iyice geride (~38 cm)
        /// <summary>Birinci şahısta pilot bu kadar yüksekte oturur (m): önünü kokpitin üstünden net görsün.</summary>
        float PilotUpRef { get { return firstPerson ? -0.07f : 0f; } }      // alçak oturur: kolonlar ve frenler yukarıda kalır

        // Birinci şahısta panel daha yatıktır (görüşün altında kalsın, önü kapatmasın).
        float CockpitTiltDeg { get { return firstPerson ? 38f : 50f; } }
        // Birinci şahısta panel 6 cm alçaktadır: düz bakışta önü kapatmasın.
        float CockpitRef { get { return DesktopPilotView ? 0.060f : firstPerson ? 0.145f : 0.315f; } }
        // Birinci şahısta alet paneli kozanın burnundaki kabartıda değil, pilotun göğsünün 5-10 cm önünde durur
        // (kucaktaki kokpit yastığı); pilot geriye alındığı için kabartı yarım metre ileride kalıyordu.
        float CockpitT { get { return firstPerson ? PilotShoulderT + PilotBackT - 0.165f : 0.428f; } }

        /// <summary>
        /// Kokpit alet panelinin yüzü (dünya uzayı): gözlükteki gösterge buraya, panelin üstüne oturtulur; böylece
        /// harness'in içinde kalır ve onunla birlikte hareket eder. Dönüş: +Y panelin üst kenarına (pilottan
        /// uzağa), -Z pilota doğru (yazı pilota bakar).
        /// </summary>
        public void CockpitPanelWorld(out Vector3 position, out Quaternion rotation)
        {
            float tilt = CockpitTiltDeg * Mathf.Deg2Rad;
            Vector3 upT = HarnessUp * Mathf.Cos(tilt) - HarnessDir * Mathf.Sin(tilt);
            Vector3 fwdT = HarnessDir * Mathf.Cos(tilt) + HarnessUp * Mathf.Sin(tilt);
            Vector3 local = HarnessPoint(CockpitT, CockpitRef, 0f) + upT * 0.030f;
            position = transform.TransformPoint(local);
            rotation = transform.rotation * Quaternion.LookRotation(-upT, fwdT);
        }

        /// <summary>Omuz ekleminin harness yerel uzayındaki konumu.</summary>
        Vector3 ShoulderLocal(int side)
        {
            return HarnessPoint(PilotShoulderT + PilotBackT, PilotShoulderRef + PilotUpRef, side * PilotShoulderHalf);
        }

        /// <summary>Kolon ucundaki hızlı bağlantı: gri metal halka ve altında siyah lastik kapak.</summary>
        void AddMaillon(Vector3 top, Vector3 dir)
        {
            AddTube(top - dir * 0.030f, top - dir * 0.006f, 0.0125f, 0.0125f, SubRiserB, 8);      // lastik kapak
            AddTube(top - dir * 0.008f, top + dir * 0.022f, 0.0085f, 0.0085f, SubMetal, 8);      // maillon
            AddSphere(top + dir * 0.022f, 0.0085f, SubMetal);
        }

        /// <summary>Omuz - dirsek - bilek - el zinciri; dirsek aşağı ve hafif dışa bükülür.</summary>
        void BuildArm(int side, Vector3 grip, Vector3 gripAxis, float pull)
        {
            // Birinci şahısta kollar %12 uzundur: pilot geride oturur, eller ilerideki tutamaklara yetişsin.
            float ua = UpperArmLen * (firstPerson ? 1.12f : 1f), fa = ForeArmLen * (firstPerson ? 1.12f : 1f);
            Vector3 shoulder = PilotToWing(ShoulderLocal(side));
            Vector3 toGrip = grip - shoulder;
            float reach = ua + fa + 0.07f;
            float dist = Mathf.Clamp(toGrip.magnitude, 0.12f, reach - 0.004f);
            Vector3 dirH = toGrip.normalized;
            Vector3 hand = shoulder + dirH * dist;
            // Bilek, elin 7 cm gerisinde; iki kemikli ters kinematik omuz-bilek arasında çözülür.
            float dw = Mathf.Clamp(dist - 0.07f, 0.06f, ua + fa - 0.003f);
            Vector3 wrist = shoulder + dirH * dw;
            float along = (ua * ua - fa * fa + dw * dw) / (2f * dw);
            float bend = Mathf.Sqrt(Mathf.Max(0f, ua * ua - along * along));
            // Dirsek yönü: eller yukarıdayken aşağı ve hafif dışa; fren çekildikçe dirsek geriye doğru
            // katlanır ve gövdeye yakın kalır (yana açılmaz).
            Vector3 pole = Vector3.Slerp(new Vector3(side * 0.45f, -0.80f, -0.35f).normalized,
                new Vector3(side * 0.30f, -0.30f, -0.90f).normalized, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(pull)));
            pole = pole - dirH * Vector3.Dot(pole, dirH);
            if (pole.sqrMagnitude < 1e-6f) pole = new Vector3(side, 0f, 0f);
            pole.Normalize();
            Vector3 elbow = shoulder + dirH * along + pole * bend;

            AddSphere(shoulder, 0.068f, SubArm);                       // omuz eklemi
            AddTube(shoulder, elbow, 0.060f, 0.047f, SubArm, 12);      // üst kol
            AddSphere(elbow, 0.048f, SubArm);                          // dirsek
            AddTube(elbow, wrist, 0.046f, 0.033f, SubArm, 12);         // ön kol
            AddSphere(wrist, 0.035f, SubRiserB);                       // bilek / eldiven manşeti
            AddTube(wrist, hand, 0.035f, 0.040f, SubRiserB, 10);       // el ayası
            AddSphere(hand, 0.042f, SubRiserB);                        // avuç
            // Parmaklar tutamak çubuğunu sarar: çubuk ekseni boyunca kısa bir silindir, ön tarafta.
            Vector3 fingerSide = Vector3.Cross(gripAxis, dirH);
            if (fingerSide.sqrMagnitude < 1e-6f) fingerSide = Vector3.up;
            fingerSide.Normalize();
            Vector3 knuckle = hand + dirH * 0.018f + fingerSide * 0.012f;
            AddTube(knuckle - gripAxis * 0.040f, knuckle + gripAxis * 0.040f, 0.026f, 0.026f, SubRiserB, 10);
            AddSphere(knuckle - gripAxis * 0.040f, 0.026f, SubRiserB);
            AddSphere(knuckle + gripAxis * 0.040f, 0.026f, SubRiserB);
            AddSphere(hand - fingerSide * 0.030f - gripAxis * (side * 0.020f), 0.020f, SubRiserB);   // başparmak
        }

        static Vector3 ApronPoint(Vector3 a, Vector3 m, Vector3 b, float f)
        {
            return Vector3.Lerp(Vector3.Lerp(a, m, f), Vector3.Lerp(m, b, f), f);
        }

        /// <summary>Düz dörtgen (iki üçgen); malzemeler çift yüzlü olduğu için sarım yönü önemli değildir.</summary>
        void AddQuadTris(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int sub)
        {
            int i = _lv.Count;
            _lv.Add(a); _lv.Add(b); _lv.Add(c); _lv.Add(d);
            List<int> t = _lt[sub];
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
            t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        /// <summary>Pilot: gövde, omuzlar, boyun, yüz ve güneş gözlüğü; önünde kokpit ve aletler.</summary>
        void BuildPilotBody()
        {
            Vector3 up = HarnessUp;
            Vector3 fwd = HarnessDir;
            Vector3 gx = new Vector3(1f, 0f, 0f);
            float k = HarnessScale;

            Vector3 hipL = HarnessPoint(PilotHipT + PilotBackT, PilotHipRef + PilotUpRef, 0f);
            Vector3 midL = HarnessPoint(PilotShoulderT + PilotBackT, PilotShoulderRef + PilotUpRef, 0f);
            Vector3 headL = HarnessPoint(PilotHeadT + PilotBackT, PilotHeadRef + PilotUpRef, 0f);
            Vector3 mid = PilotToWing(midL);
            Vector3 neckBase = PilotToWing(midL + up * 0.045f);

            // Gövde: kalçadan omuzlara; büyük kısmı kozanın içinde kalır, göğüs üstü açıklıktan görünür.
            Vector3 waist = PilotToWing(Vector3.Lerp(hipL, midL, 0.45f));
            Vector3 chest = PilotToWing(Vector3.Lerp(hipL, midL, 0.86f));
            AddTube(PilotToWing(hipL), waist, 0.150f, 0.135f, SubArm, 14);
            if (!firstPerson)
            {
                AddTube(waist, chest, 0.135f, 0.150f, SubArm, 14);
                AddSphere(chest, 0.150f, SubArm);
            }
            if (firstPerson)
            {
                // Göğüs: küre yerine yassı (üstü alçak) elipsoid. Bütün malzemeler çift yüzlüdür; küre gözün 16 cm
                // altına kadar çıkıyordu ve aşağı bakınca yakın kesme düzlemi onu kesip İÇİNİ gösteriyordu.
                // Üstü artık omuz hattıyla aynı yüksekliktedir (gözün ~21 cm altı) ve göğüs omuzlara kadar geniştir.
                Vector3 chestL = Vector3.Lerp(hipL, midL, 0.80f);
                AddTube(waist, PilotToWing(chestL), 0.135f, 0.140f, SubArm, 14);
                AddEllipsoidLocal(chestL + fwd * 0.010f, gx, up, fwd, 0.205f, 0.105f, 0.135f, SubArm);
                // Kucak örtüsü: kozanın pilotun beline kapanan neopren yakası. Kokpitin arka kenarından bele
                // uzanır, bacakları örter (gerçek kozada pilot bacaklarını görmez; açıkta kalınca çok uzun
                // görünüyorlardı).
                Vector3 deckC;
                float deckW, deckH;
                HarnessFrame(0.447f, out deckC, out deckW, out deckH);
                Vector3 apronF = deckC + up * (0.5f * deckH * HarnessDeckK);
                Vector3 apronB = Vector3.Lerp(hipL, midL, 0.50f) + fwd * 0.10f;
                Vector3 apronM = Vector3.Lerp(apronF, apronB, 0.5f) + up * 0.035f;
                const int an = 6;
                for (int ai = 0; ai < an; ai++)
                {
                    float f0 = ai / (float)an, f1 = (ai + 1) / (float)an;
                    Vector3 c0 = ApronPoint(apronF, apronM, apronB, f0), c1 = ApronPoint(apronF, apronM, apronB, f1);
                    float w0 = Mathf.Lerp(0.185f * k, 0.150f, f0), w1 = Mathf.Lerp(0.185f * k, 0.150f, f1);
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        // ortadan kenara iki şerit: kenar aşağı kıvrılır (yarım silindir gibi)
                        Vector3 e0 = c0 + gx * (sgn * w0 * 0.75f) - up * 0.015f, e1 = c1 + gx * (sgn * w1 * 0.75f) - up * 0.015f;
                        Vector3 o0 = c0 + gx * (sgn * w0) - up * 0.11f, o1 = c1 + gx * (sgn * w1) - up * 0.11f;
                        AddQuadTris(PilotToWing(c0), PilotToWing(c1), PilotToWing(e1), PilotToWing(e0), SubRiserB);
                        AddQuadTris(PilotToWing(e0), PilotToWing(e1), PilotToWing(o1), PilotToWing(o0), SubRiserB);
                    }
                }
            }
            if (firstPerson && !DesktopPilotView)
            {
                // Bacaklar: kalçadan öne, kokpitin altına (kozanın içine) uzanır. Dışarıdan görünüşte kabuğun
                // içinde kaldıkları için çizilmezler; içeriden aşağı bakınca kucağın ve dizlerin görünür.
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 hipS = PilotToWing(HarnessPoint(PilotHipT + PilotBackT, PilotHipRef + PilotUpRef, side * 0.10f));
                    Vector3 knee = PilotToWing(HarnessPoint(PilotHipT + PilotBackT - 0.165f, PilotHipRef + PilotUpRef + 0.03f, side * 0.11f));
                    Vector3 foot = PilotToWing(HarnessPoint(PilotHipT + PilotBackT - 0.32f, PilotHipRef + PilotUpRef - 0.02f, side * 0.10f));
                    AddSphere(hipS, 0.092f, SubArm);
                    AddTube(hipS, knee, 0.090f, 0.068f, SubArm, 12);
                    AddSphere(knee, 0.068f, SubArm);
                    AddTube(knee, foot, 0.066f, 0.050f, SubArm, 12);
                }
            }
            // Omuz hattı (trapez) ve boyun
            if (!firstPerson) AddTube(PilotToWing(ShoulderLocal(-1)), PilotToWing(ShoulderLocal(1)), 0.062f, 0.062f, SubArm, 12);
            // Birinci şahısta yaka ve boyun çizilmez (göze en yakın parçalardı, çenenin altında kalırlar).
            if (!firstPerson) AddTube(chest, neckBase, 0.110f, 0.062f, SubArm, 12);            // yaka
            if (!firstPerson)
            {
                Vector3 head = PilotToWing(headL);
                AddTube(neckBase, Vector3.Lerp(neckBase, head, 0.80f), 0.050f, 0.047f, SubSkin, 10);   // boyun

                // Baş: vizörlü uçuş kaskı. Kabuk ayrı nesnedir (rengi seçilir); burada yüzün alt yarısı,
                // aynalı vizör, siyah kulaklıklar ve çene kayışı çizilir.
                // Kafa: kaskın içini dolduran koyu astar / saç; yüz bunun önünde durur.
                AddEllipsoidLocal(headL - up * 0.022f - fwd * 0.012f, gx, up, fwd, 0.104f, 0.112f, 0.120f, SubRiserB);
                Vector3 faceL = headL + fwd * 0.046f - up * 0.058f;
                AddSphere(PilotToWing(faceL), 0.083f, SubSkin);                                     // yanaklar / çene
                AddSphere(PilotToWing(faceL + fwd * 0.080f + up * 0.012f), 0.014f, SubSkin);        // burun ucu
                AddBoxLocal(faceL + fwd * 0.078f - up * 0.030f, gx, up, fwd, 0.020f, 0.004f, 0.006f, SubRiserB);   // ağız
                AddSunglasses(headL, gx, up, fwd);
                // Kaskın düz kulak koruması (kabuğun yanlardan aşağı inen yassı paneli) ve çene kayışı
                Vector3 earR = headL + gx * 0.112f - up * 0.078f - fwd * 0.004f;
                Vector3 earLft = headL - gx * 0.112f - up * 0.078f - fwd * 0.004f;
                AddEllipsoidLocal(earR, gx, up, fwd, 0.020f, 0.058f, 0.046f, SubRiserB);
                AddEllipsoidLocal(earLft, gx, up, fwd, 0.020f, 0.058f, 0.046f, SubRiserB);
                Vector3 chinL = faceL - up * 0.086f + fwd * 0.012f;
                AddTube(PilotToWing(earR - up * 0.045f), PilotToWing(chinL), 0.007f, 0.007f, SubRiserB, 5);
                AddTube(PilotToWing(earLft - up * 0.045f), PilotToWing(chinL), 0.007f, 0.007f, SubRiserB, 5);

            }

            // Kokpit: gövdenin pilot önündeki kabarık kısmı. Pilota bakan eğik yüzde alet paneli durur.
            float tilt = CockpitTiltDeg * Mathf.Deg2Rad;
            Vector3 upT = up * Mathf.Cos(tilt) - fwd * Mathf.Sin(tilt);
            Vector3 fwdT = fwd * Mathf.Cos(tilt) + up * Mathf.Sin(tilt);
            Vector3 panel = HarnessPoint(CockpitT, CockpitRef, 0f);
            if (!DesktopPilotView)
                AddBoxLocal(panel, gx, upT, fwdT, 0.150f * k, 0.014f, 0.085f * k, SubRiserB);             // panel (cırt bantlı yüz)
            if (firstPerson)
            {
                // Yalnızca siyah panel ve altında yastığı; alet kutuları çizilmez (gösterge panelin üstündedir).
                // Gösterge ve iki dokunmatik düğme sığsın diye dış görünüştekinden büyüktür (38 x 23 cm).
                if (DesktopPilotView)       // köşesiz, oval yastık
                    AddEllipsoidLocal(panel - upT * 0.045f, gx, upT, fwdT, 0.215f, 0.062f, 0.135f, SubRiserB);
                else
                    AddBoxLocal(panel - upT * 0.040f, gx, upT, fwdT, 0.190f, 0.056f, 0.115f, SubRiserB);
            }
            else
            {
                Vector3 face0 = panel + upT * 0.018f;
                AddBoxLocal(face0 - gx * 0.068f + fwdT * 0.005f, gx, upT, fwdT, 0.052f, 0.007f, 0.066f, SubArm);
                AddBoxLocal(face0 - gx * 0.068f + fwdT * 0.005f + upT * 0.008f, gx, upT, fwdT, 0.045f, 0.002f, 0.057f, SubScreen);
                AddBoxLocal(face0 + gx * 0.066f + fwdT * 0.012f, gx, upT, fwdT, 0.040f, 0.006f, 0.070f, SubArm);
                AddBoxLocal(face0 + gx * 0.066f + fwdT * 0.012f + upT * 0.007f, gx, upT, fwdT, 0.034f, 0.002f, 0.062f, SubScreen);
                AddBoxLocal(face0 + gx * 0.066f - fwdT * 0.064f, gx, upT, fwdT, 0.024f, 0.007f, 0.014f, SubArm);
                AddBoxLocal(face0 + gx * 0.066f - fwdT * 0.064f + upT * 0.008f, gx, upT, fwdT, 0.019f, 0.002f, 0.010f, SubScreen);
            }

            if (_helmet != null && _helmet.gameObject.activeSelf == firstPerson) _helmet.gameObject.SetActive(!firstPerson);
            if (!firstPerson) BuildHelmetMesh(headL - up * 0.004f - fwd * 0.010f, gx, up, fwd);
        }

        /// <summary>
        /// Kask kabuğu: tam küre değil; önden arkaya uzun, tepesi basık, önde alın hizasında biten,
        /// yanlarda ve arkada daha aşağı inen bir kabuk. Alt kenarında koyu bir bant vardır.
        /// </summary>
        void BuildHelmetMesh(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az)
        {
            if (_helmetMesh == null) return;
            const int nLat = 12;
            const int nLon = 32;
            const float rx = 0.124f;
            const float ry = 0.128f;
            Vector3[] v = new Vector3[(nLat + 1) * nLon];
            for (int i = 0; i <= nLat; i++)
            {
                float f = i / (float)nLat;
                for (int j = 0; j < nLon; j++)
                {
                    float phi = 2f * Mathf.PI * j / nLon;          // 0 = ön
                    float cp = Mathf.Cos(phi);
                    float sp = Mathf.Sin(phi);
                    float front = Mathf.Pow(0.5f * (1f + cp), 1.5f);
                    // Kabuk önde alın hizasında biter, yanlarda kulağın üstüne, arkada enseye kadar iner.
                    float thMax = (132f - 50f * front) * Mathf.Deg2Rad;   // önde 82°, yanda ~114°, arkada 132°
                    float th = f * thMax;
                    float st = Mathf.Sin(th);
                    float ct = Mathf.Cos(th);
                    float rz = cp > 0f ? 0.142f : 0.158f;                 // arkası daha uzun
                    // Önde hafif siperlik: alın kenarı birkaç mm öne taşar.
                    float peak = 0.010f * front * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((f - 0.75f) / 0.25f));
                    float dx = st * sp;
                    float dz = st * cp;
                    float r = 1f / Mathf.Sqrt(dx * dx / (rx * rx) + ct * ct / (ry * ry) + dz * dz / (rz * rz));
                    // Tepede hafif sırt: ortada birkaç mm kabarıklık
                    r += 0.004f * Mathf.Exp(-(sp * sp) / 0.05f) * st + peak;
                    v[i * nLon + j] = c + (ax * dx + az * dz + ay * ct) * r;
                }
            }
            List<int> shell = new List<int>(nLat * nLon * 6);
            List<int> trim = new List<int>(nLon * 12);
            for (int i = 0; i < nLat; i++)
            {
                List<int> dst = i >= nLat - 2 ? trim : shell;
                for (int j = 0; j < nLon; j++)
                {
                    int j1 = (j + 1) % nLon;
                    int a = i * nLon + j;
                    int a1 = i * nLon + j1;
                    int b = (i + 1) * nLon + j;
                    int b1 = (i + 1) * nLon + j1;
                    HelmetTri(v, dst, a, b, b1, c);
                    HelmetTri(v, dst, a, b1, a1, c);
                }
            }
            _helmetMesh.Clear();
            _helmetMesh.vertices = v;
            _helmetMesh.subMeshCount = 2;
            _helmetMesh.SetTriangles(shell, 0);
            _helmetMesh.SetTriangles(trim, 1);
            _helmetMesh.RecalculateNormals();
            _helmetMesh.RecalculateBounds();
        }

        static void HelmetTri(Vector3[] v, List<int> t, int i0, int i1, int i2, Vector3 inside)
        {
            Vector3 n = Vector3.Cross(v[i1] - v[i0], v[i2] - v[i0]);
            if (n.sqrMagnitude < 1e-14f) return;
            Vector3 outward = (v[i0] + v[i1] + v[i2]) / 3f - inside;
            if (Vector3.Dot(n, outward) >= 0f)
            {
                t.Add(i0); t.Add(i1); t.Add(i2);
            }
            else
            {
                t.Add(i0); t.Add(i2); t.Add(i1);
            }
        }

        /// <summary>Harness yerel uzayında elipsoid (oval parçalar için).</summary>
        void AddEllipsoidLocal(Vector3 centerL, Vector3 ax, Vector3 ay, Vector3 az, float rx, float ry, float rz, int sub)
        {
            const int lat = 7;
            const int lon = 12;
            int b = _lv.Count;
            for (int i = 0; i <= lat; i++)
            {
                float vv = Mathf.PI * i / lat;
                float y = Mathf.Cos(vv);
                float rr = Mathf.Sin(vv);
                for (int j = 0; j < lon; j++)
                {
                    float u = 2f * Mathf.PI * j / lon;
                    _lv.Add(PilotToWing(centerL + ax * (rr * Mathf.Cos(u) * rx) + ay * (y * ry) + az * (rr * Mathf.Sin(u) * rz)));
                }
            }
            Vector3 centre = PilotToWing(centerL);
            List<int> t = _lt[sub];
            for (int i = 0; i < lat; i++)
            {
                for (int j = 0; j < lon; j++)
                {
                    int j1 = (j + 1) % lon;
                    int a = b + i * lon + j;
                    int a1 = b + i * lon + j1;
                    int c = b + (i + 1) * lon + j;
                    int c1 = b + (i + 1) * lon + j1;
                    AddOrientedTri(t, a, c, c1, centre);
                    AddOrientedTri(t, a, c1, a1, centre);
                }
            }
        }

        /// <summary>
        /// Tek camlı spor güneş gözlüğü (bisiklet / uçuş gözlüğü tipi), harness yerel uzayında:
        /// yüzü saran aynalı mavi cam, üstte kalın altta ince siyah çerçeve, ortada burun oyuğu,
        /// kulaklara giden saplar. headL = baş merkezi.
        /// </summary>
        void AddSunglasses(Vector3 headL, Vector3 ax, Vector3 ay, Vector3 az)
        {
            const int nYaw = 20;
            const int nRow = 5;
            const float yawMax = 62f * Mathf.Deg2Rad;
            // Cam, yüzü saran bir elips silindirin parçasıdır (yanlarda şakağa oturur).
            const float rx = 0.116f;
            const float rz = 0.139f;
            Vector3 centre = PilotToWing(headL - ay * 0.03f);
            int b = _lv.Count;
            int row = nYaw + 1;
            Vector3[] top = new Vector3[row];
            Vector3[] bottom = new Vector3[row];
            for (int j = 0; j <= nYaw; j++)
            {
                float yw = Mathf.Lerp(-yawMax, yawMax, j / (float)nYaw);
                float e = Mathf.Abs(yw) / yawMax;
                // Üst kenar hafif kavisli; alt kenar yanaklarda en derin, şakağa doğru yükselir,
                // ortada burun için oyuktur.
                float yTop = -0.001f - 0.007f * e * e;
                float yBot = -0.066f + 0.032f * e * e * e + 0.022f * Mathf.Exp(-(yw * yw) / (0.15f * 0.15f));
                for (int i = 0; i <= nRow; i++)
                {
                    float f = i / (float)nRow;
                    float bulge = 1f + 0.035f * Mathf.Sin(Mathf.PI * f);   // dikeyde hafif bombe
                    Vector3 p = headL + ax * (Mathf.Sin(yw) * rx * bulge) + az * (Mathf.Cos(yw) * rz * bulge)
                                + ay * Mathf.Lerp(yBot, yTop, f);
                    Vector3 w = PilotToWing(p);
                    _lv.Add(w);
                    if (i == 0) bottom[j] = w;
                    if (i == nRow) top[j] = w;
                }
            }
            List<int> t = _lt[SubVisor];
            int col = nRow + 1;
            for (int j = 0; j < nYaw; j++)
            {
                for (int i = 0; i < nRow; i++)
                {
                    int a = b + j * col + i;
                    int a1 = a + 1;
                    int c = a + col;
                    int c1 = c + 1;
                    AddOrientedTri(t, a, c, c1, centre);
                    AddOrientedTri(t, a, c1, a1, centre);
                }
            }
            // Çerçeve: üstte kalın kaş çubuğu, altta ince kenar, uçlarda birleşir.
            for (int j = 0; j < nYaw; j++)
            {
                AddTube(top[j], top[j + 1], 0.0048f, 0.0048f, SubRiserB, 5);
                AddTube(bottom[j], bottom[j + 1], 0.0022f, 0.0022f, SubRiserB, 4);
            }
            AddTube(top[0], bottom[0], 0.0040f, 0.0030f, SubRiserB, 5);
            AddTube(top[nYaw], bottom[nYaw], 0.0040f, 0.0030f, SubRiserB, 5);
            // Burun köprüsü yastıkları
            int mid = nYaw / 2;
            AddSphere(Vector3.Lerp(bottom[mid - 1], centre, 0.10f), 0.006f, SubRiserB);
            AddSphere(Vector3.Lerp(bottom[mid + 1], centre, 0.10f), 0.006f, SubRiserB);
            // Saplar: camın uçlarından kulağın üstüne
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 hinge = Vector3.Lerp(top[side > 0 ? nYaw : 0], bottom[side > 0 ? nYaw : 0], 0.30f);
                Vector3 ear = PilotToWing(headL + ax * (side * 0.108f) - ay * 0.022f - az * 0.030f);
                AddSphere(hinge, 0.0055f, SubRiserB);
                AddTube(hinge, ear, 0.0050f, 0.0035f, SubRiserB, 5);
            }
        }

        /// <summary>Harness yerel uzayında tanımlı bir kutu ekler (ağırlık kaydırmayla birlikte döner).</summary>
        void AddBoxLocal(Vector3 centerL, Vector3 ax, Vector3 ay, Vector3 az, float hx, float hy, float hz, int sub)
        {
            int b = _lv.Count;
            for (int i = 0; i < 8; i++)
            {
                float sx = (i & 1) == 0 ? -hx : hx;
                float sy = (i & 2) == 0 ? -hy : hy;
                float sz = (i & 4) == 0 ? -hz : hz;
                _lv.Add(PilotToWing(centerL + ax * sx + ay * sy + az * sz));
            }
            Vector3 centre = PilotToWing(centerL);
            List<int> t = _lt[sub];
            for (int f = 0; f < 6; f++)
            {
                int q0 = b + BoxFaces[f * 4];
                int q1 = b + BoxFaces[f * 4 + 1];
                int q2 = b + BoxFaces[f * 4 + 2];
                int q3 = b + BoxFaces[f * 4 + 3];
                AddOrientedTri(t, q0, q1, q2, centre);
                AddOrientedTri(t, q0, q2, q3, centre);
            }
        }

        static readonly int[] BoxFaces =
        {
            0, 1, 3, 2,   4, 5, 7, 6,   0, 1, 5, 4,   2, 3, 7, 6,   0, 2, 6, 4,   1, 3, 7, 5
        };

        /// <summary>Küre ekler (eklemler ve yuvarlak uçlar için).</summary>
        void AddSphere(Vector3 center, float radius, int sub)
        {
            const int lat = 7;
            const int lon = 12;
            int b = _lv.Count;
            for (int i = 0; i <= lat; i++)
            {
                float v = Mathf.PI * i / lat;
                float y = Mathf.Cos(v);
                float rr = Mathf.Sin(v);
                for (int j = 0; j < lon; j++)
                {
                    float u = 2f * Mathf.PI * j / lon;
                    _lv.Add(center + new Vector3(rr * Mathf.Cos(u), y, rr * Mathf.Sin(u)) * radius);
                }
            }
            List<int> t = _lt[sub];
            for (int i = 0; i < lat; i++)
            {
                for (int j = 0; j < lon; j++)
                {
                    int j1 = (j + 1) % lon;
                    int a = b + i * lon + j;
                    int a1 = b + i * lon + j1;
                    int c = b + (i + 1) * lon + j;
                    int c1 = b + (i + 1) * lon + j1;
                    AddOrientedTri(t, a, c, c1, center);
                    AddOrientedTri(t, a, c1, a1, center);
                }
            }
        }

        void AddOrientedTri(List<int> t, int i0, int i1, int i2, Vector3 inside)
        {
            Vector3 p0 = _lv[i0];
            Vector3 p1 = _lv[i1];
            Vector3 p2 = _lv[i2];
            Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
            if (n.sqrMagnitude < 1e-14f) return;
            Vector3 outward = (p0 + p1 + p2) / 3f - inside;
            if (Vector3.Dot(n, outward) >= 0f)
            {
                t.Add(i0); t.Add(i1); t.Add(i2);
            }
            else
            {
                t.Add(i0); t.Add(i2); t.Add(i1);
            }
        }

        void AddSegment(Vector3 p0, Vector3 p1, float radius, int sub)
        {
            AddTube(p0, p1, radius, radius, sub, 3);
        }

        /// <summary>İki nokta arasına çokgen kesitli bir tüp ekler (uç yarıçapları farklı olabilir).</summary>
        void AddTube(Vector3 p0, Vector3 p1, float r0, float r1, int sub, int sides)
        {
            Vector3 axis = p1 - p0;
            float len = axis.magnitude;
            if (len < 1e-5f) return;
            axis /= len;
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 up = Vector3.Cross(axis, side);
            int b = _lv.Count;
            for (int i = 0; i < sides; i++)
            {
                float ang = i * (2f * Mathf.PI / sides);
                Vector3 off = Mathf.Cos(ang) * side + Mathf.Sin(ang) * up;
                _lv.Add(p0 + off * r0);
                _lv.Add(p1 + off * r1);
            }
            List<int> t = _lt[sub];
            for (int i = 0; i < sides; i++)
            {
                int i0 = b + 2 * i;
                int i1 = b + 2 * ((i + 1) % sides);
                Vector3 a = _lv[i0];
                Vector3 c1 = _lv[i0 + 1];
                Vector3 c2 = _lv[i1];
                Vector3 nrm = Vector3.Cross(c1 - a, c2 - a);
                Vector3 outward = 0.5f * (a + c2) - p0;
                if (Vector3.Dot(nrm, outward) >= 0f)
                {
                    t.Add(i0); t.Add(i0 + 1); t.Add(i1);
                    t.Add(i1); t.Add(i0 + 1); t.Add(i1 + 1);
                }
                else
                {
                    t.Add(i0); t.Add(i1); t.Add(i0 + 1);
                    t.Add(i1); t.Add(i1 + 1); t.Add(i0 + 1);
                }
            }
        }
    }
}
