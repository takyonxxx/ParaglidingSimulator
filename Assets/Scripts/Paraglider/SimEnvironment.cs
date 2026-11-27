using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Ortam: Fethiye - Ölüdeniz ve Babadağ. Arazi gerçek yükseklik verisinden kurulur (AWS "Terrain Tiles",
    /// SRTM tabanlı, ~30 m çözünürlük; Assets/Resources/Paraglider/OludenizDem.bytes). Harita 12 x 12 km'dir,
    /// merkezi 36.540° K, 29.150° D; +x doğu, +z kuzey, y = deniz seviyesinden yükseklik (m). Deniz y = 0'dadır;
    /// verideki düz deniz yüzeyinin altına kıyıdan uzaklaştıkça derinleşen bir dip eklenmiştir.
    /// Babadağ zirvesi (veride 1937 m) x = 2730, z = -1080; 1700 m kalkış pisti x = 1800, z = -90.
    /// </summary>
    public static class SimEnvironment
    {
        public const float TerrainSize = 12000f;
        public const int Grid = 400;
        /// <summary>Arazinin sıfır seviyesi deniz seviyesidir (gerçek yükseklik verisi).</summary>
        public const float SeaLevelM = 0f;
        public const float CentreLatDeg = 36.540f, CentreLonDeg = 29.150f;
        /// <summary>Babadağ 1700 m kalkış pisti (veriden seçilen, 1700 m'deki en düz sırt noktası).</summary>
        public static readonly Vector3 Takeoff1700 = new Vector3(1800f, 1711f, -90f);
        /// <summary>
        /// Kalkış pistinin baktığı yön: tam denize. Pistten 255-275° arasındaki her yönde deniz ~4 km ileridedir;
        /// ortası alınmıştır. Beton pist, pusula gülü, taş döşeli hazırlık alanı ve restoran bu yöne göre dizilir.
        /// </summary>
        public const float PadHeadingDeg = 265f;
        /// <summary>
        /// Uçuşun başladığı yer: tam 1700 m pistinin üstü (pistin üst kenarının 25 m ilerisi), kanat pistle aynı
        /// yöne, denize dönük.
        /// </summary>
        public const float StartX = 1775f, StartZ = -92f, StartHeadingDeg = PadHeadingDeg;
        public const int TextureSize = 2048;       // pikseli ~6 m (1024'te ~12 m idi: yakından bulanıktı)
        /// <summary>
        /// Başlangıç yüksekliği (yerden, m). Varsayılan, pistin 60 m üstüdür (~1765 m irtifa).
        /// Panelden 50-5000 m arasında ayarlanır.
        /// </summary>
        public const float DefaultStartHeight = 60f;
        public static float StartHeightAboveGround = DefaultStartHeight;
        /// <summary>Açılıştaki kamera: tam arkadan, hafif yukarıdan, kanadın tamamı görünecek uzaklıkta.</summary>
        public const float DefaultCamYaw = 0f, DefaultCamPitch = 9f, DefaultCamDistance = 19f;
        public static readonly Vector3 DefaultCamTarget = new Vector3(0f, 3.6f, 0f);
        public const float MinStartHeight = 50f;
        public const float MaxStartHeight = 5000f;

        /// <summary>
        /// Arazinin (x, z) noktasındaki yüksekliği (m): geniş dağ kütleleri + keskin sırtlar (ridged
        /// gürültü) + ayrıntı. (0,0) çevresi düz bir vadidir ve y = 0'dadır.
        /// </summary>
        public static float Height(float x, float z)
        {
            float flank;
            return HeightAndGully(x, z, out flank);
        }

        /// <summary>
        /// Yükseklik ve o noktadaki erozyon yarığı şiddeti (0..1). Biçim: koordinatlar önce büyük ölçekte
        /// bükülür (düz çizgisiz, doğal kıvrımlı sırtlar), üstüne geniş dağ kütleleri ve keskin sırtlar
        /// gelir; yükselmiş yamaçlara aşağı doğru inen dar su yarıkları oyulur (vadi tabanında yoktur).
        /// </summary>
        public static float HeightAndGully(float x, float z, out float gully)
        {
            float h = RawHeightAndGully(x, z, out gully);
            if (!_lakesReady) PickLakes();
            return Lakes.Count > 0 ? ApplyLakes(x, z, h) : h;
        }

        static float[] _dem;

        static void LoadDem()
        {
            int n = Grid + 1;
            _dem = new float[n * n];
            TextAsset ta = Resources.Load<TextAsset>("Paraglider/OludenizDem");
            if (ta == null || ta.bytes == null || ta.bytes.Length < n * n * 2)
            {
                Debug.LogError("Ölüdeniz yükseklik verisi bulunamadı (Resources/Paraglider/OludenizDem.bytes); arazi düz kalır.");
                return;
            }
            byte[] raw = ta.bytes;
            // 16 bit, küçük uçlu; değer = (yükseklik + 50 m) x 20  (5 cm adım).
            for (int i = 0; i < _dem.Length; i++) _dem[i] = (raw[2 * i] | (raw[2 * i + 1] << 8)) / 20f - 50f;
        }

        /// <summary>Harita kenarının dışında arazinin denize indiği kuşağın genişliği (m).</summary>
        public const float SkirtM = 46000f;

        /// <summary>Etek ve dış deniz ağının halka sayısı ve bir kenardaki bölme sayısı (ikisi aynı ağı kullanır).</summary>
        const int SkirtRings = 160, SkirtPerSide = 200;

        /// <summary>Kodla üretilen yüzey nesneleri çizilsin mi (kapalı: yalnızca arazi ve uydu görüntüsü).</summary>
        public static readonly bool SurfaceObjects = false;
        /// <summary>Arazi bu kadar x bu kadar parçaya bölünür; her parçanın kendi uydu dokusu vardır.</summary>
        public const int TerrainChunks = 4;
        /// <summary>Parçaların malzemeleri: sıra = güneyden kuzeye satır x TerrainChunks + batıdan doğuya sütun.</summary>
        public static Material[] TerrainMats;
        /// <summary>Arazi dokusu gerçek uydu / hava fotoğrafından mı geliyor?</summary>
        public static bool SatelliteLoaded;
        /// <summary>Eteğin (harita dışının) merkezden kenarına uzaklığı (m).</summary>
        public const float FarHalf = TerrainSize * 0.5f + SkirtM;

        /// <summary>Harita dışını da kaplayan uydu görüntüsü (+-FarHalf karesi); henüz inmediyse null.</summary>
        public static Texture2D FarTexture { get { return _farTex; } }
        /// <summary>Kuruluk / orman gerçek uydu görüntüsünden mi okunuyor (yoksa üretilmiş kurallardan)?</summary>
        public static bool RealLandCover { get { return _coverForest != null; } }

        const int CoverN = 256;         // haritanın yüzey örtüsü ızgarası: 256 x 256 (hücre ~47 m)
        static Color32[] _cover;

        static float[] _coverForest, _coverDry;

        /// <summary>
        /// Uydu görüntüsünün renginden yüzey örtüsü sınıfları (her hücre için orman ve kuruluk, 0..1).
        ///
        /// Sabit renk eşikleri işe yaramaz: bu bölgenin görüntüsü baştan sona koyu ve yeşilimsidir, sabit
        /// eşiklerle arazinin %58'i orman, yalnızca %11'i kuru çıkıyordu (kasaba ve çıplak yamaçlar bile kuru
        /// sayılmıyordu). Bunun yerine eşikler görüntünün kendi dağılımından alınır (yalnızca kara hücreleri):
        ///   orman = görüntünün koyu yarısında VE ortalamadan yeşil (çam ormanı, sık maki),
        ///   kuru  = görüntünün parlak yarısında VE ortalamadan az yeşil (çıplak kaya / toprak, kuru ot, tarla,
        ///           yerleşim), ayrıca en parlak %10 (kireçtaşı, kum, çatı) yeşilliğe bakılmadan.
        /// İkisi de olmayan hücreler ara örtüdür (seyrek maki, çayır). Önbellekteki gerçek karolarla denendi:
        /// kara ortalaması orman 0.39, kuru 0.23; Ovacık / Hisarönü, Babadağ'ın çıplak yamacı ve tarlalar kuru,
        /// ormanlı yamaçlar orman çıkıyor. Yine de kaba bir sınıflamadır; yamaç gölgesi ormana kayabilir.
        /// </summary>
        static void ClassifyCover()
        {
            _coverForest = null;
            _coverDry = null;
            if (_cover == null) return;
            int n = CoverN, count = n * n;
            float[] lum = new float[count], exg = new float[count];
            var landLum = new System.Collections.Generic.List<float>(count);
            var landExg = new System.Collections.Generic.List<float>(count);
            bool[] land = new bool[count];
            float half = TerrainSize * 0.5f, st = TerrainSize / n;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int k = j * n + i;
                    Color32 c = _cover[k];
                    float r = c.r / 255f, g = c.g / 255f, b = c.b / 255f, sum = r + g + b + 0.001f;
                    lum[k] = 0.30f * r + 0.59f * g + 0.11f * b;
                    exg[k] = (2f * g - r - b) / sum;                       // yeşillik: renk tonu, parlaklıktan bağımsız
                    land[k] = Height(-half + (i + 0.5f) * st, -half + (j + 0.5f) * st) > 1f;
                    if (land[k]) { landLum.Add(lum[k]); landExg.Add(exg[k]); }
                }
            if (landLum.Count < 100) return;
            landLum.Sort();
            landExg.Sort();
            System.Func<System.Collections.Generic.List<float>, float, float> pct = (list, q) =>
                list[Mathf.Clamp(Mathf.RoundToInt(q * (list.Count - 1)), 0, list.Count - 1)];
            float l25 = pct(landLum, 0.25f), l50 = pct(landLum, 0.50f), l55 = pct(landLum, 0.55f), l85 = pct(landLum, 0.85f);
            float l88 = pct(landLum, 0.88f), l97 = pct(landLum, 0.97f);
            float e15 = pct(landExg, 0.15f), e25 = pct(landExg, 0.25f), e45 = pct(landExg, 0.45f), e55 = pct(landExg, 0.55f);
            _coverForest = new float[count];
            _coverDry = new float[count];
            float sumF = 0f, sumD = 0f;
            for (int k = 0; k < count; k++)
            {
                if (!land[k]) continue;                                    // deniz: ne orman ne kuru
                float f = Step(l55, l25, lum[k]) * Step(e25, e55, exg[k]);
                float d = Mathf.Clamp01(Step(l50, l85, lum[k]) * Step(e45, e15, exg[k]) + Step(l88, l97, lum[k]));
                _coverForest[k] = f;
                _coverDry[k] = d * (1f - f);
                sumF += f;
                sumD += _coverDry[k];
            }
            Debug.Log("Yüzey örtüsü (uydu görüntüsünden): kara hücresi " + landLum.Count + " | orman ort. " + (sumF / landLum.Count).ToString("F2")
                      + " | kuru ort. " + (sumD / landLum.Count).ToString("F2"));
        }

        /// <summary>
        /// Uydu görüntüsünden o noktadaki yüzey örtüsü (ClassifyCover'ın hazırladığı sınıflar): orman / sık maki
        /// ısıyı buharlaşmaya harcar, kuru ve çıplak yüzey iyi ısınır. Görüntü yoksa ya da nokta harita
        /// dışındaysa false.
        /// </summary>
        static bool Cover(float x, float z, out float forest, out float dry)
        {
            forest = 0f;
            dry = 0f;
            if (_coverForest == null) return false;
            float half = TerrainSize * 0.5f;
            if (Mathf.Abs(x) >= half || Mathf.Abs(z) >= half) return false;
            // İki yönlü ara değer: hücre sınırlarında (47 m) sıçrama olmasın.
            float gx = Mathf.Clamp((x + half) / TerrainSize * CoverN - 0.5f, 0f, CoverN - 1.001f);
            float gz = Mathf.Clamp((z + half) / TerrainSize * CoverN - 0.5f, 0f, CoverN - 1.001f);
            int i = (int)gx, j = (int)gz, o = j * CoverN + i;
            float fx = gx - i, fz = gz - j;
            forest = Mathf.Lerp(Mathf.Lerp(_coverForest[o], _coverForest[o + 1], fx), Mathf.Lerp(_coverForest[o + CoverN], _coverForest[o + CoverN + 1], fx), fz);
            dry = Mathf.Lerp(Mathf.Lerp(_coverDry[o], _coverDry[o + 1], fx), Mathf.Lerp(_coverDry[o + CoverN], _coverDry[o + CoverN + 1], fx), fz);
            return true;
        }

        /// <summary>
        /// Belcekız kumsalının (Ölüdeniz, 36.5497 K 29.1245 D) açığında, kıyıdan offshoreM metre uzaktaki deniz
        /// noktası ve oradan kıyıya bakan yön. Kıyı, yükseklik verisinde kumsala en yakın deniz noktasıdır.
        /// </summary>
        public static void SeaOffBelcekiz(float offshoreM, out Vector3 point, out Vector3 toShore)
        {
            const float bx = -2281f, bz = 1078f;
            bool baseIsSea = Height(bx, bz) < 0f;
            float bestD = 1e9f;
            Vector3 bestDir = new Vector3(-0.7071f, 0f, -0.7071f);
            for (int a = 0; a < 360; a += 5)
            {
                float rad = a * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                for (float d = 20f; d <= 1500f; d += 20f)
                {
                    bool sea = Height(bx + dir.x * d, bz + dir.z * d) < 0f;
                    if (sea == baseIsSea) continue;
                    if (d < bestD) { bestD = d; bestDir = dir; }
                    break;
                }
            }
            if (bestD > 1e8f) bestD = 300f;
            // Nokta karadaysa en yakın denize doğru kıyıyı geçip açılır; denizdeyse en yakın karadan uzaklaşır.
            float go = baseIsSea ? -Mathf.Max(0f, offshoreM - bestD) : bestD + offshoreM;
            point = new Vector3(bx + bestDir.x * go, 0f, bz + bestDir.z * go);
            toShore = baseIsSea ? bestDir : -bestDir;
        }

        static Material _skirtMat;
        static Texture2D _skirtTex, _farTex;
        static float[] _far;            // harita dışının gerçek yükseklikleri: _farN x _farN, +-FarHalf karesi
        static int _farN;

        static void UseFarDem(float[] grid, int n)
        {
            if (grid == null || n < 2 || grid.Length < n * n) return;
            // Veride deniz 0 m düzdür: deniz yüzeyinin altına alınır ki deniz ağı çizilsin, etek çizilmesin.
            for (int i = 0; i < n * n; i++) if (grid[i] < 0.6f) grid[i] = -30f;
            _far = grid;
            _farN = n;
        }

        /// <summary>Harita dışının gerçek yükseklik verisi geldi: etek ve dış deniz yeniden kurulur.</summary>
        public static void SetFarDem(float[] grid, int n)
        {
            UseFarDem(grid, n);
            if (_far == null) return;
            GameObject oldSkirt = GameObject.Find("TerrainSkirt");
            if (oldSkirt != null) { oldSkirt.name = "TerrainSkirtOld"; UnityEngine.Object.Destroy(oldSkirt); }
            GameObject oldSea = GameObject.Find("Sea");
            if (oldSea != null) { oldSea.name = "SeaOld"; UnityEngine.Object.Destroy(oldSea); }
            BuildSkirt();
            BuildSea();
        }

        /// <summary>Harita dışının uydu görüntüsü geldi: eteğe takılır.</summary>
        public static void SetFarTexture(Texture2D tex)
        {
            _farTex = tex;
            ApplySkirtTexture();
        }

        static float FarSample(float x, float z)
        {
            float st = 2f * FarHalf / (_farN - 1);
            float gx = Mathf.Clamp((x + FarHalf) / st, 0f, _farN - 1.001f);
            float gz = Mathf.Clamp((z + FarHalf) / st, 0f, _farN - 1.001f);
            int ix = (int)gx, iz = (int)gz;
            float fx = gx - ix, fz = gz - iz;
            int o = iz * _farN + ix;
            float h0 = _far[o] + (_far[o + 1] - _far[o]) * fx;
            float h1 = _far[o + _farN] + (_far[o + _farN + 1] - _far[o + _farN]) * fx;
            return h0 + (h1 - h0) * fz;
        }

        /// <summary>Malzemeye doku, doku ölçeği / kayması ve yakın ayrıntı gürültüsü oranını yazar.</summary>
        public static void SetTerrainTexture(Material mat, Texture tex, Vector2 scale, Vector2 offset, float detail)
        {
            if (mat == null) return;
            if (mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", tex);
                mat.SetTextureScale("_MainTex", scale);
                mat.SetTextureOffset("_MainTex", offset);
            }
            if (mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTextureScale("_BaseMap", scale);
                mat.SetTextureOffset("_BaseMap", offset);
            }
            if (mat.HasProperty("_Detail")) mat.SetFloat("_Detail", detail);
        }

        /// <summary>
        /// Eteğin dokusu: gerçek uydu görüntüsü varsa o (etek UV'si +-FarHalf karesine yayılır), yoksa 2600 m'de bir
        /// aynalanarak yinelenen üretilmiş orman / açıklık dokusu.
        /// </summary>
        static void ApplySkirtTexture()
        {
            if (_skirtMat == null) return;
            if (_farTex != null) SetTerrainTexture(_skirtMat, _farTex, Vector2.one, Vector2.zero, 0f);
            else
            {
                float rep = 2f * FarHalf / 2600f;
                SetTerrainTexture(_skirtMat, _skirtTex, new Vector2(rep, rep), Vector2.zero, 1f);
            }
        }

        /// <summary>r. halkanın harita yarı kenarına göre ölçeği: 0. halka tam kenardadır, dışa doğru aralık büyür.</summary>
        static float SkirtScale(int r)
        {
            if (r <= 0) return 1f;
            float t = r / (float)SkirtRings;
            return 1f + Mathf.Pow(t, 1.8f) * (SkirtM / (TerrainSize * 0.5f)) + 0.0005f;
        }

        /// <summary>Kenar boyunca saat yönünde dolaşan i. noktanın birim kare üzerindeki yeri (güney, doğu, kuzey, batı).</summary>
        static void SkirtEdge(int i, out float ex, out float ez)
        {
            int side = i / SkirtPerSide;
            float f = (i % SkirtPerSide) / (float)SkirtPerSide * 2f - 1f;
            ex = side == 0 ? f : side == 1 ? 1f : side == 2 ? -f : -1f;
            ez = side == 0 ? -1f : side == 1 ? f : side == 2 ? 1f : -f;
        }

        /// <summary>
        /// Gerçek arazi: yükseklik haritasından iki yönlü doğrusal ara değer. Haritanın dışında veri yoktur;
        /// orası gerçek coğrafyanın genel düzenine göre üretilir: batı ve güneybatı açık denizdir (kara kenardan
        /// kısa bir mesafede, girintili çıkıntılı bir kıyıyla denize iner), kuzey, doğu ve güneydoğu karadır
        /// (tepeler ve uzakta yükselen dağlar olarak sürer, ufuk pusunda kaybolur). Böylece harita ne denizde ne
        /// karada düz bir çizgiyle kesilir.
        /// </summary>
        static float RawHeightAndGully(float x, float z, out float gully)
        {
            gully = 0f;
            if (_dem == null) LoadDem();
            float halfMap = TerrainSize * 0.5f;
            float scale = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) / halfMap;
            if (scale > 1f)
            {
                float g0;
                float edge = RawHeightAndGully(x / scale * 0.9999f, z / scale * 0.9999f, out g0);
                float d = (scale - 1f) * halfMap;                          // harita kenarına uzaklık (m)
                // Deniz kenarı: dip kenardan açığa doğru hızla derinleşir (sığ dip ufka kadar sürerse deniz
                // yüzeyiyle neredeyse aynı düzlemde kalır ve uzakta yüzeyin içinden görünür).
                // Gerçek yükseklik verisi (SatelliteTiles indirir) varsa harita dışı da gerçektir; harita kenarındaki
                // ilk 500 m'de 30 m'lik harita verisinden daha kaba uzak veriye yumuşak geçilir.
                if (_far != null) return Mathf.Lerp(edge, FarSample(x, z), Step(0f, 500f, d));
                if (edge <= 0f) return Mathf.Min(edge, Mathf.Lerp(edge, -60f, Step(0f, 2500f, d)));
                // Kara / deniz yönü: merkezden bakınca 190-310° arası deniz, gerisi kara; sınır 25° içinde ve
                // gürültüyle oynayarak geçer (düz bir hat olmaz).
                float brg = Mathf.Repeat(Mathf.Atan2(x, z) * Mathf.Rad2Deg, 360f);
                brg += 22f * (Mathf.PerlinNoise(x * 0.00035f + 12f, z * 0.00035f + 31f) - 0.5f);
                float land = 1f - Step(175f, 200f, brg) * (1f - Step(300f, 325f, brg));
                // Deniz yanı: kıyı kenardan 350-1500 m açıkta, yer yer burun ve koy yaparak.
                float shore = 350f + 1150f * Mathf.PerlinNoise(x * 0.0009f + 70f, z * 0.0009f + 15f);
                float hSea = Mathf.Lerp(edge, -10f, Step(0f, shore, d)) - 50f * Step(shore, shore + 4000f, d);
                // Kara yanı: tepeler kenarda sıfırdan başlar; uzaklaştıkça arazi dağlara doğru yükselir.
                float grow = Step(0f, 900f, d);
                float far = Step(2500f, 16000f, d);
                float hills = 210f * (Mathf.PerlinNoise(x * 0.00050f + 40f, z * 0.00050f + 90f) - 0.45f)
                              + 85f * (Mathf.PerlinNoise(x * 0.0016f + 7f, z * 0.0016f + 3f) - 0.5f)
                              + 26f * (Mathf.PerlinNoise(x * 0.0052f + 21f, z * 0.0052f + 55f) - 0.5f);
                float ranges = 1100f * Mathf.Pow(Mathf.PerlinNoise(x * 0.00011f + 5f, z * 0.00011f + 77f), 1.6f);
                float hLand = Mathf.Max(6f, Mathf.Lerp(edge, 260f + ranges, far) + hills * grow);
                return Mathf.Lerp(hSea, hLand, land);
            }
            float step = TerrainSize / Grid;
            float gx = Mathf.Clamp((x + TerrainSize * 0.5f) / step, 0f, Grid - 0.001f);
            float gz = Mathf.Clamp((z + TerrainSize * 0.5f) / step, 0f, Grid - 0.001f);
            int ix = (int)gx, iz = (int)gz;
            float fx = gx - ix, fz = gz - iz;
            int n = Grid + 1, o = iz * n + ix;
            float h0 = _dem[o] + (_dem[o + 1] - _dem[o]) * fx;
            float h1 = _dem[o + n] + (_dem[o + n + 1] - _dem[o + n]) * fx;
            return h0 + (h1 - h0) * fz;
        }

        /// <summary>
        /// Eşik geçişi (GLSL smoothstep): x, a'da 0, b'de 1. Dikkat: Mathf.SmoothStep(a, b, t) bunun
        /// aynısı DEĞİLDİR (o, a ile b arasında t'ye göre ara değer verir).
        /// </summary>
        static float Step(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        // ------------------------------------------------------------------ göller ve baraj

        /// <summary>
        /// Durgun su: doğal göl ya da baraj gölü. Kıyı çizgisi düzgün bir daire değildir (rim açıya göre
        /// değişir); su, bu sınırın içinde arazinin su seviyesinden alçak kaldığı her yeri doldurur, yani
        /// kıyı arazinin eş yükselti eğrisini izler (koylar, burunlar, adacıklar kendiliğinden oluşur).
        /// </summary>
        public struct Lake
        {
            public float x, z, radius, level, band, deepen, seed;
            public bool dam;
        }

        public static readonly System.Collections.Generic.List<Lake> Lakes = new System.Collections.Generic.List<Lake>();
        static bool _lakesReady;

        static float RawHeight(float x, float z)
        {
            float g;
            return RawHeightAndGully(x, z, out g);
        }

        /// <summary>Gölün (cos, sin) yönündeki sınır yarıçapı.</summary>
        static float LakeRim(Lake l, float c, float sn)
        {
            return l.radius * (0.80f + 0.30f * Mathf.PerlinNoise(c * 1.3f + 10f + l.seed, sn * 1.3f + 10f + 0.7f * l.seed));
        }

        /// <summary>
        /// Havzayı araziye işler: su altında kalan zemin biraz derinleşir; sınır boyunca seviyenin altında
        /// kalan alçak yerler seviyenin biraz üstüne kaldırılır (doğal gölde alçak bir kıyı sırtı, barajda
        /// vadiyi kapatan set). Yüksek arazi olduğu gibi kalır.
        /// </summary>
        static float ApplyLakes(float x, float z, float h)
        {
            for (int i = 0; i < Lakes.Count; i++)
            {
                Lake l = Lakes[i];
                float dx = x - l.x, dz = z - l.z;
                float d2 = dx * dx + dz * dz;
                float lim = l.radius * 1.12f + l.band;
                if (d2 > lim * lim) continue;
                float r = Mathf.Sqrt(d2);
                float rim = r > 0.01f ? LakeRim(l, dx / r, dz / r) : l.radius;
                float rw = rim - 0.3f * l.band;
                if (r < rw && l.deepen > 0f)
                    h -= l.deepen * Step(l.level + 3f, l.level - 3f, h) * Step(0f, 0.35f, 1f - r / rw);
                float e = r < rim ? Step(rw, rim, r) : Step(rim + l.band, rim + 0.5f * l.band, r);
                float top = l.level + 1.8f;
                if (e > 0f && h < top) h += e * (top - h);
            }
            return h;
        }

        /// <summary>Noktanın yakınındaki göl; rel = merkeze uzaklık / su sınırı (1'den küçük: su alanının içi).</summary>
        public static bool LakeAt(float x, float z, out Lake lake, out float rel)
        {
            if (!_lakesReady) PickLakes();
            for (int i = 0; i < Lakes.Count; i++)
            {
                Lake l = Lakes[i];
                float dx = x - l.x, dz = z - l.z;
                float d2 = dx * dx + dz * dz;
                float lim = l.radius * 1.9f + l.band;
                if (d2 > lim * lim) continue;
                float r = Mathf.Sqrt(d2);
                float rim = r > 0.01f ? LakeRim(l, dx / r, dz / r) : l.radius;
                lake = l;
                rel = r / (rim + 0.25f * l.band);
                return true;
            }
            lake = new Lake();
            rel = 99f;
            return false;
        }

        /// <summary>Su derinliği (m); karada 0.</summary>
        public static float WaterDepth(float x, float z)
        {
            float sea = Height(x, z);
            if (sea < 0f) return -sea;
            Lake l; float rel;
            if (!LakeAt(x, z, out l, out rel) || rel >= 1f) return 0f;
            return Mathf.Max(0f, l.level - Height(x, z));
        }

        // Çizilen arazi ağının köşe yükseklikleri. Ağ 30 m aralıklıdır ve köşeler arası düz üçgenlerdir;
        // formülle hesaplanan yükseklik (Height) köşeler arasında ağdan birkaç metre sapabilir. Görünen
        // yüzeyin altına girmemek için iniş ve kamera ağın kendisini kullanır.
        static float[] _gridH;

        /// <summary>Çizilen arazi ağının (x, z) noktasındaki yüksekliği; ağın dışında formül değeri.</summary>
        public static float MeshHeight(float x, float z)
        {
            if (_gridH == null) return Height(x, z);
            float step = TerrainSize / Grid;
            float gx = (x + TerrainSize * 0.5f) / step, gz = (z + TerrainSize * 0.5f) / step;
            if (gx < 0f || gz < 0f || gx >= Grid || gz >= Grid) return Height(x, z);
            int ix = (int)gx, iz = (int)gz;
            float fx = gx - ix, fz = gz - iz;
            int n = Grid + 1;
            float ha = _gridH[iz * n + ix], hb = _gridH[iz * n + ix + 1];
            float hc = _gridH[(iz + 1) * n + ix], hd = _gridH[(iz + 1) * n + ix + 1];
            // Ağdaki üçgen bölünmesiyle aynı: köşegen b-c.
            if (fx + fz <= 1f) return ha + fx * (hb - ha) + fz * (hc - ha);
            return hd + (1f - fx) * (hc - hd) + (1f - fz) * (hb - hd);
        }

        /// <summary>Üzerine inilebilen yüzey: görünen kara (arazi ağı) ya da su yüzeyi.</summary>
        public static float SurfaceHeight(float x, float z)
        {
            float h = Mathf.Max(Height(x, z), MeshHeight(x, z));
            if (h < 0f) return 0f;                       // deniz yüzeyi
            Lake l; float rel;
            if (LakeAt(x, z, out l, out rel) && rel < 1f && h < l.level) return l.level;
            return h;
        }

        /// <summary>
        /// Su yerlerini ham araziden seçer. Baraj: iki yanı yüksek bir vadide, çevresinin küçük bir bölümü
        /// (vadi çıkışı) su seviyesinin altında kalan yer; set orayı kapatır. Doğal göller: alçak, düz
        /// tabanlı çukurlar (çevresi neredeyse her yönde su seviyesinden yüksek).
        /// </summary>
        static void PickLakes()
        {
            _lakesReady = true;
            Lakes.Clear();
            // Gerçek arazide uydurma göl / baraj yoktur; su denizdir (BuildSea).
            if (TerrainSize > 0f) return;
            System.Random rng = new System.Random(9917);
            float half = TerrainSize * 0.5f - 900f;

            // ---- Baraj ----
            Lake bestDam = new Lake(), looseDam = new Lake();
            float bestScore = -1f, looseScore = -1e9f;
            for (int tries = 0, found = 0; tries < 6000 && found < 60; tries++)
            {
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * half;
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * half;
                float R = Mathf.Lerp(380f, 560f, (float)rng.NextDouble());
                if (x * x + z * z < (900f + R) * (900f + R)) continue;
                float hc = RawHeight(x, z);
                if (hc > 280f) continue;
                float level = hc + 24f;
                int low = 0; float ringMax = -1e9f, ringMin = 1e9f;
                const int ring = 24;
                for (int k = 0; k < ring; k++)
                {
                    float a = 2f * Mathf.PI * k / ring;
                    float hr = RawHeight(x + Mathf.Cos(a) * R, z + Mathf.Sin(a) * R);
                    if (hr < level - 3f) low++;
                    ringMax = Mathf.Max(ringMax, hr);
                    ringMin = Mathf.Min(ringMin, hr);
                }
                if (low >= 1 && low <= 10 && level - ringMin <= 60f)
                {
                    float ls = (ringMax - level) - 8f * Mathf.Abs(low - 4) - 0.5f * Mathf.Max(0f, level - ringMin - 40f);
                    if (ls > looseScore)
                    {
                        looseScore = ls;
                        looseDam = new Lake { x = x, z = z, radius = R, level = level, band = 120f, deepen = 0f,
                                              seed = (float)rng.NextDouble() * 40f, dam = true };
                    }
                }
                if (low < 2 || low > 7) continue;                    // çevrenin %8-30'u açık: tek bir vadi çıkışı
                if (level - ringMin > 48f) continue;                 // set çok yüksek olmasın
                if (ringMax < level + 45f) continue;                 // vadi yamaçları
                found++;
                float score = (ringMax - level) - 6f * low;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestDam = new Lake { x = x, z = z, radius = R, level = level, band = 120f, deepen = 0f,
                                         seed = (float)rng.NextDouble() * 40f, dam = true };
                }
            }
            if (bestScore > -1f) Lakes.Add(bestDam);
            else if (looseScore > -1e8f) Lakes.Add(looseDam);

            // ---- Doğal göller ----
            var cand = new System.Collections.Generic.List<Vector4>();      // x, z, R, kıyı açığı
            for (int tries = 0; tries < 7000; tries++)
            {
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * half;
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * half;
                float R = Mathf.Lerp(190f, 480f, (float)rng.NextDouble());
                if (x * x + z * z < (750f + R) * (750f + R)) continue;
                float hc = RawHeight(x, z);
                if (hc > 300f) continue;
                float level = hc + 4f;
                float ringMin = 1e9f, sum = 0f;
                const int ring = 16;
                for (int k = 0; k < ring; k++)
                {
                    float a = 2f * Mathf.PI * k / ring;
                    float hr = RawHeight(x + Mathf.Cos(a) * R, z + Mathf.Sin(a) * R);
                    ringMin = Mathf.Min(ringMin, hr);
                    sum += hr;
                }
                float gap = level + 1.8f - ringMin;                  // kıyıda kapatılması gereken en büyük açık
                if (gap > 14f) continue;
                if (sum / ring - hc > 70f) continue;                 // dar kanyon değil
                // Göl tabanı gerçekten düz mü: yarı yarıçapta arazi seviyeyi fazla aşmasın.
                int wet = 0;
                for (int k = 0; k < 8; k++)
                {
                    float a = 2f * Mathf.PI * k / 8f;
                    if (RawHeight(x + Mathf.Cos(a) * R * 0.5f, z + Mathf.Sin(a) * R * 0.5f) < level + 1f) wet++;
                }
                if (wet < 5) continue;
                cand.Add(new Vector4(x, z, R, gap - 0.004f * R));    // büyük ve kendiliğinden kapalı olan önce
            }
            cand.Sort((a, b) => a.w.CompareTo(b.w));
            for (int i = 0; i < cand.Count && Lakes.Count < 6; i++)
            {
                bool ok = true;
                for (int j = 0; j < Lakes.Count; j++)
                {
                    float dx = Lakes[j].x - cand[i].x, dz = Lakes[j].z - cand[i].y;
                    float min = 1300f + Lakes[j].radius + cand[i].z;
                    if (dx * dx + dz * dz < min * min) { ok = false; break; }
                }
                if (!ok) continue;
                float R = cand[i].z;
                Lakes.Add(new Lake { x = cand[i].x, z = cand[i].y, radius = R, level = RawHeight(cand[i].x, cand[i].y) + 4f,
                                     band = Mathf.Max(90f, 0.3f * R), deepen = 6f, seed = i * 7.31f + 3f, dam = false });
            }
            string report = "Su: " + Lakes.Count + " (aday göl " + cand.Count + ")";
            for (int i = 0; i < Lakes.Count; i++)
                report += "\n  " + (Lakes[i].dam ? "baraj" : "göl") + " x=" + Lakes[i].x.ToString("F0") + " z=" + Lakes[i].z.ToString("F0")
                          + " R=" + Lakes[i].radius.ToString("F0") + " seviye=" + Lakes[i].level.ToString("F0");
            Debug.Log(report);
        }

        /// <summary>
        /// Deniz: y = 0'da duran yüzey. Harita üstünde arazi çözünürlüğünün yarısında bir ağdır; her köşe
        /// derinliğini renk olarak taşır (kıyıda turkuaz, açıkta lacivert). Haritanın batısında ve
        /// güneybatısında (gerçekte açık deniz) ufka kadar uzanan iki derin su levhası vardır.
        /// </summary>
        static void BuildSea()
        {
            Material wm = WaterMaterial();
            if (wm.HasProperty("_Deep")) wm.SetColor("_Deep", new Color(0.02f, 0.17f, 0.46f));
            if (wm.HasProperty("_Shallow")) wm.SetColor("_Shallow", new Color(0.17f, 0.58f, 0.64f));
            const int g = 400;                              // 30 m: kıyıdaki derinlik (renk) geçişi arazi ızgarasıyla aynı incelikte
            float half = TerrainSize * 0.5f, st = TerrainSize / g;
            var v = new System.Collections.Generic.List<Vector3>((g + 1) * (g + 1) + 16);
            var col = new System.Collections.Generic.List<Color>((g + 1) * (g + 1) + 16);
            var tr = new System.Collections.Generic.List<int>(g * g * 6 + 24);
            for (int iz = 0; iz <= g; iz++)
                for (int ix = 0; ix <= g; ix++)
                {
                    float x = -half + ix * st, z = -half + iz * st;
                    v.Add(new Vector3(x, 0f, z));
                    col.Add(new Color(Mathf.Clamp01(-Height(x, z) / 22f), 0f, 0f, 1f));
                }
            for (int iz = 0; iz < g; iz++)
                for (int ix = 0; ix < g; ix++)
                {
                    int a = iz * (g + 1) + ix, b = a + 1, c = a + g + 1, d = c + 1;
                    // Tamamen karada kalan kareler çizilmez.
                    if (col[a].r <= 0f && col[b].r <= 0f && col[c].r <= 0f && col[d].r <= 0f) continue;
                    tr.Add(a); tr.Add(c); tr.Add(b); tr.Add(b); tr.Add(c); tr.Add(d);
                }
            // Haritanın dışı: etekle birebir aynı halkalı ağ (aynı noktalar). Bütün köşeleri karada olan kareler
            // çizilmez: deniz karanın altında sürmez, böylece uzakta kara ile deniz üst üste binip birbirinin
            // içinden görünmez. Etek de tersini yapar (tamamen su altındaki kareleri çizmez); her kare en az
            // birinde çizildiği için delik kalmaz. Kıyıyı kesen karelerde deniz yüzeyi karanın altına doğru dalar,
            // kesişim çizgisi net kalır.
            int ringBase = v.Count;
            int ringLoop = SkirtPerSide * 4;
            float[] ringH = new float[ringLoop * (SkirtRings + 1)];
            for (int r = 0; r <= SkirtRings; r++)
            {
                float sc = SkirtScale(r);
                float outD = (sc - 1f) * half;
                for (int i = 0; i < ringLoop; i++)
                {
                    float ex, ez;
                    SkirtEdge(i, out ex, out ez);
                    float x = ex * half * sc, z = ez * half * sc;
                    float h = Height(x, z);
                    float y = h > 0f ? -Mathf.Min(60f, 2f * h) * Step(0f, 2000f, outD) : 0f;
                    v.Add(new Vector3(x, y, z));
                    col.Add(new Color(Mathf.Clamp01(-h / 22f), 0f, 0f, 1f));
                    ringH[r * ringLoop + i] = h;
                }
            }
            for (int r = 0; r < SkirtRings; r++)
                for (int i = 0; i < ringLoop; i++)
                {
                    int qa = r * ringLoop + i, qb = r * ringLoop + (i + 1) % ringLoop, qc = qa + ringLoop, qd = qb + ringLoop;
                    if (ringH[qa] > 1.5f && ringH[qb] > 1.5f && ringH[qc] > 1.5f && ringH[qd] > 1.5f) continue;
                    tr.Add(ringBase + qa); tr.Add(ringBase + qc); tr.Add(ringBase + qb);
                    tr.Add(ringBase + qb); tr.Add(ringBase + qc); tr.Add(ringBase + qd);
                }
            Mesh m = new Mesh();
            m.name = "Sea";
            m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetColors(col);
            m.SetTriangles(tr, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            GameObject go = new GameObject("Sea");
            go.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = wm;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Material WaterMaterial()
        {
            Shader sh = Resources.Load<Shader>("Paraglider/Water");
            if (sh == null) sh = Shader.Find("ParaglidingSim/Water");
            if (sh != null && sh.isSupported) return new Material(sh);
            return LitMaterial(new Color(0.14f, 0.34f, 0.44f));
        }

        /// <summary>İki nokta arasındaki doğru (kenar payıyla) bir göle giriyor mu?</summary>
        static bool CrossesWater(Vector3 a, Vector3 b, float margin)
        {
            for (int i = 0; i < Lakes.Count; i++)
            {
                Vector2 c = new Vector2(Lakes[i].x, Lakes[i].z), p = new Vector2(a.x, a.z), q = new Vector2(b.x, b.z);
                Vector2 d = q - p;
                float t = d.sqrMagnitude > 1f ? Mathf.Clamp01(Vector2.Dot(c - p, d) / d.sqrMagnitude) : 0f;
                float lim = Lakes[i].radius * 1.12f + Lakes[i].band + margin;
                if ((p + t * d - c).sqrMagnitude < lim * lim) return true;
            }
            return false;
        }

        /// <summary>
        /// Su yüzeyleri ve baraj gövdesi. Su, seviyede duran bir disktir; kıyıyı arazinin kendisi keser.
        /// Baraj: setin vadiyi kapattığı yay boyunca beton kret (üstünde yol), mansap yüzünde beton kaplama,
        /// ortada dolusavak ve gölün içinde su alma kulesi.
        /// </summary>
        static void BuildWater()
        {
            if (!_lakesReady) PickLakes();
            if (Lakes.Count == 0) return;
            GameObject root = new GameObject("Water");
            Material wm = WaterMaterial();
            var conV = new System.Collections.Generic.List<Vector3>(); var conT = new System.Collections.Generic.List<int>();
            var topV = new System.Collections.Generic.List<Vector3>(); var topT = new System.Collections.Generic.List<int>();
            var foamV = new System.Collections.Generic.List<Vector3>(); var foamT = new System.Collections.Generic.List<int>();
            for (int li = 0; li < Lakes.Count; li++)
            {
                Lake l = Lakes[li];
                const int segs = 96, rings = 12;
                Vector3[] v = new Vector3[1 + segs * rings];
                Color[] col = new Color[v.Length];
                int[] tr = new int[segs * 3 + segs * (rings - 1) * 6];
                v[0] = new Vector3(l.x, l.level, l.z);
                col[0] = new Color(Mathf.Clamp01((l.level - Height(l.x, l.z)) / 7f), 0f, 0f, 1f);
                for (int sg = 0; sg < segs; sg++)
                {
                    float a = 2f * Mathf.PI * sg / segs;
                    float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    float edge = LakeRim(l, c, sn) + 0.25f * l.band;
                    for (int rg = 0; rg < rings; rg++)
                    {
                        float rr = edge * (rg + 1) / rings;
                        float px = l.x + c * rr, pz = l.z + sn * rr;
                        int idx = 1 + sg * rings + rg;
                        v[idx] = new Vector3(px, l.level, pz);
                        col[idx] = new Color(Mathf.Clamp01((l.level - Height(px, pz)) / 7f), 0f, 0f, 1f);
                    }
                }
                int k = 0;
                for (int sg = 0; sg < segs; sg++)
                {
                    int s0 = 1 + sg * rings, s1 = 1 + ((sg + 1) % segs) * rings;
                    tr[k++] = 0; tr[k++] = s1; tr[k++] = s0;
                    for (int rg = 0; rg < rings - 1; rg++)
                    {
                        tr[k++] = s0 + rg; tr[k++] = s1 + rg; tr[k++] = s1 + rg + 1;
                        tr[k++] = s0 + rg; tr[k++] = s1 + rg + 1; tr[k++] = s0 + rg + 1;
                    }
                }
                Mesh m = new Mesh();
                m.name = l.dam ? "Reservoir" : "Lake";
                m.vertices = v;
                m.colors = col;
                m.triangles = tr;
                m.RecalculateNormals();
                m.RecalculateBounds();
                GameObject go = new GameObject(m.name);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = wm;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                if (!l.dam) continue;
                // ---- Baraj gövdesi ----
                const int N = 240, prof = 11;
                Vector3[] prev = new Vector3[prof], cur = new Vector3[prof];
                bool prevOk = false;
                float crestY = l.level + 3.2f;
                float worst = 0f, worstA = 0f;
                for (int q = 0; q <= N; q++)
                {
                    float a = 2f * Mathf.PI * q / N;
                    float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    float rim = LakeRim(l, c, sn);
                    float rc = rim + 0.25f * l.band;
                    float raw = RawHeight(l.x + c * rc, l.z + sn * rc);
                    bool ok = raw < l.level - 2f;
                    if (l.level - raw > worst) { worst = l.level - raw; worstA = a; }
                    cur[0] = new Vector3(l.x + c * (rc - 5f), l.level - 2f, l.z + sn * (rc - 5f));
                    cur[1] = new Vector3(cur[0].x, crestY, cur[0].z);
                    cur[2] = new Vector3(l.x + c * (rc + 5f), crestY, l.z + sn * (rc + 5f));
                    float rEnd = rim + l.band + 8f;
                    for (int j = 3; j < prof; j++)
                    {
                        float rr = Mathf.Lerp(rc + 5f, rEnd, (j - 2) / (float)(prof - 3));
                        float px = l.x + c * rr, pz = l.z + sn * rr;
                        cur[j] = new Vector3(px, Mathf.Min(crestY, Height(px, pz) + 2.4f), pz);
                    }
                    if (ok && prevOk)
                        for (int j = 0; j < prof - 1; j++)
                        {
                            if (j == 1) Quad(topV, topT, prev[j], prev[j + 1], cur[j + 1], cur[j]);
                            else Quad(conV, conT, prev[j], prev[j + 1], cur[j + 1], cur[j]);
                        }
                    prevOk = ok;
                    Vector3[] tmp = prev; prev = cur; cur = tmp;
                }
                if (worst > 2f)
                {
                    // Dolusavak: setin en yüksek yerinde mansap yüzünden aşağı inen beyaz su şeridi.
                    float c = Mathf.Cos(worstA), sn = Mathf.Sin(worstA);
                    Vector3 tan = new Vector3(-sn, 0f, c) * 9f;
                    float rim = LakeRim(l, c, sn);
                    float r0 = rim + 0.25f * l.band + 5.2f, r1 = rim + l.band + 30f;
                    Vector3 last = Vector3.zero;
                    for (int j = 0; j <= 12; j++)
                    {
                        float rr = Mathf.Lerp(r0, r1, j / 12f);
                        float px = l.x + c * rr, pz = l.z + sn * rr;
                        Vector3 pt = new Vector3(px, Mathf.Min(crestY + 0.3f, Height(px, pz) + 2.9f), pz);
                        if (j > 0) Quad(foamV, foamT, last - tan, last + tan, pt + tan, pt - tan);
                        last = pt;
                    }
                    // Su alma kulesi: gölün içinde, sete yakın.
                    Vector3 tower = new Vector3(l.x + c * (rim - 0.3f * l.band - 26f), l.level - 3f, l.z + sn * (rim - 0.3f * l.band - 26f));
                    float yaw = Mathf.Atan2(c, sn) * Mathf.Rad2Deg;
                    Box(conV, conT, tower, 4.5f, 14f, 4.5f, yaw);
                    Box(topV, topT, tower + Vector3.up * 14f, 5.4f, 0.8f, 5.4f, yaw);
                }
            }
            Emit("DamConcrete", conV, conT, new Color(0.76f, 0.75f, 0.71f), root.transform);
            Emit("DamCrest", topV, topT, new Color(0.33f, 0.33f, 0.35f), root.transform);
            Emit("Spillway", foamV, foamT, new Color(0.94f, 0.96f, 0.97f), root.transform);
        }

        /// <summary>
        /// Yüzeyin kuruluğu 0..1: 1 = kuru bozkır / çıplak toprak (kahverengi), 0 = nemli yeşil.
        /// Belirgin sınırlı büyük yamalar halindedir; güneye bakan yamaçlar daha kurudur.
        /// Termik üretimini ve arazi rengini birlikte belirler.
        /// </summary>
        public static float Dryness(float x, float z)
        {
            float coverForest, coverDry;
            if (Cover(x, z, out coverForest, out coverDry)) return coverDry;
            float a = Mathf.PerlinNoise(x * 0.00075f + 3.3f, z * 0.00075f + 8.8f);
            float b = Mathf.PerlinNoise(x * 0.0026f + 61.7f, z * 0.0026f + 12.4f);
            float south = (Height(x, z + 40f) - Height(x, z - 40f)) / 80f;      // + = güneye bakan yamaç
            float v = 0.70f * a + 0.30f * b + 0.35f * Mathf.Clamp(south, -0.4f, 0.4f);
            return Step(0.36f, 0.46f, v);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            // Derlenmiş oyunda açılış yazısı önce belirir, ağır kurulum (arazi, doku, hava) onun arkasında
            // yapılır; böylece Unity ekranından sonra boş bekleme olmaz. Editörde kurulum hemen yapılır.
            if (Application.isEditor) Build();
            else CreditSplash.Begin(Build);
        }

        static void Build()
        {
            // Gölgelendiricilerin ortak değerleri: Atmosphere ilk karede güncelleyene kadar geçerli başlangıç.
            Shader.SetGlobalColor("_PgHaze", HazeColor);
            Shader.SetGlobalFloat("_PgSunLight", 1f);
            Shader.SetGlobalColor("_PgZenith", new Color(0.20f, 0.42f, 0.80f, 1f));
            Shader.SetGlobalVector("_PgSunDir", new Vector4(0.2f, 0.9f, -0.3f, 0f));
            PickVillages();
            BuildTerrain();
            // Harita dışının gerçek yükseklik verisi ve uydu görüntüsü daha önce indirildiyse hemen kullanılır;
            // yoksa etek şimdilik üretilmiş araziyle kurulur, veri gelince yeniden kurulur (SetFarDem).
            float[] far = SatelliteTiles.ReadFarDem();
            if (far != null) UseFarDem(far, SatelliteTiles.FarDemN);
            _farTex = SatelliteTiles.ReadFarTexture();
            // Gerçek yüzey örtüsü (uydu görüntüsünden): termik kaynakları buna göre seçilir. Görüntü henüz inmediyse
            // (ilk açılış) eski üretilmiş kuruluk / orman kuralları geçerlidir.
            _cover = SatelliteTiles.ReadLandCover(CoverN);
            ClassifyCover();
            if (GameObject.Find("MiniMap") == null) new GameObject("MiniMap").AddComponent<MiniMap>();
            BuildSkirt();
            BuildSea();
            // Kodla üretilen yüzey nesneleri (binalar, oteller, yollar, ağaçlar, kayalar, antenler, teleferik, kalkış
            // tesisi) kapalıdır: yüzeyde yalnızca uydu görüntüsü vardır, fotoğraftaki gerçek yerlerle çakışmazlar.
            if (SurfaceObjects)
            {
                BuildWater();
                BuildSettlements();
                BuildCableCar();
            }
            SatelliteTiles.Begin(_far == null, _farTex == null, !SatelliteLoaded);
            if (Atmosphere.Instance == null) new GameObject("Atmosphere").AddComponent<Atmosphere>();

            ParagliderWing wing = ParagliderWing.Instance;
            if (wing != null)
            {
                // Babadağ 1700 m pistinin önünden, vadiye / denize dönük başlar.
                Vector3 p = new Vector3(StartX, 0f, StartZ);
                p.y = Height(p.x, p.z) + StartHeightAboveGround;
                wing.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, StartHeadingDeg, 0f));
            }

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = 60000f;                 // açık deniz ufka kadar görünsün
                if (!VRBridge.Active) cam.nearClipPlane = 0.5f;                  // derinlik hassasiyeti (kamera kanada en çok 2 m yaklaşır)
                OrbitCamera orbit = cam.GetComponent<OrbitCamera>();
                if (orbit != null)
                {
                    if (wing != null) orbit.follow = wing.transform;
                    // Başlangıç görünümü: tam arkadan, hafif yukarıdan - uçuşa hazır.
                    orbit.yaw = DefaultCamYaw;
                    orbit.pitch = DefaultCamPitch;
                    orbit.distance = DefaultCamDistance;
                    orbit.target = DefaultCamTarget;
                }
            }
        }

        static void TuneSky()
        {
            Material sky = RenderSettings.skybox;
            if (sky != null)
            {
                Material m = new Material(sky);
                if (m.HasProperty("_AtmosphereThickness")) m.SetFloat("_AtmosphereThickness", 0.9f);
                if (m.HasProperty("_Exposure")) m.SetFloat("_Exposure", 1.15f);
                if (m.HasProperty("_SkyTint")) m.SetColor("_SkyTint", new Color(0.42f, 0.52f, 0.62f));
                if (m.HasProperty("_GroundColor")) m.SetColor("_GroundColor", new Color(0.50f, 0.56f, 0.52f));
                if (m.HasProperty("_SunSize")) m.SetFloat("_SunSize", 0.035f);
                RenderSettings.skybox = m;
            }
        }

        // ------------------------------------------------------------------ köyler ve antenler

        /// <summary>Ufuk pusunun rengi: açık gök mavisi (#B8D6EE).</summary>
        public static readonly Color HazeColor = new Color(0.722f, 0.839f, 0.933f, 1f);

        /// <summary>Uzaklaştıkça pus rengine solan yer gölgelendiricisi; yoksa ya da derlenmediyse null.</summary>
        static Shader HazeShader()
        {
            Shader sh = Resources.Load<Shader>("Paraglider/TerrainHaze");
            if (sh == null) sh = Shader.Find("ParaglidingSim/TerrainHaze");
            return sh != null && sh.isSupported ? sh : null;
        }

        static Material LitMaterial(Color c)
        {
            Shader hazeShader = HazeShader();
            if (hazeShader != null)
            {
                Material hm = new Material(hazeShader);
                hm.SetColor("_Color", c);
                return hm;
            }
            Material template = Resources.Load<Material>("Paraglider/WingCloth");
            Material m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            return m;
        }

        static void Quad(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
            t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        /// <summary>Tabanı yerde duran, yaw kadar dönmüş kutu (dört duvar + üst).</summary>
        static void Box(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t,
            Vector3 basePos, float hx, float height, float hz, float yawDeg)
        {
            Quaternion q = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 x = q * Vector3.right * hx, z = q * Vector3.forward * hz, up = Vector3.up * height;
            Vector3 p0 = basePos - x - z, p1 = basePos + x - z, p2 = basePos + x + z, p3 = basePos - x + z;
            Quad(v, t, p0, p1, p1 + up, p0 + up);
            Quad(v, t, p1, p2, p2 + up, p1 + up);
            Quad(v, t, p2, p3, p3 + up, p2 + up);
            Quad(v, t, p3, p0, p0 + up, p3 + up);
            Quad(v, t, p0 + up, p1 + up, p2 + up, p3 + up);
        }

        /// <summary>Beşik çatı: mahya x ekseni boyunca.</summary>
        static void Roof(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t,
            Vector3 eave, float hx, float rise, float hz, float yawDeg)
        {
            Quaternion q = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 x = q * Vector3.right * (hx + 0.5f), z = q * Vector3.forward * (hz + 0.5f), up = Vector3.up * rise;
            Vector3 p0 = eave - x - z, p1 = eave + x - z, p2 = eave + x + z, p3 = eave - x + z;
            Vector3 r0 = eave - x + up, r1 = eave + x + up;
            Quad(v, t, p0, p1, r1, r0);
            Quad(v, t, p2, p3, r0, r1);
            Quad(v, t, p1, p2, r1, r1);
            Quad(v, t, p3, p0, r0, r0);
        }

        static void Emit(string name, System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t, Color c, Transform parent)
        {
            if (v.Count == 0) return;
            Mesh m = new Mesh();
            m.name = name;
            m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = LitMaterial(c);
        }

        /// <summary>Arazi dokusundaki orman örtüsüyle aynı kural: 0..1 orman yoğunluğu.</summary>
        static float ForestAmount(float x, float z, float h, float slope, float northness)
        {
            float fo = Mathf.PerlinNoise(x * 0.0022f + 77f, z * 0.0022f + 41f)
                       + 0.35f * Mathf.PerlinNoise(x * 0.011f, z * 0.011f);
            float shade = Mathf.Clamp01(0.5f + 1.5f * northness);
            return Step(0.40f, 0.48f, fo + 0.18f * shade) * Step(0.03f, 0.10f, slope + 0.04f) * (1f - Step(1350f, 1650f, h));
        }

        /// <summary>Bir noktadaki orman yoğunluğu 0..1 (yükseklik ve eğimi kendisi hesaplar).</summary>
        public static float ForestAt(float x, float z)
        {
            float coverForest, coverDry;
            if (Cover(x, z, out coverForest, out coverDry)) return coverForest;
            float h = Height(x, z);
            float sx = (Height(x + 12f, z) - h) / 12f, sz = (Height(x, z + 12f) - h) / 12f;
            Vector3 n = new Vector3(-sx, 1f, -sz).normalized;
            return ForestAmount(x, z, h, Mathf.Sqrt(sx * sx + sz * sz), n.z);
        }

        /// <summary>Köy merkezleri (hava modeli köyleri sıcak, kuru yüzey olarak kullanır).</summary>
        public static readonly System.Collections.Generic.List<Vector3> VillageCentres = new System.Collections.Generic.List<Vector3>();

        /// <summary>Arazi dokusundaki kayalık bölgelerle aynı kural: 0..1.</summary>
        static float CragAmount(float x, float z, float slope)
        {
            float crag = Mathf.PerlinNoise(x * 0.0013f + 211f, z * 0.0013f + 87f);
            return Step(0.60f, 0.70f, crag) * Step(0.14f, 0.30f, slope);
        }

        /// <summary>Az köşeli yuvarlak kütle (ağaç tacı, kaya). jitter > 0 ise yüzey düzensizleşir.</summary>
        static void Blob(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t,
            Vector3 c, float rx, float ry, float rz, float jitter, System.Random rng)
        {
            const int lat = 3, lon = 6;
            int b0 = v.Count;
            for (int i = 0; i <= lat; i++)
            {
                float vv = Mathf.PI * i / lat;
                float y = Mathf.Cos(vv), rr = Mathf.Sin(vv);
                for (int j = 0; j < lon; j++)
                {
                    float u = 2f * Mathf.PI * j / lon;
                    float k = 1f + jitter * ((float)rng.NextDouble() - 0.5f) * 2f;
                    v.Add(c + new Vector3(rr * Mathf.Cos(u) * rx * k, y * ry * k, rr * Mathf.Sin(u) * rz * k));
                }
            }
            for (int i = 0; i < lat; i++)
            {
                for (int j = 0; j < lon; j++)
                {
                    int j1 = (j + 1) % lon;
                    int p0 = b0 + i * lon + j, p1 = b0 + i * lon + j1, q0 = p0 + lon, q1 = p1 + lon;
                    t.Add(p0); t.Add(p1); t.Add(q1);
                    t.Add(p0); t.Add(q1); t.Add(q0);
                }
            }
        }

        /// <summary>
        /// Geniş yapraklı ağaç tacı: tek top yerine üst üste binen üç-dört düzensiz kütle; gövdenin üstünde
        /// yana doğru taşan, tepesi yuvarlak, doğal görünümlü bir taç verir.
        /// </summary>
        static void Crown(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t,
            Vector3 basePos, float height, System.Random rng)
        {
            float r = height * 0.30f;
            Vector3 c = basePos + Vector3.up * height * 0.66f;
            Blob(v, t, c, r * 1.05f, r * 0.95f, r * 1.05f, 0.22f, rng);
            int extra = 2 + rng.Next(2);
            for (int i = 0; i < extra; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float d = r * Mathf.Lerp(0.45f, 0.8f, (float)rng.NextDouble());
                float rr = r * Mathf.Lerp(0.55f, 0.8f, (float)rng.NextDouble());
                Vector3 o = new Vector3(Mathf.Cos(a) * d, r * Mathf.Lerp(-0.25f, 0.45f, (float)rng.NextDouble()), Mathf.Sin(a) * d);
                Blob(v, t, c + o, rr, rr * 0.85f, rr, 0.25f, rng);
            }
        }

        /// <summary>Koni (iğne yapraklı ağaç katı).</summary>
        static void Cone(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t,
            Vector3 basePos, float radius, float height)
        {
            const int sides = 6;
            int b0 = v.Count;
            v.Add(basePos + Vector3.up * height);
            for (int j = 0; j < sides; j++)
            {
                float u = 2f * Mathf.PI * j / sides;
                v.Add(basePos + new Vector3(Mathf.Cos(u) * radius, 0f, Mathf.Sin(u) * radius));
            }
            for (int j = 0; j < sides; j++)
            {
                t.Add(b0); t.Add(b0 + 1 + (j + 1) % sides); t.Add(b0 + 1 + j);
            }
        }

        /// <summary>
        /// Araziye oturan yol şeridi. Düz çizgi değil, hafif kıvrımlıdır; 12 m adımlarla araziyi izler.
        /// maxGrade aşılırsa (çok dik) yol hiç çizilmez ve false döner.
        /// </summary>
        static bool RoadStrip(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t,
            Vector3 a, Vector3 b, float width, float bendAmp, float seed, float maxGrade)
        {
            float len = new Vector2(b.x - a.x, b.z - a.z).magnitude;
            if (len < 4f) return false;
            int steps = Mathf.Max(3, Mathf.CeilToInt(len / 12f));
            Vector3 side = new Vector3(-(b.z - a.z), 0f, b.x - a.x).normalized;
            Vector3[] centre = new Vector3[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                float f = k / (float)steps;
                float bend = Mathf.Sin(f * Mathf.PI) * bendAmp * (2f * Mathf.PerlinNoise(seed + f * 2.7f, seed * 0.37f) - 1f)
                             + Mathf.Sin(f * Mathf.PI) * bendAmp * 0.35f * Mathf.Sin(f * 9f + seed);
                float x = Mathf.Lerp(a.x, b.x, f) + side.x * bend, z = Mathf.Lerp(a.z, b.z, f) + side.z * bend;
                centre[k] = new Vector3(x, Height(x, z), z);
                if (k > 0)
                {
                    float run = new Vector2(centre[k].x - centre[k - 1].x, centre[k].z - centre[k - 1].z).magnitude;
                    if (Mathf.Abs(centre[k].y - centre[k - 1].y) > maxGrade * Mathf.Max(run, 1f)) return false;
                }
            }
            Vector3 pl = Vector3.zero, pr = Vector3.zero;
            for (int k = 0; k <= steps; k++)
            {
                Vector3 fwd = centre[Mathf.Min(k + 1, steps)] - centre[Mathf.Max(k - 1, 0)];
                Vector3 sd = new Vector3(-fwd.z, 0f, fwd.x).normalized * (width * 0.5f);
                Vector3 l = centre[k] - sd, r = centre[k] + sd;
                l.y = Mathf.Max(Height(l.x, l.z), centre[k].y - 0.3f) + 0.22f;
                r.y = Mathf.Max(Height(r.x, r.z), centre[k].y - 0.3f) + 0.22f;
                if (k > 0) Quad(v, t, pl, pr, r, l);
                pl = l; pr = r;
            }
            return true;
        }

        /// <summary>
        /// Yeryüzü ayrıntıları, gerçek ölçekte:
        ///  - Köyler: bir ana sokak ve birkaç ara sokak; evler sokak boyunca iki yana dizilir (tek ve iki
        ///    katlı, farklı duvar ve çatı renkleri, pencereler, bacalar), ortada minareli cami, kenarda ahırlar.
        ///  - Yollar: köyleri bağlayan dar, kıvrımlı, araziye oturan yollar; çok dik yerden geçmez.
        ///  - Ağaçlar: orman örtüsünün olduğu yerlerde sık, çayırda ve köy içinde seyrek; alçakta geniş
        ///    yapraklı (yuvarlak taçlı), yüksekte ve kuzey yamaçlarda iğne yapraklı (konik); boyları 4-24 m.
        ///  - Kayalar: kayalık bölgelerde ve dik yamaçlarda irili ufaklı (1-14 m) düzensiz bloklar.
        ///  - Antenler: en yüksek tepelerde kırmızı-beyaz verici direkleri.
        /// </summary>
        /// <summary>
        /// Köy yerlerini seçer: alçak ve düz, birbirinden en az 1 km uzak noktalar. Arazi dokusundan önce
        /// çalışır; doku köylerin çevresine tarlaları ve köy içine toprak zemini buna göre çizer.
        /// </summary>
        static void PickVillages()
        {
            // Gerçek yerleşimler (yaklaşık merkezler, enlem/boylamdan yerel koordinata çevrildi):
            // Ölüdeniz (Belcekız kumsalının ardındaki düzlük), Hisarönü ve Ovacık (yukarıdaki plato).
            VillageCentres.Clear();
            float[] xz = { -2310f, 900f, -1520f, 3667f, 179f, 4556f };
            for (int i = 0; i < xz.Length; i += 2)
                VillageCentres.Add(new Vector3(xz[i], Height(xz[i], xz[i + 1]), xz[i + 1]));
        }

        /// <summary>İki nokta arasında kare kesitli kiriş (halat, direk kolu, korkuluk).</summary>
        static void Beam(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t, Vector3 a, Vector3 b, float w)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            Vector3 side = Vector3.Cross(d, Mathf.Abs(d.normalized.y) > 0.95f ? Vector3.right : Vector3.up).normalized * w;
            Vector3 up = Vector3.Cross(side, d).normalized * w;
            Vector3 a0 = a - side - up, a1 = a + side - up, a2 = a + side + up, a3 = a - side + up;
            Vector3 b0 = b - side - up, b1 = b + side - up, b2 = b + side + up, b3 = b - side + up;
            Quad(v, t, a0, a1, b1, b0); Quad(v, t, a1, a2, b2, b1); Quad(v, t, a2, a3, b3, b2); Quad(v, t, a3, a0, b0, b3);
        }

        /// <summary>
        /// Teleferik iki bölümdür. Üst bölüm 1700 m pistinden sırtın en sivri hattı boyunca (312°; veride sırt
        /// belirginliğinin en yüksek olduğu yön) 1200 m ara istasyonuna iner. Alt bölüm ara istasyondan sola
        /// (288°) dönerek Ölüdeniz'in üstündeki alt istasyona (~255 m) iner.
        /// </summary>
        public static readonly Vector3 CableBase = new Vector3(-1400f, 0f, 1700f);
        public static readonly Vector3 CableMid = new Vector3(495f, 1200f, 1085f);

        /// <summary>Nokta teleferik hattına (ya da piste) margin metreden yakın mı? Antenler oraya konmaz.</summary>
        static bool NearCable(float x, float z, float margin)
        {
            Vector2 p = new Vector2(x, z);
            Vector2[] pts = { new Vector2(CableBase.x, CableBase.z), new Vector2(CableMid.x, CableMid.z), new Vector2(Takeoff1700.x, Takeoff1700.z) };
            for (int i = 0; i < 2; i++)
            {
                Vector2 d = pts[i + 1] - pts[i];
                float t = Mathf.Clamp01(Vector2.Dot(p - pts[i], d) / d.sqrMagnitude);
                if ((pts[i] + t * d - p).sqrMagnitude < margin * margin) return true;
            }
            return (pts[2] - p).sqrMagnitude < (margin + 250f) * (margin + 250f);
        }

        /// <summary>
        /// Babadağ teleferiği ve 1700 m tesisi. Direkler araziye göre yerleşir ve halatı yerden yüksekte
        /// tutar; halat direkler arasında hafifçe sarkar, üstünde aralıklı kabinler asılıdır. Üstte: istasyon
        /// binası, pusula güllü beton kalkış pisti, taş döşeli hazırlık alanı, ahşap restoran ve teras, üst
        /// pistlere çıkan telesiyej ve rüzgâr tulumu (kullanıcının fotoğraflarına göre). Ölçüler yaklaşıktır.
        /// </summary>
        static void BuildCableCar()
        {
            var steelV = new System.Collections.Generic.List<Vector3>(); var steelT = new System.Collections.Generic.List<int>();
            var cableV = new System.Collections.Generic.List<Vector3>(); var cableT = new System.Collections.Generic.List<int>();
            var cabinV = new System.Collections.Generic.List<Vector3>(); var cabinT = new System.Collections.Generic.List<int>();
            var glassV = new System.Collections.Generic.List<Vector3>(); var glassT = new System.Collections.Generic.List<int>();
            var wallV = new System.Collections.Generic.List<Vector3>(); var wallT = new System.Collections.Generic.List<int>();
            var roofV = new System.Collections.Generic.List<Vector3>(); var roofT = new System.Collections.Generic.List<int>();
            var deckV = new System.Collections.Generic.List<Vector3>(); var deckT = new System.Collections.Generic.List<int>();
            var turfV = new System.Collections.Generic.List<Vector3>(); var turfT = new System.Collections.Generic.List<int>();
            var redV = new System.Collections.Generic.List<Vector3>(); var redT = new System.Collections.Generic.List<int>();

            Vector3 lo = new Vector3(CableBase.x, Height(CableBase.x, CableBase.z), CableBase.z);
            Vector3 midFlat = new Vector3(CableMid.x, 0f, CableMid.z);
            // Bölüm yönleri (yatay): alt bölüm alt istasyondan ara istasyona, üst bölüm ara istasyondan piste.
            Vector3 d1 = new Vector3(midFlat.x - lo.x, 0f, midFlat.z - lo.z);
            float len1 = d1.magnitude;
            d1 /= len1;
            Vector3 d2 = new Vector3(Takeoff1700.x - midFlat.x, 0f, Takeoff1700.z - midFlat.z);
            float len2 = d2.magnitude - 95f;                   // üst istasyon pistin 95 m ilerisinde, sırtın burnunda
            d2 /= d2.magnitude;
            // Üst bölümün yönü hattın tepedeki yönüdür: istasyon, tesis ve kabinler buna göre döner.
            Vector3 dir = d2;
            Vector3 perp = new Vector3(dir.z, 0f, -dir.x);
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float len = len1 + len2;
            System.Func<float, Vector3> ground = dd =>
            {
                Vector3 q = dd <= len1 ? lo + d1 * dd : midFlat + d2 * (dd - len1);
                q.y = Height(q.x, q.z);
                return q;
            };

            // ---- Direkler: ~170 m aralıkla; ara istasyon iki bölümün birleştiği yerdedir ----
            int spans1 = Mathf.Max(2, Mathf.RoundToInt(len1 / 170f)), spans2 = Mathf.Max(2, Mathf.RoundToInt(len2 / 170f));
            int spans = spans1 + spans2, mid = spans1;
            float[] at = new float[spans + 1];
            for (int i = 0; i <= spans; i++)
                at[i] = i <= spans1 ? len1 * i / spans1 : len1 + len2 * (i - spans1) / spans2;
            Vector3[] top = new Vector3[spans + 1];
            for (int i = 0; i <= spans; i++)
                top[i] = ground(at[i]) + Vector3.up * (i == 0 || i == spans || i == mid ? 9f : 24f);
            // Halat arazinin bombesine sürtmesin: iki direğin ortasında yer halata 12 m'den yakınsa direkler yükselir.
            for (int pass = 0; pass < 4; pass++)
                for (int i = 0; i < spans; i++)
                {
                    Vector3 gm = ground(0.5f * (at[i] + at[i + 1]));
                    float need = gm.y + 12f - 0.5f * (top[i].y + top[i + 1].y);
                    if (need > 0f)
                    {
                        bool fixA = i == 0 || i == mid, fixB = i + 1 == spans || i + 1 == mid;
                        if (!fixA) top[i].y += fixB ? 2f * need : need;
                        if (!fixB) top[i + 1].y += fixA ? 2f * need : need;
                    }
                }
            for (int i = 1; i < spans; i++)
            {
                if (i == mid) continue;
                Vector3 g = ground(at[i]);
                float hgt = top[i].y - g.y;
                Vector3 pd = i < mid ? d1 : d2;
                Vector3 pp = new Vector3(pd.z, 0f, -pd.x);
                // Boru direk: aşağıda kalın, yukarı doğru incelen tek gövde; tepede halat kolu ve makara kirişleri.
                Vector3 midp = Vector3.Lerp(g, top[i], 0.5f);
                Beam(steelV, steelT, g - Vector3.up * 1.5f, midp, 0.62f);
                Beam(steelV, steelT, midp, top[i], 0.46f);
                Beam(steelV, steelT, top[i] - pp * 3.6f - pd * 2.6f, top[i] - pp * 3.6f + pd * 2.6f, 0.16f);
                Beam(steelV, steelT, top[i] + pp * 3.6f - pd * 2.6f, top[i] + pp * 3.6f + pd * 2.6f, 0.16f);
                Beam(steelV, steelT, top[i] - pp * 4.2f, top[i] + pp * 4.2f, 0.28f);
                if (hgt > 30f) Box(redV, redT, top[i] + Vector3.up * 0.4f, 0.5f, 0.5f, 0.5f, 0f);       // uyarı lambası
            }

            // ---- Halatlar (gidiş ve dönüş, 3,6 m arayla) ve kabinler ----
            float cabinAt = 60f;
            for (int i = 0; i < spans; i++)
            {
                const int seg = 8;
                Vector3 sd = i < mid ? d1 : d2;
                Vector3 sp = new Vector3(sd.z, 0f, -sd.x);
                float syaw = Mathf.Atan2(sd.x, sd.z) * Mathf.Rad2Deg;
                float spanLen = (top[i + 1] - top[i]).magnitude;
                float sag = 0.018f * spanLen;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 off = sp * (side * 3.6f);
                    Vector3 prev = top[i] + off;
                    for (int q = 1; q <= seg; q++)
                    {
                        float f = q / (float)seg;
                        Vector3 pt = Vector3.Lerp(top[i], top[i + 1], f) + off - Vector3.up * (sag * 4f * f * (1f - f));
                        Beam(cableV, cableT, prev, pt, 0.07f);
                        prev = pt;
                    }
                }
                // Kabinler: hat boyunca ~140 m arayla, bir çıkan bir inen.
                while (cabinAt < spanLen)
                {
                    float f = cabinAt / spanLen;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float ff = Mathf.Clamp01(f + (side > 0 ? 0f : 0.5f * 140f / spanLen));
                        Vector3 hang = Vector3.Lerp(top[i], top[i + 1], ff) + sp * (side * 3.6f) - Vector3.up * (sag * 4f * ff * (1f - ff));
                        Beam(steelV, steelT, hang, hang - Vector3.up * 2.4f, 0.06f);
                        Vector3 cab = hang - Vector3.up * 4.9f;
                        Box(cabinV, cabinT, cab, 1.15f, 2.5f, 1.25f, syaw);
                        Box(glassV, glassT, cab + Vector3.up * 0.75f, 1.19f, 1.45f, 1.29f, syaw);
                    }
                    cabinAt += 140f;
                }
                cabinAt -= spanLen;
            }

            // ---- İstasyonlar: beton gövde, camlı kuşak, eğik çatı; her biri hattın oradaki yönüne döner ----
            System.Action<Vector3, float, bool, Vector3> station = (g, scale, big, sdir) =>
            {
                float syaw = Mathf.Atan2(sdir.x, sdir.z) * Mathf.Rad2Deg;
                Vector3 sperp = new Vector3(sdir.z, 0f, -sdir.x);
                Vector3 bp = new Vector3(g.x, g.y - 1.2f, g.z);
                Box(wallV, wallT, bp, 9f * scale, 7.5f, 16f * scale, syaw);
                Box(glassV, glassT, bp + Vector3.up * 3.0f, 9.08f * scale, 2.6f, 16.08f * scale, syaw);
                Roof(roofV, roofT, bp + Vector3.up * 7.5f, 9f * scale, 2.2f, 16f * scale, syaw);
                if (big) Box(wallV, wallT, bp + sperp * (15f * scale), 5f, 4.5f, 9f, syaw);       // bilet / giriş binası
            };
            station(lo, 1.1f, true, d1);
            station(ground(at[mid]), 0.9f, false, (d1 + d2).normalized);
            Vector3 hi = ground(len);
            station(hi, 1.0f, false, d2);

            // Üst istasyon: fotoğraflardaki gibi koyu çatılı, kırmızı duvarlı.
            Box(redV, redT, new Vector3(hi.x, hi.y - 1.0f, hi.z), 9.12f, 2.6f, 16.12f, yaw);

            // ---- 1700 m kalkış alanı (fotoğraflara göre) ----
            // Pist tam denize bakar (PadHeadingDeg): açık renkli beton, eğimli geniş bir dikdörtgen; ortasında pusula gülü.
            // Arkasında (yokuş yukarı) taş döşeli hazırlık alanı, onun arkasında ahşap restoran ve teras.
            // Teleferik istasyonu pistin sağ ön çaprazında, sırtın burnundadır; arkadan telesiyej üst pistlere çıkar.
            var padV = new System.Collections.Generic.List<Vector3>(); var padT = new System.Collections.Generic.List<int>();
            var paveV = new System.Collections.Generic.List<Vector3>(); var paveT = new System.Collections.Generic.List<int>();
            var woodV = new System.Collections.Generic.List<Vector3>(); var woodT = new System.Collections.Generic.List<int>();
            var markV = new System.Collections.Generic.List<Vector3>(); var markT = new System.Collections.Generic.List<int>();
            const float padYaw = PadHeadingDeg, padHalfW = 34f, padLen = 64f, apron = 22f;
            Quaternion pq = Quaternion.Euler(0f, padYaw, 0f);
            Vector3 pf = pq * Vector3.forward, pr = pq * Vector3.right;
            Vector3 pc = new Vector3(Takeoff1700.x, 0f, Takeoff1700.z);
            float yTop = Height(pc.x, pc.z);
            Vector3 pbot = pc + pf * padLen;
            float padSlope = Mathf.Clamp((yTop - Height(pbot.x, pbot.z)) / padLen, 0.14f, 0.40f);
            // Pist düzgün bir eğik düzlemdir; arazi düzlemin üstüne çıkıyorsa pist araziyi izler (gömülmez).
            System.Func<float, float, float, Vector3> onPad = (u, w, lift) =>
            {
                Vector3 q = pc + pf * u + pr * w;
                float plane = yTop + 0.6f - padSlope * Mathf.Max(0f, u);
                q.y = Mathf.Max(plane, Mathf.Max(Height(q.x, q.z), MeshHeight(q.x, q.z)) + 0.3f) + lift;
                return q;
            };
            const int gw = 8, gl = 10;
            for (int ix = 0; ix < gw; ix++)
                for (int iz = 0; iz < gl; iz++)
                {
                    float w0 = Mathf.Lerp(-padHalfW, padHalfW, ix / (float)gw), w1 = Mathf.Lerp(-padHalfW, padHalfW, (ix + 1) / (float)gw);
                    float u0 = padLen * iz / gl, u1 = padLen * (iz + 1) / gl;
                    Quad(padV, padT, onPad(u0, w0, 0f), onPad(u1, w0, 0f), onPad(u1, w1, 0f), onPad(u0, w1, 0f));
                }
            for (int ix = 0; ix < gw; ix++)
                for (int iz = 0; iz < 3; iz++)
                {
                    float w0 = Mathf.Lerp(-padHalfW, padHalfW, ix / (float)gw), w1 = Mathf.Lerp(-padHalfW, padHalfW, (ix + 1) / (float)gw);
                    float u0 = -apron + apron * iz / 3f, u1 = -apron + apron * (iz + 1) / 3f;
                    Quad(paveV, paveT, onPad(u0, w0, 0f), onPad(u1, w0, 0f), onPad(u1, w1, 0f), onPad(u0, w1, 0f));
                }
            // Pusula gülü: iki halka, dört uzun ve dört kısa sivri uç (uzunların yarısı kırmızı).
            {
                float cu = padLen * 0.52f;
                System.Func<float, float, Vector3> rose = (a, b) => onPad(cu + a, b, 0.14f);
                const int ringSeg = 40;
                for (int i = 0; i < ringSeg; i++)
                {
                    float a0 = 2f * Mathf.PI * i / ringSeg, a1 = 2f * Mathf.PI * (i + 1) / ringSeg;
                    for (int rr = 0; rr < 2; rr++)
                    {
                        float r0 = rr == 0 ? 9.6f : 6.4f, r1 = rr == 0 ? 10.1f : 6.65f;
                        Quad(markV, markT, rose(Mathf.Cos(a0) * r0, Mathf.Sin(a0) * r0), rose(Mathf.Cos(a0) * r1, Mathf.Sin(a0) * r1),
                            rose(Mathf.Cos(a1) * r1, Mathf.Sin(a1) * r1), rose(Mathf.Cos(a1) * r0, Mathf.Sin(a1) * r0));
                    }
                }
                for (int i = 0; i < 8; i++)
                {
                    bool major = i % 2 == 0;
                    float ang = Mathf.PI * i / 4f, tip = major ? 11.6f : 6.2f, wid = major ? 1.5f : 1.0f;
                    Vector2 d2d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)), n2d = new Vector2(-d2d.y, d2d.x);
                    Vector3 c0 = rose(0f, 0f), tp = rose(d2d.x * tip, d2d.y * tip);
                    Vector2 sh = d2d * (tip * 0.16f);
                    Vector3 sl = rose(sh.x + n2d.x * wid, sh.y + n2d.y * wid), sr = rose(sh.x - n2d.x * wid, sh.y - n2d.y * wid);
                    // Her uç iki yarımdır: biri koyu, biri (uzun uçlarda) kırmızı.
                    Quad(markV, markT, c0, sl, tp, tp);
                    if (major) Quad(redV, redT, c0, tp, sr, sr); else Quad(markV, markT, c0, tp, sr, sr);
                }
            }
            // Restoran: pistin arkasında, boyunca uzanan ahşap yapı; önünde teras, kuzey ucunda iki katlı bölüm.
            {
                Vector3 rb = pc + pf * (-apron - 9f) + pr * (-6f);
                rb.y = Mathf.Max(Height(rb.x, rb.z), yTop) - 0.8f;
                Box(woodV, woodT, rb, 24f, 4.2f, 5.5f, padYaw);
                Box(glassV, glassT, rb + Vector3.up * 1.5f, 24.06f, 1.9f, 5.56f, padYaw);
                Box(roofV, roofT, rb + Vector3.up * 4.2f, 25.5f, 0.35f, 7f, padYaw);
                Box(deckV, deckT, rb + pf * 8.5f - Vector3.up * 0.3f, 24f, 1.3f, 3.2f, padYaw);                 // teras
                Vector3 tw = rb + pr * 33f;
                tw.y = Mathf.Max(Height(tw.x, tw.z), yTop) - 0.8f;
                Box(woodV, woodT, tw, 8f, 7.4f, 6.5f, padYaw);
                Box(glassV, glassT, tw + Vector3.up * 4.4f, 8.06f, 2.0f, 6.56f, padYaw);
                Roof(roofV, roofT, tw + Vector3.up * 7.4f, 8f, 1.6f, 6.5f, padYaw);
                // Terasın korkuluğu
                Vector3 r0 = rb + pf * 11.7f - pr * 24f + Vector3.up * 1.0f, r1 = rb + pf * 11.7f + pr * 24f + Vector3.up * 1.0f;
                Beam(steelV, steelT, r0 + Vector3.up * 1.1f, r1 + Vector3.up * 1.1f, 0.05f);
                for (int i = 0; i <= 8; i++)
                {
                    Vector3 post = Vector3.Lerp(r0, r1, i / 8f);
                    Beam(steelV, steelT, post, post + Vector3.up * 1.1f, 0.05f);
                }
            }
            // Telesiyej: pistin arkasından üst pistlere (zirve yönüne) çıkar; T direkler, iki halat, asılı koltuklar.
            {
                Vector3 cs = pc + pf * (-apron - 34f) + pr * (-30f);
                Vector3 toSummit = new Vector3(2730f - cs.x, 0f, -1080f - cs.z).normalized;
                Vector3 cperp = new Vector3(toSummit.z, 0f, -toSummit.x);
                const float liftLen = 620f, pylonGap = 62f;
                int np = Mathf.RoundToInt(liftLen / pylonGap);
                Vector3[] ct = new Vector3[np + 1];
                for (int i = 0; i <= np; i++)
                {
                    Vector3 g = cs + toSummit * (liftLen * i / np);
                    g.y = Height(g.x, g.z);
                    ct[i] = g + Vector3.up * 9f;
                    Beam(steelV, steelT, g - Vector3.up, ct[i], 0.28f);
                    Beam(steelV, steelT, ct[i] - cperp * 2.6f, ct[i] + cperp * 2.6f, 0.16f);
                }
                float chairAt = 8f;
                for (int i = 0; i < np; i++)
                {
                    float sl = (ct[i + 1] - ct[i]).magnitude;
                    for (int side = -1; side <= 1; side += 2)
                        Beam(cableV, cableT, ct[i] + cperp * (side * 2.2f), ct[i + 1] + cperp * (side * 2.2f), 0.04f);
                    while (chairAt < sl)
                    {
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Vector3 hp = Vector3.Lerp(ct[i], ct[i + 1], Mathf.Clamp01((chairAt + (side > 0 ? 0f : 11f)) / sl)) + cperp * (side * 2.2f);
                            Beam(steelV, steelT, hp, hp - Vector3.up * 2.6f, 0.035f);
                            Beam(steelV, steelT, hp - Vector3.up * 2.6f - toSummit * 0.0f - cperp * 0.75f, hp - Vector3.up * 2.6f + cperp * 0.75f, 0.10f);
                            Beam(steelV, steelT, hp - Vector3.up * 2.0f - cperp * 0.75f, hp - Vector3.up * 2.0f + cperp * 0.75f, 0.03f);
                        }
                        chairAt += 22f;
                    }
                    chairAt -= sl;
                }
                // Alt ve üst telesiyej durakları
                Vector3 s0 = cs; s0.y = Height(s0.x, s0.z) - 0.6f;
                Box(wallV, wallT, s0, 4f, 3.4f, 5f, Mathf.Atan2(toSummit.x, toSummit.z) * Mathf.Rad2Deg);
                Vector3 s1 = cs + toSummit * liftLen; s1.y = Height(s1.x, s1.z) - 0.6f;
                Box(wallV, wallT, s1, 4f, 3.4f, 5f, Mathf.Atan2(toSummit.x, toSummit.z) * Mathf.Rad2Deg);
            }
            // Rüzgâr tulumu: pistin kenarında direk ve kırmızı-beyaz tulum.
            {
                Vector3 sock = onPad(6f, -padHalfW - 5f, 0f);
                sock.y = Height(sock.x, sock.z);
                Beam(steelV, steelT, sock, sock + Vector3.up * 6.5f, 0.06f);
                Vector3 wdir = AirModel.WindDir;
                Beam(redV, redT, sock + Vector3.up * 6.3f, sock + Vector3.up * 6.1f + wdir * 1.6f, 0.22f);
                Beam(wallV, wallT, sock + Vector3.up * 6.1f + wdir * 1.6f, sock + Vector3.up * 5.8f + wdir * 3.0f, 0.15f);
            }

            GameObject root = new GameObject("CableCar");
            Emit("Steel", steelV, steelT, new Color(0.62f, 0.64f, 0.67f), root.transform);
            Emit("Cables", cableV, cableT, new Color(0.20f, 0.20f, 0.22f), root.transform);
            Emit("Cabins", cabinV, cabinT, new Color(0.10f, 0.36f, 0.78f), root.transform);
            Emit("Glass", glassV, glassT, new Color(0.16f, 0.24f, 0.32f), root.transform);
            Emit("StationWalls", wallV, wallT, new Color(0.84f, 0.83f, 0.80f), root.transform);
            Emit("StationRoofs", roofV, roofT, new Color(0.34f, 0.37f, 0.42f), root.transform);
            Emit("Terrace", deckV, deckT, new Color(0.62f, 0.52f, 0.40f), root.transform);
            Emit("TakeoffTurf", turfV, turfT, new Color(0.22f, 0.55f, 0.24f), root.transform);
            Emit("TakeoffPad", padV, padT, new Color(0.90f, 0.88f, 0.83f), root.transform);
            Emit("TakeoffApron", paveV, paveT, new Color(0.72f, 0.70f, 0.66f), root.transform);
            Emit("PadMarks", markV, markT, new Color(0.24f, 0.25f, 0.28f), root.transform);
            Emit("Wood", woodV, woodT, new Color(0.52f, 0.33f, 0.20f), root.transform);
            Emit("Red", redV, redT, new Color(0.88f, 0.12f, 0.08f), root.transform);
        }

        static void BuildSettlements()
        {
            System.Random rng = new System.Random(77123);
            var wallV = new System.Collections.Generic.List<Vector3>(); var wallT = new System.Collections.Generic.List<int>();
            var wall2V = new System.Collections.Generic.List<Vector3>(); var wall2T = new System.Collections.Generic.List<int>();
            var wall3V = new System.Collections.Generic.List<Vector3>(); var wall3T = new System.Collections.Generic.List<int>();
            var wall4V = new System.Collections.Generic.List<Vector3>(); var wall4T = new System.Collections.Generic.List<int>();
            var plinthV = new System.Collections.Generic.List<Vector3>(); var plinthT = new System.Collections.Generic.List<int>();
            var doorV = new System.Collections.Generic.List<Vector3>(); var doorT = new System.Collections.Generic.List<int>();
            var frameV = new System.Collections.Generic.List<Vector3>(); var frameT = new System.Collections.Generic.List<int>();
            var leaf3V = new System.Collections.Generic.List<Vector3>(); var leaf3T = new System.Collections.Generic.List<int>();
            var roofV = new System.Collections.Generic.List<Vector3>(); var roofT = new System.Collections.Generic.List<int>();
            var roof2V = new System.Collections.Generic.List<Vector3>(); var roof2T = new System.Collections.Generic.List<int>();
            var greyV = new System.Collections.Generic.List<Vector3>(); var greyT = new System.Collections.Generic.List<int>();
            var darkV = new System.Collections.Generic.List<Vector3>(); var darkT = new System.Collections.Generic.List<int>();
            var redV = new System.Collections.Generic.List<Vector3>(); var redT = new System.Collections.Generic.List<int>();
            var whiteV = new System.Collections.Generic.List<Vector3>(); var whiteT = new System.Collections.Generic.List<int>();
            var roadV = new System.Collections.Generic.List<Vector3>(); var roadT = new System.Collections.Generic.List<int>();
            var streetV = new System.Collections.Generic.List<Vector3>(); var streetT = new System.Collections.Generic.List<int>();
            var trunkV = new System.Collections.Generic.List<Vector3>(); var trunkT = new System.Collections.Generic.List<int>();
            var leafV = new System.Collections.Generic.List<Vector3>(); var leafT = new System.Collections.Generic.List<int>();
            var leaf2V = new System.Collections.Generic.List<Vector3>(); var leaf2T = new System.Collections.Generic.List<int>();
            var pineV = new System.Collections.Generic.List<Vector3>(); var pineT = new System.Collections.Generic.List<int>();
            var rockV = new System.Collections.Generic.List<Vector3>(); var rockT = new System.Collections.Generic.List<int>();
            var rock2V = new System.Collections.Generic.List<Vector3>(); var rock2T = new System.Collections.Generic.List<int>();
            float half = TerrainSize * 0.5f - 400f;

            // Köy merkezleri arazi dokusundan önce seçilir (PickVillages): doku köy çevresine tarla çizer.
            var centres = new System.Collections.Generic.List<Vector3>(VillageCentres);

            // ---- Köyler: sokaklar ve sokak boyunca evler ----
            for (int c = 0; c < centres.Count; c++)
            {
                float yaw = (float)rng.NextDouble() * 180f;
                Quaternion q = Quaternion.Euler(0f, yaw, 0f);
                Vector3 d = q * Vector3.forward, sd = q * Vector3.right;
                float mainHalf = 110f + (float)rng.NextDouble() * 150f;
                var streets = new System.Collections.Generic.List<Vector4>();   // ax, az, bx, bz
                var streetYaw = new System.Collections.Generic.List<float>();
                Vector3 cc = centres[c];
                streets.Add(new Vector4(cc.x - d.x * mainHalf, cc.z - d.z * mainHalf, cc.x + d.x * mainHalf, cc.z + d.z * mainHalf));
                streetYaw.Add(yaw);
                int cross = 2 + rng.Next(3);
                for (int k = 0; k < cross; k++)
                {
                    float o = Mathf.Lerp(-mainHalf * 0.8f, mainHalf * 0.8f, (k + 0.5f) / cross) + (float)(rng.NextDouble() * 30.0 - 15.0);
                    float l1 = 40f + (float)rng.NextDouble() * 90f, l2 = 40f + (float)rng.NextDouble() * 90f;
                    Vector3 m = cc + d * o;
                    streets.Add(new Vector4(m.x - sd.x * l1, m.z - sd.z * l1, m.x + sd.x * l2, m.z + sd.z * l2));
                    streetYaw.Add(yaw + 90f);
                }
                for (int si = 0; si < streets.Count; si++)
                {
                    Vector3 a = new Vector3(streets[si].x, 0f, streets[si].y), b = new Vector3(streets[si].z, 0f, streets[si].w);
                    RoadStrip(streetV, streetT, a, b, si == 0 ? 5.5f : 4f, 6f, c * 7.3f + si, 0.30f);
                    float len = (b - a).magnitude;
                    Vector3 dir = (b - a) / Mathf.Max(len, 1f);
                    Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
                    for (float u = 9f; u < len - 6f; u += 13f + (float)rng.NextDouble() * 10f)
                    {
                        for (int side = -1; side <= 1; side += 2)
                        {
                            if (rng.NextDouble() < 0.22) continue;
                            Vector3 pos = a + dir * u + perp * (side * (9f + (float)rng.NextDouble() * 5f));
                            float gy = Height(pos.x, pos.z);
                            if (Mathf.Abs(Height(pos.x + 8f, pos.z) - gy) > 1.8f || Mathf.Abs(Height(pos.x, pos.z + 8f) - gy) > 1.8f) continue;
                            pos.y = gy - 0.5f;
                            float hw = Mathf.Lerp(4.2f, 7.5f, (float)rng.NextDouble());
                            float hd = Mathf.Lerp(3.4f, 5.2f, (float)rng.NextDouble());
                            int storeys = rng.NextDouble() < 0.38 ? 2 : 1;
                            float ht = 0.5f + 2.9f * storeys;
                            float hyaw = streetYaw[si] + 90f + (float)(rng.NextDouble() * 10.0 - 5.0);
                            // Duvar: krem badana, taş, açık sarı ya da beyaz; altta koyu taş subasman.
                            int wallKind = rng.Next(100);
                            bool stone = wallKind >= 40 && wallKind < 62;
                            var wv = wallKind < 40 ? wallV : wallKind < 62 ? wall2V : wallKind < 80 ? wall3V : wall4V;
                            var wt = wallKind < 40 ? wallT : wallKind < 62 ? wall2T : wallKind < 80 ? wall3T : wall4T;
                            Box(wv, wt, pos, hw, ht, hd, hyaw);
                            Box(plinthV, plinthT, pos, hw + 0.07f, 0.5f + 0.55f, hd + 0.07f, hyaw);
                            // Bazı evlerde yana eklenmiş alçak bir bölüm (kiler / garaj).
                            if (rng.NextDouble() < 0.30)
                            {
                                Quaternion aq = Quaternion.Euler(0f, hyaw, 0f);
                                Vector3 ap = pos + aq * Vector3.right * (hw + 1.9f) * (rng.Next(2) == 0 ? 1f : -1f);
                                float ag = Height(ap.x, ap.z);
                                if (Mathf.Abs(ag - (pos.y + 0.5f)) < 1.2f)
                                {
                                    ap.y = ag - 0.5f;
                                    Box(wv, wt, ap, 2.0f, 2.9f, hd * 0.75f, hyaw);
                                    Roof(greyV, greyT, ap + Vector3.up * 2.9f, 2.0f, 0.5f, hd * 0.75f, hyaw);
                                }
                            }
                            bool darkRoof = rng.NextDouble() < 0.40;
                            float rise = Mathf.Lerp(1.5f, 2.6f, (float)rng.NextDouble());
                            Roof(darkRoof ? roof2V : roofV, darkRoof ? roof2T : roofT, pos + Vector3.up * ht, hw, rise, hd, hyaw);
                            // Pencereler: uzun cephelerde, her katta iki koyu dikdörtgen
                            Quaternion hq = Quaternion.Euler(0f, hyaw, 0f);
                            Vector3 hx = hq * Vector3.right, hz = hq * Vector3.forward;
                            for (int st = 0; st < storeys; st++)
                            {
                                float wy = 0.5f + 1.3f + 2.9f * st;
                                for (int f = -1; f <= 1; f += 2)
                                {
                                    for (int wn = -1; wn <= 1; wn += 2)
                                    {
                                        // Pencere: açık renk çerçeve, içinde koyu cam; ortada kayıt.
                                        Vector3 wc = pos + hz * (f * (hd + 0.05f)) + hx * (wn * hw * 0.45f) + Vector3.up * wy;
                                        Quad(frameV, frameT, wc - hx * 0.62f - Vector3.up * 0.72f, wc + hx * 0.62f - Vector3.up * 0.72f,
                                            wc + hx * 0.62f + Vector3.up * 0.72f, wc - hx * 0.62f + Vector3.up * 0.72f);
                                        Vector3 gc = wc + hz * (f * 0.03f);
                                        for (int pane = -1; pane <= 1; pane += 2)
                                        {
                                            Vector3 pc = gc + hx * (pane * 0.27f);
                                            Quad(darkV, darkT, pc - hx * 0.22f - Vector3.up * 0.60f, pc + hx * 0.22f - Vector3.up * 0.60f,
                                                pc + hx * 0.22f + Vector3.up * 0.60f, pc - hx * 0.22f + Vector3.up * 0.60f);
                                        }
                                    }
                                }
                            }
                            // Kapı: sokağa bakan cephede, çerçeveli ahşap kapı.
                            {
                                float front = side > 0 ? -1f : 1f;
                                Vector3 dc = pos + hz * (front * (hd + 0.05f)) + Vector3.up * (0.5f + 1.05f);
                                Quad(frameV, frameT, dc - hx * 0.62f - Vector3.up * 1.05f, dc + hx * 0.62f - Vector3.up * 1.05f,
                                    dc + hx * 0.62f + Vector3.up * 1.12f, dc - hx * 0.62f + Vector3.up * 1.12f);
                                Vector3 dd = dc + hz * (front * 0.03f);
                                Quad(doorV, doorT, dd - hx * 0.48f - Vector3.up * 1.05f, dd + hx * 0.48f - Vector3.up * 1.05f,
                                    dd + hx * 0.48f + Vector3.up * 1.0f, dd - hx * 0.48f + Vector3.up * 1.0f);
                            }
                            // Bahçe duvarı: evlerin bir kısmında parseli çeviren alçak taş duvar.
                            if (rng.NextDouble() < 0.40)
                            {
                                float gw = hw + 3.5f + (float)rng.NextDouble() * 3f, gd = hd + 4f + (float)rng.NextDouble() * 4f;
                                for (int e = 0; e < 4; e++)
                                {
                                    Vector3 off = e == 0 ? hz * gd : e == 1 ? -hz * gd : e == 2 ? hx * gw : -hx * gw;
                                    Vector3 wp = pos + off;
                                    float wg = Height(wp.x, wp.z);
                                    if (Mathf.Abs(wg - (pos.y + 0.5f)) > 1.5f) continue;
                                    wp.y = wg - 0.3f;
                                    if (e < 2) Box(plinthV, plinthT, wp, gw, 1.15f, 0.14f, hyaw);
                                    else Box(plinthV, plinthT, wp, 0.14f, 1.15f, gd, hyaw);
                                }
                            }
                            // Baca
                            if (rng.NextDouble() < 0.7)
                                Box(greyV, greyT, pos + hx * (hw * 0.5f) + Vector3.up * (ht + rise * 0.35f), 0.35f, rise * 0.9f, 0.35f, hyaw);
                            // Bahçe ağacı
                            if (rng.NextDouble() < 0.65)
                            {
                                Vector3 tp = pos - perp * (side * 0f) + perp * (side * (hd + 5f + (float)rng.NextDouble() * 5f)) + dir * (float)(rng.NextDouble() * 8.0 - 4.0);
                                tp.y = Height(tp.x, tp.z);
                                float th = Mathf.Lerp(4f, 10f, (float)rng.NextDouble());
                                Box(trunkV, trunkT, tp - Vector3.up * 0.3f, 0.22f, th * 0.45f, 0.22f, 0f);
                                int gk = rng.Next(3);
                                Crown(gk == 0 ? leafV : gk == 1 ? leaf2V : leaf3V, gk == 0 ? leafT : gk == 1 ? leaf2T : leaf3T, tp, th, rng);
                            }
                        }
                    }
                }
                // Cami: gövde, kubbe ve ince minare
                Vector3 mid = cc + sd * 16f + d * 6f;
                mid.y = Height(mid.x, mid.z) - 0.5f;
                Box(whiteV, whiteT, mid, 7f, 7f, 7f, yaw);
                Blob(greyV, greyT, mid + Vector3.up * 7.2f, 5.6f, 3.6f, 5.6f, 0f, rng);
                Vector3 mn = mid + sd * 9f + d * 6f;
                mn.y = Height(mn.x, mn.z) - 0.5f;
                Box(whiteV, whiteT, mn, 1.0f, 22f, 1.0f, yaw);
                Box(whiteV, whiteT, mn + Vector3.up * 16f, 1.6f, 0.7f, 1.6f, yaw);    // şerefe
                Cone(greyV, greyT, mn + Vector3.up * 22f, 1.2f, 5.5f);
                // Ahır / depo
                for (int k = 0; k < 2 + rng.Next(3); k++)
                {
                    float aa = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float x = cc.x + Mathf.Cos(aa) * (mainHalf + 45f), z = cc.z + Mathf.Sin(aa) * (mainHalf * 0.6f + 45f);
                    float gy = Height(x, z);
                    if (Mathf.Abs(Height(x + 14f, z) - gy) > 2.5f) continue;
                    Vector3 pp = new Vector3(x, gy - 0.5f, z);
                    float byaw = yaw + 90f * rng.Next(2);
                    Box(wall2V, wall2T, pp, 13f, 4.8f, 5.5f, byaw);
                    Roof(greyV, greyT, pp + Vector3.up * 4.8f, 13f, 1.5f, 5.5f, byaw);
                }
            }

            // ---- Tatil beldeleri: Ölüdeniz ve Hisarönü kalabalıktır (oteller, havuzlar, sık evler); Ovacık daha
            // seyrek. Binalar merkezin çevresindeki düzlüğe, denize ve dik yamaca taşmadan serpilir; aynı yere
            // iki bina gelmez. Oteller 3-5 katlı, düz çatılı, kat kat pencere şeritli; yanlarında havuz. ----
            var poolV = new System.Collections.Generic.List<Vector3>(); var poolT = new System.Collections.Generic.List<int>();
            var deckV = new System.Collections.Generic.List<Vector3>(); var deckT = new System.Collections.Generic.List<int>();
            {
                // merkez sırası PickVillages ile aynı: Ölüdeniz, Hisarönü, Ovacık
                float[] radX = { 520f, 620f, 480f }, radZ = { 980f, 520f, 420f };
                int[] hotels = { 85, 60, 14 }, homes = { 520, 420, 190 };
                var used = new System.Collections.Generic.HashSet<long>();
                for (int c = 0; c < centres.Count && c < 3; c++)
                {
                    Vector3 cc = centres[c];
                    int total = hotels[c] + homes[c];
                    int placedHotels = 0, placedHomes = 0;
                    for (int tries = 0; tries < total * 14 && placedHotels + placedHomes < total; tries++)
                    {
                        // Merkeze doğru yoğunlaşan dağılım.
                        float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                        float rr = Mathf.Pow((float)rng.NextDouble(), 0.7f);
                        float x = cc.x + Mathf.Cos(ang) * rr * radX[c], z = cc.z + Mathf.Sin(ang) * rr * radZ[c];
                        float gy = Height(x, z);
                        if (gy < 2.2f) continue;                                  // deniz / kumsal
                        float sl = Mathf.Max(Mathf.Abs(Height(x + 16f, z) - gy), Mathf.Abs(Height(x, z + 16f) - gy)) / 16f;
                        if (sl > 0.16f) continue;
                        bool hotel = placedHotels < hotels[c] && (placedHomes >= homes[c] || rng.NextDouble() < 0.22);
                        float cell = hotel ? 46f : 17f;
                        long key = ((long)Mathf.FloorToInt(x / 17f) << 32) ^ (uint)Mathf.FloorToInt(z / 17f);
                        if (used.Contains(key)) continue;
                        if (hotel)
                        {
                            // Otel 3x3 hücre kaplar: komşu hücreler de boş olmalı.
                            bool free = true;
                            int kx = Mathf.FloorToInt(x / 17f), kz = Mathf.FloorToInt(z / 17f);
                            for (int ax = -1; ax <= 1 && free; ax++)
                                for (int az = -1; az <= 1; az++)
                                    if (used.Contains(((long)(kx + ax) << 32) ^ (uint)(kz + az))) { free = false; break; }
                            if (!free) continue;
                            for (int ax = -1; ax <= 1; ax++)
                                for (int az = -1; az <= 1; az++) used.Add(((long)(kx + ax) << 32) ^ (uint)(kz + az));
                            float yaw = 90f * rng.Next(2) + (float)(rng.NextDouble() * 24.0 - 12.0);
                            int floors = 3 + rng.Next(3);
                            float hx = Mathf.Lerp(11f, 19f, (float)rng.NextDouble()), hz = Mathf.Lerp(5.5f, 8f, (float)rng.NextDouble());
                            Vector3 bp = new Vector3(x, gy - 0.6f, z);
                            bool white = rng.NextDouble() < 0.6;
                            Box(white ? wall4V : wallV, white ? wall4T : wallT, bp, hx, floors * 3.1f + 0.6f, hz, yaw);
                            // Kat kat pencere / balkon şeritleri: gövdeden bir karış taşan koyu bantlar.
                            for (int f = 0; f < floors; f++)
                                Box(darkV, darkT, bp + Vector3.up * (1.5f + f * 3.1f), hx + 0.07f, 1.25f, hz + 0.07f, yaw);
                            // Çatı çıkıntısı (asansör kulesi / su deposu)
                            Box(greyV, greyT, bp + Vector3.up * (floors * 3.1f + 0.6f), hx * 0.22f, 1.8f, hz * 0.45f, yaw);
                            // Havuz ve güneşlenme terası: binanın önünde.
                            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
                            Vector3 pc = bp + q * new Vector3(0f, 0f, hz + 11f);
                            pc.y = Height(pc.x, pc.z) + 0.25f;
                            if (pc.y > 2.4f)
                            {
                                Box(deckV, deckT, pc - Vector3.up * 0.9f, hx * 0.9f, 0.9f, 8.5f, yaw);
                                Box(poolV, poolT, pc - Vector3.up * 0.85f, hx * 0.55f, 0.92f, 4.2f, yaw);
                            }
                            placedHotels++;
                        }
                        else
                        {
                            used.Add(key);
                            float yaw = 90f * rng.Next(2) + (float)(rng.NextDouble() * 30.0 - 15.0);
                            int floors = 1 + rng.Next(2);
                            float hx = Mathf.Lerp(4.2f, 6.8f, (float)rng.NextDouble()), hz = Mathf.Lerp(3.4f, 5.2f, (float)rng.NextDouble());
                            Vector3 bp = new Vector3(x, gy - 0.5f, z);
                            int wk = rng.Next(3);
                            Box(wk == 0 ? wallV : wk == 1 ? wall4V : wall3V, wk == 0 ? wallT : wk == 1 ? wall4T : wall3T, bp, hx, floors * 2.9f + 0.5f, hz, yaw);
                            Box(darkV, darkT, bp + Vector3.up * 1.3f, hx + 0.05f, 1.0f, hz + 0.05f, yaw);
                            bool darkRoof = rng.NextDouble() < 0.3;
                            Roof(darkRoof ? roof2V : roofV, darkRoof ? roof2T : roofT, bp + Vector3.up * (floors * 2.9f + 0.5f), hx, 1.5f, hz, yaw);
                            placedHomes++;
                        }
                    }
                }
            }

            // ---- Köyler arası yollar: en yakın iki komşuya; çok dik güzergâh çizilmez ----
            for (int c = 0; c < centres.Count; c++)
            {
                int n1 = -1, n2 = -1;
                float d1 = float.MaxValue, d2 = float.MaxValue;
                for (int j = 0; j < centres.Count; j++)
                {
                    if (j == c) continue;
                    float dd = (centres[j] - centres[c]).sqrMagnitude;
                    if (dd < d1) { d2 = d1; n2 = n1; d1 = dd; n1 = j; }
                    else if (dd < d2) { d2 = dd; n2 = j; }
                }
                for (int pass = 0; pass < 2; pass++)
                {
                    int j = pass == 0 ? n1 : n2;
                    if (j < 0 || (pass == 1 && d2 > 2800f * 2800f)) continue;
                    if (j < c && pass == 0) continue;
                    if (CrossesWater(centres[c], centres[j], 340f)) continue;
                    // Önce kıvrımlı, olmazsa daha geniş kıvrımlı güzergâh denenir.
                    if (!RoadStrip(roadV, roadT, centres[c], centres[j], 4.2f, 120f, c * 3.1f + j, 0.20f))
                        RoadStrip(roadV, roadT, centres[c], centres[j], 4.2f, 320f, c * 5.7f + j * 2.3f, 0.26f);
                }
            }

            // ---- Ağaçlar ve kayalar ----
            int treeCount = 0, rockCount = 0;
            for (int i = 0; i < 130000 && (treeCount < 13000 || rockCount < 2600); i++)
            {
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * (half + 300f);
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * (half + 300f);
                float h = Height(x, z);
                float sx = (Height(x + 12f, z) - h) / 12f, sz = (Height(x, z + 12f) - h) / 12f;
                float slope = Mathf.Sqrt(sx * sx + sz * sz);
                Vector3 n = new Vector3(-sx, 1f, -sz).normalized;
                float forest = ForestAmount(x, z, h, slope, n.z);
                float crag = Mathf.Max(CragAmount(x, z, slope), Step(0.55f, 0.85f, slope));
                double roll = rng.NextDouble();
                // Su: içinde ağaç / kaya olmaz. Kıyının hemen üstünde nemli toprak: söğüt, kavak kuşağı.
                bool shoreTree = false;
                {
                    Lake lk; float rel;
                    if (LakeAt(x, z, out lk, out rel))
                    {
                        float above = h - lk.level;
                        if (rel < 1.02f && above < 0.6f) continue;
                        if (rel < 1.25f && above < 7f && slope < 0.35f) { forest = Mathf.Max(forest, 0.55f); shoreTree = true; }
                    }
                }
                if (h < 0.5f) continue;                      // deniz
                if (rockCount < 2600 && roll < 0.55 * crag + 0.004)
                {
                    // Kaya: düzensiz blok; çoğu küçük, birkaçı çok büyük.
                    float sz0 = Mathf.Lerp(0.8f, 5f, (float)rng.NextDouble());
                    if (rng.NextDouble() < 0.07) sz0 *= 2.8f;
                    Vector3 rp = new Vector3(x, h + sz0 * 0.15f, z);
                    bool light = rng.NextDouble() < 0.5;
                    Blob(light ? rockV : rock2V, light ? rockT : rock2T, rp,
                        sz0 * Mathf.Lerp(0.8f, 1.4f, (float)rng.NextDouble()), sz0 * Mathf.Lerp(0.5f, 0.9f, (float)rng.NextDouble()),
                        sz0 * Mathf.Lerp(0.8f, 1.4f, (float)rng.NextDouble()), 0.32f, rng);
                    rockCount++;
                    continue;
                }
                if (treeCount >= 13000 || slope > 0.75f || h > 1650f || h < 1.5f) continue;
                // Ormanda sık, çayırda tek tük.
                if (roll > 0.92 * forest + 0.012) continue;
                // Kızılçam: kıyıdan zirveye yakın yüksekliğe kadar hemen her yerde.
                bool conifer = h > 60f || n.z > 0.18f ? rng.NextDouble() < 0.85 : rng.NextDouble() < 0.45;
                if (shoreTree) conifer = false;
                float th = conifer ? Mathf.Lerp(7f, 24f, (float)rng.NextDouble()) : Mathf.Lerp(4f, 16f, (float)rng.NextDouble());
                if (rng.NextDouble() < 0.3) th *= 0.55f;                     // genç ağaçlar
                Vector3 tp = new Vector3(x, h - 0.3f, z);
                Box(trunkV, trunkT, tp, th * 0.022f + 0.08f, th * (conifer ? 0.22f : 0.48f), th * 0.022f + 0.08f, 0f);
                if (conifer)
                {
                    Cone(pineV, pineT, tp + Vector3.up * th * 0.16f, th * 0.20f, th * 0.50f);
                    Cone(pineV, pineT, tp + Vector3.up * th * 0.42f, th * 0.15f, th * 0.40f);
                    Cone(pineV, pineT, tp + Vector3.up * th * 0.66f, th * 0.09f, th * 0.36f);
                }
                else
                {
                    int lk = rng.Next(3);
                    Crown(lk == 0 ? leafV : lk == 1 ? leaf2V : leaf3V, lk == 0 ? leafT : lk == 1 ? leaf2T : leaf3T, tp, th, rng);
                }
                treeCount++;
            }

            // ---- Antenler: en yüksek, çevresinden sivrilen tepelerde kırmızı-beyaz kafes direk ----
            var peaks = new System.Collections.Generic.List<Vector4>();
            for (int i = 0; i < 500; i++)
            {
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * half;
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * half;
                float h = Height(x, z);
                float around = 0.25f * (Height(x + 150f, z) + Height(x - 150f, z) + Height(x, z + 150f) + Height(x, z - 150f));
                peaks.Add(new Vector4(x, h, z, h + 6f * (h - around)));
            }
            peaks.Sort((p1, p2) => p2.w.CompareTo(p1.w));
            var masts = new System.Collections.Generic.List<Vector4>();
            for (int i = 0; i < peaks.Count && masts.Count < 7; i++)
            {
                bool ok = !NearCable(peaks[i].x, peaks[i].z, 350f);        // teleferik hattı ve pist çevresi boş kalır
                for (int j = 0; ok && j < masts.Count; j++)
                    if ((masts[j].x - peaks[i].x) * (masts[j].x - peaks[i].x) + (masts[j].z - peaks[i].z) * (masts[j].z - peaks[i].z) < 1500f * 1500f) { ok = false; break; }
                if (ok) masts.Add(peaks[i]);
            }
            for (int i = 0; i < masts.Count; i++)
            {
                Vector3 pm = new Vector3(masts[i].x, masts[i].y - 0.5f, masts[i].z);
                float tall = Mathf.Lerp(45f, 85f, (float)rng.NextDouble());
                const int bands = 7;
                for (int k = 0; k < bands; k++)
                {
                    float w = Mathf.Lerp(1.5f, 0.6f, k / (float)(bands - 1));
                    Vector3 bp = pm + Vector3.up * (tall * k / bands);
                    if (k % 2 == 0) Box(redV, redT, bp, w, tall / bands, w, 0f);
                    else Box(whiteV, whiteT, bp, w, tall / bands, w, 0f);
                }
                Box(greyV, greyT, pm + new Vector3(6f, 0f, 2f), 3.5f, 3f, 2.5f, 20f);
                Box(greyV, greyT, pm + Vector3.up * (tall * 0.72f), 2.6f, 0.8f, 2.6f, 45f);
            }

            GameObject root = new GameObject("Settlements");
            Emit("Walls", wallV, wallT, new Color(0.92f, 0.88f, 0.80f), root.transform);
            Emit("WallsStone", wall2V, wall2T, new Color(0.72f, 0.66f, 0.56f), root.transform);
            Emit("WallsYellow", wall3V, wall3T, new Color(0.93f, 0.84f, 0.60f), root.transform);
            Emit("WallsWhite", wall4V, wall4T, new Color(0.96f, 0.96f, 0.94f), root.transform);
            Emit("Plinth", plinthV, plinthT, new Color(0.50f, 0.47f, 0.43f), root.transform);
            Emit("Doors", doorV, doorT, new Color(0.36f, 0.22f, 0.12f), root.transform);
            Emit("Frames", frameV, frameT, new Color(0.93f, 0.92f, 0.88f), root.transform);
            Emit("Roofs", roofV, roofT, new Color(0.70f, 0.30f, 0.18f), root.transform);
            Emit("RoofsDark", roof2V, roof2T, new Color(0.46f, 0.22f, 0.16f), root.transform);
            Emit("Grey", greyV, greyT, new Color(0.55f, 0.56f, 0.58f), root.transform);
            Emit("Windows", darkV, darkT, new Color(0.12f, 0.14f, 0.18f), root.transform);
            Emit("MastRed", redV, redT, new Color(0.86f, 0.10f, 0.08f), root.transform);
            Emit("White", whiteV, whiteT, new Color(0.95f, 0.95f, 0.93f), root.transform);
            Emit("Pools", poolV, poolT, new Color(0.20f, 0.74f, 0.86f), root.transform);
            Emit("PoolDecks", deckV, deckT, new Color(0.86f, 0.82f, 0.74f), root.transform);
            Emit("Roads", roadV, roadT, new Color(0.60f, 0.54f, 0.44f), root.transform);
            Emit("Streets", streetV, streetT, new Color(0.42f, 0.41f, 0.40f), root.transform);
            Emit("Trunks", trunkV, trunkT, new Color(0.32f, 0.23f, 0.16f), root.transform);
            Emit("Leaves", leafV, leafT, new Color(0.20f, 0.38f, 0.14f), root.transform);
            Emit("LeavesLight", leaf2V, leaf2T, new Color(0.36f, 0.50f, 0.18f), root.transform);
            Emit("LeavesOlive", leaf3V, leaf3T, new Color(0.30f, 0.40f, 0.20f), root.transform);
            Emit("Pines", pineV, pineT, new Color(0.11f, 0.26f, 0.15f), root.transform);
            Emit("Rocks", rockV, rockT, new Color(0.58f, 0.55f, 0.50f), root.transform);
            Emit("RocksDark", rock2V, rock2T, new Color(0.42f, 0.39f, 0.36f), root.transform);
        }

        /// <summary>
        /// Arazi eteği: harita kenarından dışarı, ufka kadar uzanan üretilmiş arazi (batıda kısa bir kıyı,
        /// öbür yanlarda tepeler ve dağlar). Yükseklikleri Height verir (harita dışı kuralı); kendi dokusu vardır.
        /// </summary>
        static void BuildSkirt()
        {
            GameObject terrain = GameObject.Find("Terrain");
            if (terrain == null) return;
            const int rings = SkirtRings;
            int loop = SkirtPerSide * 4;
            float half = TerrainSize * 0.5f;
            Vector3[] v = new Vector3[loop * (rings + 1)];
            Vector2[] uv = new Vector2[v.Length];
            for (int i = 0; i < loop; i++)
            {
                float ex, ez;
                SkirtEdge(i, out ex, out ez);
                for (int r = 0; r <= rings; r++)
                {
                    float sc = SkirtScale(r);
                    float x = ex * half * sc, z = ez * half * sc;
                    v[r * loop + i] = new Vector3(x, r == 0 ? Mathf.Max(Height(ex * half, ez * half), MeshHeight(ex * half * 0.9999f, ez * half * 0.9999f)) : Height(x, z), z);
                    uv[r * loop + i] = new Vector2((x + FarHalf) / (2f * FarHalf), (z + FarHalf) / (2f * FarHalf));
                }
            }
            // Bütün köşeleri su altında olan kareler çizilmez: deniz saydam değildir, dip zaten görünmez; çizilirse
            // uzakta deniz yüzeyiyle karışır. (Dış deniz ağı aynı noktaları kullanır ve tersini eler.)
            var trl = new System.Collections.Generic.List<int>(loop * rings * 6);
            for (int r = 0; r < rings; r++)
                for (int i = 0; i < loop; i++)
                {
                    int a = r * loop + i, b = r * loop + (i + 1) % loop, c = a + loop, d = b + loop;
                    if (v[a].y < -9f && v[b].y < -9f && v[c].y < -9f && v[d].y < -9f) continue;   // deniz sığlıkta saydam: 9 m'den sığ dip çizilir
                    trl.Add(a); trl.Add(c); trl.Add(b); trl.Add(b); trl.Add(c); trl.Add(d);
                }
            Mesh m = new Mesh();
            m.name = "TerrainSkirt";
            m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.vertices = v;
            m.uv = uv;
            m.triangles = trl.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            GameObject go = new GameObject("TerrainSkirt");
            go.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Üretilmiş etek dokusu (uzak uydu görüntüsü gelene kadar): orman ve açıklık yamaları.
            if (_skirtTex == null)
            {
                const int ts = 256;
                Color32[] pix = new Color32[ts * ts];
                Color forest = new Color(0.20f, 0.28f, 0.17f), meadow = new Color(0.45f, 0.47f, 0.29f), dry = new Color(0.63f, 0.59f, 0.38f);
                for (int y = 0; y < ts; y++)
                    for (int x = 0; x < ts; x++)
                    {
                        float fx = x / (float)ts, fy = y / (float)ts;
                        float a = Mathf.PerlinNoise(fx * 5f + 3.1f, fy * 5f + 8.7f) + 0.4f * Mathf.PerlinNoise(fx * 17f + 1f, fy * 17f + 2f);
                        float b = Mathf.PerlinNoise(fx * 9f + 41f, fy * 9f + 13f);
                        Color c = Color.Lerp(forest, meadow, Step(0.62f, 0.78f, a));
                        c = Color.Lerp(c, dry, 0.7f * Step(0.60f, 0.72f, b) * Step(0.62f, 0.78f, a));
                        c *= 0.88f + 0.24f * Mathf.PerlinNoise(fx * 40f, fy * 40f);
                        c.a = 1f;
                        pix[y * ts + x] = c;
                    }
                _skirtTex = new Texture2D(ts, ts, TextureFormat.RGBA32, true);
                _skirtTex.name = "SkirtColour";
                _skirtTex.wrapMode = TextureWrapMode.Mirror;
                _skirtTex.anisoLevel = 8;
                _skirtTex.SetPixels32(pix);
                _skirtTex.Apply(true);
            }
            if (_skirtMat == null && TerrainMats != null && TerrainMats.Length > 0) _skirtMat = new Material(TerrainMats[0]);
            ApplySkirtTexture();
            mr.sharedMaterial = _skirtMat;
        }

        /// <summary>
        /// Arazi: yükseklik haritasından (30 m ızgara) kurulur ve TerrainChunks x TerrainChunks parçaya bölünür. Her
        /// parçanın kendi malzemesi ve kendi uydu dokusu vardır (tek dokuya sığmayacak çözünürlük için). Normaller
        /// ızgaradan hesaplanır, böylece parça sınırında ışık dikişi olmaz. Uydu dokuları daha önce indirildiyse
        /// önbellekten okunur; yoksa kodla üretilen doku takılır ve SatelliteTiles arka planda indirir.
        /// </summary>
        static void BuildTerrain()
        {
            int n = Grid + 1;
            float half = TerrainSize * 0.5f;
            float step = TerrainSize / Grid;
            _gridH = null;
            float[] gh = new float[n * n];
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                    gh[iz * n + ix] = Height(-half + ix * step, -half + iz * step);
            _gridH = gh;

            int chunks = TerrainChunks, per = Grid / chunks, m = per + 1;
            Material template = Resources.Load<Material>("Paraglider/WingCloth");
            Shader hazeShader = HazeShader();
            Texture2D[] sat = SatelliteTiles.LoadChunks();
            Texture2D gen = sat == null ? BuildTexture() : null;
            SatelliteLoaded = sat != null;
            TerrainMats = new Material[chunks * chunks];
            GameObject root = new GameObject("Terrain");
            for (int cz = 0; cz < chunks; cz++)
                for (int cx = 0; cx < chunks; cx++)
                {
                    Vector3[] verts = new Vector3[m * m];
                    Vector3[] norms = new Vector3[m * m];
                    Vector2[] uv = new Vector2[m * m];
                    for (int jz = 0; jz < m; jz++)
                        for (int jx = 0; jx < m; jx++)
                        {
                            int ix = cx * per + jx, iz = cz * per + jz;
                            verts[jz * m + jx] = new Vector3(-half + ix * step, gh[iz * n + ix], -half + iz * step);
                            uv[jz * m + jx] = new Vector2(jx / (float)per, jz / (float)per);
                            int xa = Mathf.Max(ix - 1, 0), xb = Mathf.Min(ix + 1, Grid);
                            int za = Mathf.Max(iz - 1, 0), zb = Mathf.Min(iz + 1, Grid);
                            float sx = (gh[iz * n + xb] - gh[iz * n + xa]) / ((xb - xa) * step);
                            float sz = (gh[zb * n + ix] - gh[za * n + ix]) / ((zb - za) * step);
                            norms[jz * m + jx] = new Vector3(-sx, 1f, -sz).normalized;
                        }
                    int[] tris = new int[per * per * 6];
                    int k = 0;
                    for (int jz = 0; jz < per; jz++)
                        for (int jx = 0; jx < per; jx++)
                        {
                            int a = jz * m + jx, b = a + 1, c = a + m, d = c + 1;
                            // Deniz kıyıya yakın sığlıkta saydamdır (uydu fotoğrafındaki gerçek su görünür, ~6 m derinlikte
                            // tam örter): bu yüzden yalnızca bütün köşeleri 9 m'den derin olan kareler çizilmez.
                            if (verts[a].y < -9f && verts[b].y < -9f && verts[c].y < -9f && verts[d].y < -9f) continue;
                            tris[k++] = a; tris[k++] = c; tris[k++] = b;
                            tris[k++] = b; tris[k++] = c; tris[k++] = d;
                        }
                    if (k < tris.Length) System.Array.Resize(ref tris, k);
                    Mesh mesh = new Mesh();
                    mesh.name = "TerrainChunk";
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    mesh.vertices = verts;
                    mesh.normals = norms;
                    mesh.uv = uv;
                    mesh.triangles = tris;
                    mesh.RecalculateBounds();

                    GameObject go = new GameObject("TerrainChunk");
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    MeshRenderer mr = go.AddComponent<MeshRenderer>();
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                    Material mat;
                    if (hazeShader != null) mat = new Material(hazeShader);
                    else if (template != null) mat = new Material(template);
                    else mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    int ci = cz * chunks + cx;
                    // Fotoğrafın kendi ayrıntısı vardır: yakın gürültü yalnızca hafif bir doku katar.
                    if (sat != null) SetTerrainTexture(mat, sat[ci], Vector2.one, Vector2.zero, SatelliteTiles.DetailNoise);
                    else SetTerrainTexture(mat, gen, new Vector2(1f / chunks, 1f / chunks), new Vector2(cx / (float)chunks, cz / (float)chunks), 1f);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                    if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0f);
                    if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 2f);
                    mr.sharedMaterial = mat;
                    TerrainMats[ci] = mat;
                }
        }

        /// <summary>
        /// Arazi rengi: vadide tarla parselleri, yamaçlarda kuru çayır, kuzey yamaçlarda orman, dik yerlerde
        /// kaya, yüksekte taşlık ve gölgede kalan en yüksek yerlerde kar lekeleri. Öğle sonrası güneşine göre
        /// yamaç gölgesi dokuya işlenir (kabartma uzaktan da okunur).
        /// </summary>
        static Texture2D BuildTexture()
        {
            int size = TextureSize;
            float half = TerrainSize * 0.5f;
            float px = TerrainSize / size;
            Color32[] pix = new Color32[size * size];
            Color meadow = new Color(0.46f, 0.54f, 0.22f);       // zeytin yeşili çayır
            Color meadowDry = new Color(0.66f, 0.62f, 0.32f);    // kuru bozkır: toprak sarısı
            Color steppe = new Color(0.74f, 0.68f, 0.38f);       // sararmış altın rengi ot
            Color ravine = new Color(0.50f, 0.43f, 0.36f);       // su yarıklarındaki çıplak, kahverengimsi kaya
            Color alpine = new Color(0.68f, 0.56f, 0.30f);       // yüksek çayır: toprak sarısı
            Color earth = new Color(0.70f, 0.40f, 0.27f);        // çıplak toprak
            Color forest = new Color(0.12f, 0.25f, 0.10f);
            Color fieldA = new Color(0.72f, 0.66f, 0.42f);
            Color fieldB = new Color(0.42f, 0.58f, 0.24f);
            Color fieldC = new Color(0.76f, 0.47f, 0.33f);       // nadas: açık kahverengi
            Color fieldPlowed = new Color(0.62f, 0.33f, 0.22f);  // sürülmüş toprak: koyu kahverengi
            Color fieldD = new Color(0.80f, 0.76f, 0.58f);
            Color rock = new Color(0.52f, 0.47f, 0.41f);
            Color scree = new Color(0.63f, 0.61f, 0.57f);
            Color snow = new Color(0.93f, 0.95f, 0.98f);
            float sinEl;
            Vector3 sun = AirModel.SunDirection(14.5f, out sinEl);
            // Her satır öbürlerinden bağımsızdır: satırlar işlemci çekirdeklerine dağıtılır (açılış süresinin
            // büyük kısmı bu dokudur). Paralel çalışma olmazsa sırayla hesaplanır.
            System.Action<int> row = iy =>
            {
                for (int ix = 0; ix < size; ix++)
                {
                    float x = -half + (ix + 0.5f) * px;
                    float z = -half + (iy + 0.5f) * px;
                    float gully;
                    float h = HeightAndGully(x, z, out gully);
                    float sx = (Height(x + 14f, z) - h) / 14f;
                    float sz = (Height(x, z + 14f) - h) / 14f;
                    float slope = Mathf.Sqrt(sx * sx + sz * sz);
                    Vector3 n = new Vector3(-sx, 1f, -sz).normalized;

                    float dry = Dryness(x, z);
                    // Kuru alanlar kahverengi-sarı tonlarda kendi içinde değişir; yeşille sınırı belirgindir.
                    float tone = Mathf.PerlinNoise(x * 0.004f + 19f, z * 0.004f + 55f);
                    Color c = Color.Lerp(meadow, Color.Lerp(meadowDry, steppe, tone), dry);
                    // Yükseldikçe ot seyrelir.
                    c = Color.Lerp(c, alpine, 0.8f * Step(1250f, 1700f, h));
                    // Çıplak toprak lekeleri: kuru alanlarda otun seyreldiği kahverengi yamalar.
                    float bare = Mathf.PerlinNoise(x * 0.0065f + 141f, z * 0.0065f + 63f);
                    c = Color.Lerp(c, earth, Step(0.52f, 0.70f, bare) * (0.35f + 0.55f * dry));

                    // En yakın köye uzaklık: köyün çevresi (≈900 m) ekilidir, köyün içi basılmış topraktır.
                    float villageDist = 1e9f;
                    for (int vi = 0; vi < VillageCentres.Count; vi++)
                    {
                        float vdx = VillageCentres[vi].x - x, vdz = VillageCentres[vi].z - z;
                        float vd = vdx * vdx + vdz * vdz;
                        if (vd < villageDist) villageDist = vd;
                    }
                    villageDist = Mathf.Sqrt(villageDist);
                    float nearVillage = Step(950f, 380f, villageDist);

                    // Tarla parselleri: düz ve hafif eğimli alçak arazide, keskin sınırlı yamalar. Sürülmüş
                    // koyu kahverengi toprak, açık kahverengi nadas, hasat sonrası sarı anız ve yeşil ekin.
                    if (slope < 0.20f && h < 430f && h > 2f)
                    {
                        float cell = 170f;
                        float jx = Mathf.Floor((x + z * 0.22f) / cell);
                        float jz = Mathf.Floor((z - x * 0.22f) / (cell * 0.62f));
                        float r = Mathf.PerlinNoise(jx * 0.731f + 11.1f, jz * 0.547f + 4.2f);
                        float r2 = Mathf.PerlinNoise(jx * 1.931f + 71.3f, jz * 1.377f + 23.9f);
                        float mask = Mathf.PerlinNoise(x * 0.0009f + 31f, z * 0.0009f + 17f) + 0.45f * nearVillage;
                        // Parsel sınırı: hücre kenarına yakın ince koyu çizgi (tarla yolu / sınır).
                        float fx = Mathf.Abs(Mathf.Repeat((x + z * 0.22f) / cell, 1f) - 0.5f);
                        float fz = Mathf.Abs(Mathf.Repeat((z - x * 0.22f) / (cell * 0.62f), 1f) - 0.5f);
                        float border = Mathf.Max(fx, fz) > 0.47f ? 0.82f : 1f;
                        Color f = r < 0.26f ? fieldPlowed : (r < 0.46f ? fieldC : (r < 0.62f ? fieldA : (r < 0.80f ? fieldD : fieldB)));
                        f *= 0.90f + 0.20f * r2;
                        float amount = Step(0.20f, 0.13f, slope) * Step(0.30f, 0.38f, mask) * Step(430f, 370f, h);
                        c = Color.Lerp(c, f * border, 0.92f * amount);
                        // Çit sıraları: bazı parsel sınırları boyunca koyu yeşil ağaç / çalı şeridi.
                        if (Mathf.Max(fx, fz) > 0.455f && Mathf.PerlinNoise(jx * 3.1f + 9f, jz * 2.7f + 4f) > 0.42f)
                            c = Color.Lerp(c, forest, 0.75f * amount);
                    }

                    // Köy içi: basılmış toprak, avlular; kenara doğru tarlalara karışır.
                    {
                        float yard = Step(620f, 200f, villageDist) * (0.55f + 0.3f * Mathf.PerlinNoise(x * 0.02f + 3f, z * 0.02f + 8f));
                        c = Color.Lerp(c, new Color(0.60f, 0.52f, 0.40f), yard);
                    }

                    // Orman: orta yükseklikte, daha çok gölgeli (kuzeye bakan) yamaçlarda, kümeler halinde.
                    float fo = Mathf.PerlinNoise(x * 0.0022f + 77f, z * 0.0022f + 41f)
                               + 0.35f * Mathf.PerlinNoise(x * 0.011f, z * 0.011f);
                    float shade = Mathf.Clamp01(0.5f + 1.5f * n.z);             // +z = kuzeye bakan
                    float forestAmount = Step(0.40f, 0.48f, fo + 0.18f * shade)
                                         * Step(0.03f, 0.10f, slope + 0.04f)
                                         * (1f - Step(1350f, 1650f, h));
                    c = Color.Lerp(c, forest, forestAmount);

                    // Su kıyısı: çevresi nemli ve yeşildir, suyun hemen üstünde açık renkli kum / çakıl şeridi,
                    // su altında koyu dip. Setin (insan eliyle kaldırılmış zemin) üstü taş dolgudur.
                    {
                        Lake lk; float rel;
                        if (LakeAt(x, z, out lk, out rel))
                        {
                            float above = h - lk.level;
                            float moist = Step(1.55f, 1.0f, rel) * Step(16f, 1.5f, above) * Step(0.45f, 0.25f, slope);
                            c = Color.Lerp(c, new Color(0.30f, 0.46f, 0.18f), 0.60f * moist * (1f - forestAmount));
                            if (rel < 1.06f)
                            {
                                float sandTone = 0.9f + 0.2f * Mathf.PerlinNoise(x * 0.03f + 4f, z * 0.03f + 2f);
                                c = Color.Lerp(c, new Color(0.74f, 0.69f, 0.55f) * sandTone, Step(2.8f, 0.4f, above));
                                c = Color.Lerp(c, new Color(0.20f, 0.26f, 0.22f), Step(0f, -2.5f, above));
                            }
                            float raised = h - RawHeight(x, z);
                            if (raised > 1.2f)
                                c = Color.Lerp(c, lk.dam ? new Color(0.60f, 0.59f, 0.56f) : new Color(0.50f, 0.46f, 0.34f),
                                    Step(1.2f, 4f, raised) * (lk.dam ? 0.9f : 0.5f));
                        }
                    }

                    // Dik yamaçlarda kaya, yüksekte taşlık
                    c = Color.Lerp(c, rock, Step(0.52f, 0.80f, slope));
                    // Kayalık bölgeler: belirli alanlarda, orta eğimde bile yüzeye çıkan bloklu kaya.
                    float crag = Mathf.PerlinNoise(x * 0.0013f + 211f, z * 0.0013f + 87f);
                    float block = Mathf.PerlinNoise(x * 0.035f + 5f, z * 0.035f + 9f);
                    float cragAmount = Step(0.60f, 0.70f, crag) * Step(0.14f, 0.30f, slope) * Step(0.35f, 0.55f, block);
                    c = Color.Lerp(c, rock * (0.80f + 0.45f * block), cragAmount);
                    // Su yarıkları: otun tutunamadığı gri oluklar, sırtlar arasında aşağı iner.
                    float strata = 0.85f + 0.30f * Mathf.PerlinNoise(x * 0.030f + 7f, z * 0.004f + 3f);
                    c = Color.Lerp(c, ravine * strata, Step(0.35f, 0.75f, gully) * 0.65f);
                    // Babadağ'ın üst bölümü çıplak, açık gri kireçtaşıdır.
                    c = Color.Lerp(c, scree, 0.85f * Step(1450f, 1750f, h) * Step(0.10f, 0.40f, slope + 0.15f));
                    // En yüksek, gölgeli yerlerde kar lekeleri
                    float sn = Mathf.PerlinNoise(x * 0.006f + 91f, z * 0.006f + 13f);
                    // Yazın Babadağ'da kar yoktur.
                    c = Color.Lerp(c, snow, 0f * sn);
                    // Kıyı: kumsal (denizden birkaç metre yükseğe kadar açık renkli kum) ve su altında dip.
                    c = Color.Lerp(c, new Color(0.86f, 0.80f, 0.62f), Step(4.0f, 1.2f, h) * Step(0.35f, 0.15f, slope));
                    if (h < 0f) c = Color.Lerp(new Color(0.70f, 0.74f, 0.60f), new Color(0.10f, 0.22f, 0.34f), Step(0f, -20f, h));

                    float grain = 0.90f + 0.20f * Mathf.PerlinNoise(x * 0.05f, z * 0.05f);
                    float light = 0.72f + 0.42f * Mathf.Clamp01(Vector3.Dot(n, sun));
                    c *= grain * light;
                    c.r = Mathf.Clamp01(c.r); c.g = Mathf.Clamp01(c.g); c.b = Mathf.Clamp01(c.b);
                    c.a = 1f;
                    pix[iy * size + ix] = c;
                }
            };
            try
            {
                System.Threading.Tasks.Parallel.For(0, size, row);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Arazi dokusu paralel hesaplanamadı, sırayla hesaplanıyor: " + e.Message);
                for (int iy = 0; iy < size; iy++) row(iy);
            }
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.name = "TerrainColour";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.anisoLevel = 8;
            tex.SetPixels32(pix);
            tex.Apply(true);
            return tex;
        }
    }
}
