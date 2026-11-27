using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace ParaglidingSim
{
    /// <summary>
    /// Gerçek dünya verisini oyun çalışırken bir harita istemcisi gibi indirir ve araziye takar:
    ///   1) harita dışının (merkezden +-52 km) gerçek yükseklikleri: AWS "Terrain Tiles" (terrarium PNG, zoom 11),
    ///   2) harita dışının uydu görüntüsü: Esri World Imagery, zoom 12 (~31 m/piksel), tek doku,
    ///   3) haritanın (12 x 12 km) uydu görüntüsü: Esri World Imagery, zoom 17 (~0,96 m/piksel, 2500 karo);
    ///      arazi 4 x 4 parçadır (3 km), her parçanın kendi 4096 dokusu vardır. Pist ve iniş alanını içeren
    ///      parçalar zoom 18 (~0,48 m/piksel) ve 8192 doku ile iner. Karolar çift doğrusal ara değerle yerleştirilir.
    /// Hepsi yükseklik haritasıyla aynı izdüşümle (Tools/dem_game.py) haritanın metre ızgarasına yerleştirilir.
    ///
    /// İndirilen karolar ve hazırlanan veriler kullanıcının bilgisayarında, Application.persistentDataPath altındaki
    /// "Satellite" klasöründe saklanır (depoya girmez; Esri karoların yeniden dağıtılmasına izin vermez). Sonraki
    /// açılışlarda internet gerekmez. İnternet yoksa üretilmiş doku / arazi kalır, indirme sonraki açılışta kaldığı
    /// yerden sürer. Ekranın sol altında ilerleme, sonra kaynak yazısı görünür.
    /// </summary>
    public class SatelliteTiles : MonoBehaviour
    {
        public const int MapZoom = 17, DetailZoom = 18, FarZoom = 12, DemZoom = 11;
        /// <summary>Uydu dokusu takılıyken arazi gölgelendiricisinin yakın ayrıntı gürültüsü (0-1).</summary>
        public const float DetailNoise = 0.3f;
        // Alçaktan uçulan yerler: bu noktaları içeren arazi parçaları bir kademe keskin (zoom 18, ~0,48 m/piksel) iner.
        // 1700 m kalkış pisti ve Ölüdeniz iniş alanı (yerel x, z).
        static readonly Vector2[] DetailSpots = { new Vector2(1775f, -92f), new Vector2(-2310f, 900f) };
        /// <summary>Uzak yükseklik ızgarasının kenarındaki örnek sayısı (+-52 km için 100 m aralık).</summary>
        public const int FarDemN = 1041;
        public const int FarTexSize = 4096;
        const string EsriUrl = "https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{0}/{1}/{2}";
        const string DemUrl = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{0}/{1}/{2}.png";
        const int MaxParallel = 8;
        // Harita merkezi ve metre / derece oranları (SimEnvironment ve Tools/dem_game.py ile aynı).
        const double Lat0 = 36.540, Lon0 = 29.150, MLat = 111132.0;

        class Job
        {
            public string url, file;
            public int tries;
            public UnityWebRequest req;
        }

        bool _needFarDem, _needFarTex, _needMap;
        string _status = "";
        float _statusUntil = -1f;
        bool _attribution;
        GUIStyle _style;
        int _dlFailed, _missing;
        bool _dlAborted;

        // ------------------------------------------------------------------ dosyalar

        static bool StrongMachine()
        {
            return SystemInfo.maxTextureSize >= 8192 && SystemInfo.systemMemorySize >= 12000;
        }

        /// <summary>Parça bir ayrıntı noktasını (pist, iniş alanı) içeriyor mu?</summary>
        static bool IsDetailChunk(int index)
        {
            int chunks = SimEnvironment.TerrainChunks;
            float span = SimEnvironment.TerrainSize / chunks, half = SimEnvironment.TerrainSize * 0.5f;
            int cx = index % chunks, cz = index / chunks;
            for (int i = 0; i < DetailSpots.Length; i++)
            {
                int sx = Mathf.Clamp((int)((DetailSpots[i].x + half) / span), 0, chunks - 1);
                int sz = Mathf.Clamp((int)((DetailSpots[i].y + half) / span), 0, chunks - 1);
                if (sx == cx && sz == cz) return true;
            }
            return false;
        }

        // ---- Yüzey ayrıntısı ayarı (panelden): 0 = normal (harita zoom 17, yalnız pist ve iniş alanı zoom 18),
        // 1 = en yüksek (bütün harita zoom 18, ~0,37 m/piksel doku). Zoom 18 kaynağın (Esri, bu bölgede ~0,5 m)
        // gerçek çözünürlüğüdür; daha ötesi yalnızca büyütülmüş aynı görüntü olur. Ayar açılışta bir kez okunur
        // (önbellek dosya adları buna bağlıdır); değişiklik sonraki açılışta geçerli olur.
        const string QualityKey = "PgSurfaceQuality";
        static int _quality = -1;
        /// <summary>Bu oturumda geçerli olan yüzey ayrıntısı.</summary>
        public static int Quality
        {
            get
            {
                if (_quality < 0) _quality = Mathf.Clamp(PlayerPrefs.GetInt(QualityKey, 0), 0, 1);
                return _quality;
            }
        }
        /// <summary>Sonraki açılışta geçerli olacak yüzey ayrıntısı (panel bunu değiştirir).</summary>
        public static int NextQuality
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(QualityKey, 0), 0, 1); }
            set
            {
                int q = Quality;    // bu oturumun değeri önce sabitlensin
                PlayerPrefs.SetInt(QualityKey, Mathf.Clamp(value, 0, 1));
                PlayerPrefs.Save();
            }
        }

        static bool SharpChunk(int index)
        {
            return Quality >= 1 || IsDetailChunk(index);
        }

        static int ChunkZoom(int index)
        {
            return SharpChunk(index) ? DetailZoom : MapZoom;
        }

        /// <summary>
        /// Parçanın doku kenarı. Parça 3 km'dir: olağan parça 4096 (~0,73 m/piksel), ayrıntı parçası 8192
        /// (~0,37 m/piksel); zayıf makinede ikisi de yarıya iner.
        /// </summary>
        static int ChunkSize(int index)
        {
            int size = SharpChunk(index) ? 8192 : 4096;
            if (StrongMachine()) return size;
            // Orta sınıf (Quest 2 / 3, 6-8 GB): bütün parçalar 4096 (~0,73 m/piksel). Eskiden yarıya iniyordu
            // (olağan parça 2048, ~1,5 m/piksel) ve kullanıcı gözlükte görüntüyü düşük kaliteli buldu.
            if (SystemInfo.maxTextureSize >= 4096 && SystemInfo.systemMemorySize >= 5000) return Mathf.Min(size, 4096);
            return size / 2;
        }

        static string Root()
        {
            return Path.Combine(Application.persistentDataPath, "Satellite");
        }

        static string EsriTilePath(int zoom, int x, int y)
        {
            return Path.Combine(Path.Combine(Path.Combine(Path.Combine(Root(), "esri"), zoom.ToString()), y.ToString()), x + ".jpg");
        }

        static string DemTilePath(int zoom, int x, int y)
        {
            return Path.Combine(Path.Combine(Path.Combine(Path.Combine(Root(), "dem"), zoom.ToString()), x.ToString()), y + ".png");
        }

        static string ChunkPath(int index)
        {
            return Path.Combine(Root(), "Map" + SimEnvironment.TerrainChunks + "_z" + ChunkZoom(index) + "_" + ChunkSize(index) + "_c" + index + "_hq.dxt");
        }

        static string FarTexPath()
        {
            return Path.Combine(Root(), "Far_z" + FarZoom + "_" + FarTexSize + ".jpg");
        }

        static string FarDemPath()
        {
            return Path.Combine(Root(), "FarDem_z" + DemZoom + "_" + FarDemN + ".f32");
        }

        static byte[] ReadQuiet(string path)
        {
            try { return File.Exists(path) ? File.ReadAllBytes(path) : null; }
            catch (System.Exception) { return null; }
        }

        static void WriteQuiet(string path, byte[] data)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, data);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Yazılamadı: " + path + " (" + e.Message + ")");
            }
        }

        // ------------------------------------------------------------------ önbellekten okuma

        /// <summary>Haritanın uydu dokuları (parça başına bir tane); biri bile eksik ya da bozuksa null.</summary>
        public static Texture2D[] LoadChunks()
        {
            int count = SimEnvironment.TerrainChunks * SimEnvironment.TerrainChunks;
            Texture2D[] list = new Texture2D[count];
            for (int i = 0; i < count; i++)
            {
                int size = ChunkSize(i);
                byte[] raw = ReadQuiet(ChunkPath(i));
                Texture2D tex = null;
                if (raw != null && raw.Length > 1024)
                {
                    try
                    {
                        // Sıkıştırma biçimi platforma göre değişir (PC: DXT1, Quest: ETC2 / ASTC); yanındaki .fmt
                        // dosyasında yazar. Dosya yoksa eski (DXT1) önbellektir.
                        TextureFormat fmt = TextureFormat.DXT1;
                        byte[] fmtRaw = ReadQuiet(ChunkPath(i) + ".fmt");
                        int fmtInt;
                        if (fmtRaw != null && int.TryParse(System.Text.Encoding.ASCII.GetString(fmtRaw), out fmtInt)) fmt = (TextureFormat)fmtInt;
                        tex = new Texture2D(size, size, fmt, true);
                        tex.LoadRawTextureData(raw);
                        tex.Apply(false, true);
                        Setup(tex, "TerrainSatellite" + i);
                    }
                    catch (System.Exception e)
                    {
                        Debug.LogWarning("Uydu dokusu okunamadı: " + e.Message);
                        if (tex != null) Destroy(tex);
                        tex = null;
                    }
                }
                if (tex == null)
                {
                    for (int k = 0; k < i; k++) if (list[k] != null) Destroy(list[k]);
                    return null;
                }
                list[i] = tex;
            }
            return list;
        }

        /// <summary>Harita dışının yükseklik ızgarası (FarDemN x FarDemN, metre); yoksa null.</summary>
        public static float[] ReadFarDem()
        {
            byte[] raw = ReadQuiet(FarDemPath());
            int n = FarDemN * FarDemN;
            if (raw == null || raw.Length != n * 4) return null;
            float[] grid = new float[n];
            System.Buffer.BlockCopy(raw, 0, grid, 0, raw.Length);
            return grid;
        }

        /// <summary>Harita dışının uydu görüntüsü; yoksa null.</summary>
        public static Texture2D ReadFarTexture()
        {
            byte[] raw = ReadQuiet(FarTexPath());
            if (raw == null || raw.Length < 1024) return null;
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGB24, true);
            if (!ImageConversion.LoadImage(tex, raw, true) || tex.width < 256)
            {
                Destroy(tex);
                return null;
            }
            Setup(tex, "FarSatellite");
            return tex;
        }

        /// <summary>
        /// Haritanın (12 x 12 km) n x n renk ızgarası: daha önce indirilmiş zoom 12 uydu karolarından okunur
        /// (satır 0 = güney). Termik kaynaklarının yüzey örtüsü için. Karolar yoksa null.
        /// </summary>
        public static Color32[] ReadLandCover(int n)
        {
            double half = SimEnvironment.TerrainSize * 0.5, st = SimEnvironment.TerrainSize / (double)n;
            Color32[] grid = new Color32[n * n];
            Dictionary<long, Color32[]> tiles = new Dictionary<long, Color32[]>();
            Texture2D tile = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            bool ok = true;
            for (int j = 0; j < n && ok; j++)
            {
                double gy = WorldY(-half + (j + 0.5) * st, FarZoom);
                int ty = (int)System.Math.Floor(gy / 256.0);
                for (int i = 0; i < n; i++)
                {
                    double gx = WorldX(-half + (i + 0.5) * st, FarZoom);
                    int tx = (int)System.Math.Floor(gx / 256.0);
                    long key = ((long)tx << 24) | (long)ty;
                    Color32[] src;
                    if (!tiles.TryGetValue(key, out src))
                    {
                        byte[] data = ReadQuiet(EsriTilePath(FarZoom, tx, ty));
                        if (data == null || !ImageConversion.LoadImage(tile, data, false) || tile.width != 256 || tile.height != 256)
                        {
                            ok = false;
                            break;
                        }
                        src = tile.GetPixels32();
                        tiles[key] = src;
                    }
                    int sx = Mathf.Clamp((int)(gx - tx * 256.0), 0, 255);
                    int sy = Mathf.Clamp((int)(gy - ty * 256.0), 0, 255);
                    grid[j * n + i] = src[(255 - sy) * 256 + sx];
                }
            }
            Destroy(tile);
            return ok ? grid : null;
        }

        static void Setup(Texture2D tex, string name)
        {
            tex.name = name;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 16;
        }

        // ------------------------------------------------------------------ başlatma

        /// <summary>Arazi kurulunca çağrılır; eksik olanlar arka planda indirilir.</summary>
        public static void Begin(bool needFarDem, bool needFarTexture, bool needMap)
        {
            GameObject go = new GameObject("SatelliteTiles");
            SatelliteTiles s = go.AddComponent<SatelliteTiles>();
            s._needFarDem = needFarDem;
            s._needFarTex = needFarTexture;
            s._needMap = needMap;
            s._attribution = !needMap || !needFarTexture;
            if (needFarDem || needFarTexture || needMap) s.StartCoroutine(s.Run());
        }

        IEnumerator Run()
        {
            yield return null;
            if (_needFarDem) yield return StartCoroutine(BuildFarDem());
            if (_needFarTex && !_dlAborted) yield return StartCoroutine(BuildFarTexture());
            if (_needMap && !_dlAborted) yield return StartCoroutine(BuildMap());
            if (_dlAborted)
            {
                _status = "Gerçek arazi verisi indirilemedi (internet yok); üretilmiş doku kullanılıyor.";
                _statusUntil = Time.realtimeSinceStartup + 12f;
            }
            else if (_statusUntil < 0f) _status = "";
        }

        // ------------------------------------------------------------------ izdüşüm

        static double MLon()
        {
            return 111320.0 * System.Math.Cos(Lat0 * System.Math.PI / 180.0);
        }

        /// <summary>Yerel x (doğu, m) -> o yakınlaştırmadaki dünya piksel x'i.</summary>
        static double WorldX(double xm, int zoom)
        {
            return (Lon0 + xm / MLon() + 180.0) / 360.0 * 256.0 * System.Math.Pow(2.0, zoom);
        }

        /// <summary>Yerel z (kuzey, m) -> dünya piksel y'si (kuzeyden güneye artar).</summary>
        static double WorldY(double zm, int zoom)
        {
            double t = System.Math.Tan((Lat0 + zm / MLat) * System.Math.PI / 180.0);
            return (1.0 - System.Math.Log(t + System.Math.Sqrt(t * t + 1.0)) / System.Math.PI) * 0.5 * 256.0 * System.Math.Pow(2.0, zoom);
        }

        /// <summary>Kare bir bölgeyi (güneybatı köşesi x0, z0; kenar span) kaplayan karoların indirme listesi.</summary>
        static List<Job> Jobs(double x0, double z0, double span, int zoom, bool dem)
        {
            int tx0 = (int)System.Math.Floor(WorldX(x0, zoom) / 256.0), tx1 = (int)System.Math.Floor(WorldX(x0 + span, zoom) / 256.0);
            int ty0 = (int)System.Math.Floor(WorldY(z0 + span, zoom) / 256.0), ty1 = (int)System.Math.Floor(WorldY(z0, zoom) / 256.0);
            List<Job> jobs = new List<Job>();
            for (int ty = ty0; ty <= ty1; ty++)
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    Job job = new Job();
                    job.url = dem ? string.Format(DemUrl, zoom, tx, ty) : string.Format(EsriUrl, zoom, ty, tx);
                    job.file = dem ? DemTilePath(zoom, tx, ty) : EsriTilePath(zoom, tx, ty);
                    jobs.Add(job);
                }
            return jobs;
        }

        // ------------------------------------------------------------------ indirme

        static bool LooksLikeImage(byte[] d)
        {
            if (d == null || d.Length < 200) return false;
            return (d[0] == 0xFF && d[1] == 0xD8) || (d[0] == 0x89 && d[1] == 0x50);
        }

        /// <summary>Listedeki eksik karoları diske indirir. Sonuç: _dlFailed, _dlAborted.</summary>
        IEnumerator Download(List<Job> jobs, string label)
        {
            _dlFailed = 0;
            Queue<Job> queue = new Queue<Job>();
            int have = 0, got = 0, total = jobs.Count;
            for (int i = 0; i < jobs.Count; i++)
            {
                if (File.Exists(jobs[i].file)) have++;
                else queue.Enqueue(jobs[i]);
            }
            List<Job> active = new List<Job>();
            while (queue.Count > 0 || active.Count > 0)
            {
                while (active.Count < MaxParallel && queue.Count > 0)
                {
                    Job job = queue.Dequeue();
                    job.req = UnityWebRequest.Get(job.url);
                    job.req.timeout = 25;
                    job.req.SendWebRequest();
                    active.Add(job);
                }
                for (int a = active.Count - 1; a >= 0; a--)
                {
                    Job job = active[a];
                    if (!job.req.isDone) continue;
                    byte[] data = job.req.result == UnityWebRequest.Result.Success ? job.req.downloadHandler.data : null;
                    job.req.Dispose();
                    job.req = null;
                    active.RemoveAt(a);
                    if (LooksLikeImage(data)) { WriteQuiet(job.file, data); got++; }
                    else if (job.tries < 2) { job.tries++; queue.Enqueue(job); }
                    else _dlFailed++;
                }
                // Hiçbir karo gelmeden art arda hata: internet yok. Beklemeden vazgeç.
                if (got == 0 && _dlFailed >= 8)
                {
                    _dlAborted = true;
                    for (int a = 0; a < active.Count; a++)
                        if (active[a].req != null) { active[a].req.Abort(); active[a].req.Dispose(); active[a].req = null; }
                    active.Clear();
                    queue.Clear();
                }
                _status = label + ": " + (have + got) + " / " + total;
                yield return null;
            }
        }

        // ------------------------------------------------------------------ yerleştirme

        /// <summary>
        /// Diskteki karoları kare bir örnek ızgarasına yerleştirir (en yakın komşu). Örnek (i, j) yerel
        /// (firstX + i·stepM, firstZ + j·stepM) noktasıdır; j = 0 güney kenarıdır. rgb doluysa renk (3 bayt / örnek),
        /// heights doluysa terrarium yüksekliği (m) yazılır. Okunamayan karo sayısı _missing'e eklenir.
        /// </summary>
        IEnumerator Compose(double firstX, double firstZ, double stepM, int size, int zoom, bool dem,
            byte[] rgb, float[] heights, string label)
        {
            double[] gx = new double[size], gy = new double[size];
            for (int i = 0; i < size; i++)
            {
                gx[i] = WorldX(firstX + i * stepM, zoom);
                gy[i] = WorldY(firstZ + i * stepM, zoom);
            }
            int tx0 = (int)System.Math.Floor(gx[0] / 256.0), tx1 = (int)System.Math.Floor(gx[size - 1] / 256.0);
            int ty0 = (int)System.Math.Floor(gy[size - 1] / 256.0), ty1 = (int)System.Math.Floor(gy[0] / 256.0);
            int nx = tx1 - tx0 + 1, ny = ty1 - ty0 + 1;
            int[] colFirst = new int[nx], colLast = new int[nx], rowFirst = new int[ny], rowLast = new int[ny];
            for (int k = 0; k < nx; k++) { colFirst[k] = size; colLast[k] = -1; }
            for (int k = 0; k < ny; k++) { rowFirst[k] = size; rowLast[k] = -1; }
            for (int i = 0; i < size; i++)
            {
                int cxi = Mathf.Clamp((int)System.Math.Floor(gx[i] / 256.0) - tx0, 0, nx - 1);
                if (i < colFirst[cxi]) colFirst[cxi] = i;
                if (i > colLast[cxi]) colLast[cxi] = i;
                int cyi = Mathf.Clamp((int)System.Math.Floor(gy[i] / 256.0) - ty0, 0, ny - 1);
                if (i < rowFirst[cyi]) rowFirst[cyi] = i;
                if (i > rowLast[cyi]) rowLast[cyi] = i;
            }

            Texture2D tile = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            int count = 0, total = nx * ny;
            for (int cy = 0; cy < ny; cy++)
                for (int cx = 0; cx < nx; cx++)
                {
                    int tx = tx0 + cx, ty = ty0 + cy;
                    byte[] data = ReadQuiet(dem ? DemTilePath(zoom, tx, ty) : EsriTilePath(zoom, tx, ty));
                    if (data != null && ImageConversion.LoadImage(tile, data, false) && tile.width >= 64)
                    {
                        Color32[] src = tile.GetPixels32();
                        int w = tile.width, h = tile.height;
                        for (int j = rowFirst[cy]; j <= rowLast[cy]; j++)
                        {
                            // Karo içinde yukarıdan aşağı 0..1; Unity dokusunda satır 0 alttadır.
                            int dstRow = j * size;
                            if (heights != null)
                            {
                                int sy = Mathf.Clamp((int)((gy[j] / 256.0 - ty) * h), 0, h - 1);
                                int srcRow = (h - 1 - sy) * w;
                                for (int i = colFirst[cx]; i <= colLast[cx]; i++)
                                {
                                    int sx = Mathf.Clamp((int)((gx[i] / 256.0 - tx) * w), 0, w - 1);
                                    Color32 c = src[srcRow + sx];
                                    heights[dstRow + i] = c.r * 256f + c.g + c.b / 256f - 32768f;
                                }
                                continue;
                            }
                            // Renk: çift doğrusal ara değer. En yakın komşu, kaynak pikselleri kare kare çoğaltıyordu.
                            float fy = (float)((gy[j] / 256.0 - ty) * h) - 0.5f;
                            int y0 = Mathf.FloorToInt(fy);
                            int wy = (int)((fy - y0) * 256f);
                            int rowA = (h - 1 - Mathf.Clamp(y0, 0, h - 1)) * w;
                            int rowB = (h - 1 - Mathf.Clamp(y0 + 1, 0, h - 1)) * w;
                            for (int i = colFirst[cx]; i <= colLast[cx]; i++)
                            {
                                float fx = (float)((gx[i] / 256.0 - tx) * w) - 0.5f;
                                int x0 = Mathf.FloorToInt(fx);
                                int wx = (int)((fx - x0) * 256f);
                                int xa = Mathf.Clamp(x0, 0, w - 1), xb = Mathf.Clamp(x0 + 1, 0, w - 1);
                                Color32 p00 = src[rowA + xa], p10 = src[rowA + xb], p01 = src[rowB + xa], p11 = src[rowB + xb];
                                int w00 = (256 - wx) * (256 - wy), w10 = wx * (256 - wy), w01 = (256 - wx) * wy, w11 = wx * wy;
                                int o = (dstRow + i) * 3;
                                rgb[o] = (byte)((p00.r * w00 + p10.r * w10 + p01.r * w01 + p11.r * w11) >> 16);
                                rgb[o + 1] = (byte)((p00.g * w00 + p10.g * w10 + p01.g * w01 + p11.g * w11) >> 16);
                                rgb[o + 2] = (byte)((p00.b * w00 + p10.b * w10 + p01.b * w01 + p11.b * w11) >> 16);
                            }
                        }
                    }
                    else _missing++;
                    count++;
                    if (dem ? (count & 7) == 0 : (count & 1) == 0)
                    {
                        _status = label + ": " + count + " / " + total;
                        yield return null;
                    }
                }
            Destroy(tile);
        }

        // ------------------------------------------------------------------ üç iş

        IEnumerator BuildFarDem()
        {
            double far = SimEnvironment.FarHalf;
            List<Job> jobs = Jobs(-far, -far, 2.0 * far, DemZoom, true);
            yield return StartCoroutine(Download(jobs, "Gerçek yükseklik verisi indiriliyor"));
            if (_dlAborted || _dlFailed > 0) yield break;
            int n = FarDemN;
            float[] grid = new float[n * n];
            _missing = 0;
            yield return StartCoroutine(Compose(-far, -far, 2.0 * far / (n - 1), n, DemZoom, true, null, grid, "Uzak arazi kuruluyor"));
            if (_missing > 0) yield break;
            byte[] raw = new byte[n * n * 4];
            System.Buffer.BlockCopy(grid, 0, raw, 0, raw.Length);
            WriteQuiet(FarDemPath(), raw);
            SimEnvironment.SetFarDem(grid, n);
        }

        IEnumerator BuildFarTexture()
        {
            double far = SimEnvironment.FarHalf;
            int size = FarTexSize;
            double px = 2.0 * far / size;
            List<Job> jobs = Jobs(-far, -far, 2.0 * far, FarZoom, false);
            yield return StartCoroutine(Download(jobs, "Uzak uydu görüntüsü indiriliyor"));
            if (_dlAborted || _dlFailed > 0) yield break;
            byte[] buf = new byte[size * size * 3];
            _missing = 0;
            yield return StartCoroutine(Compose(-far + 0.5 * px, -far + 0.5 * px, px, size, FarZoom, false, buf, null, "Uzak uydu görüntüsü işleniyor"));
            if (_missing > 0) yield break;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
            tex.SetPixelData(buf, 0);
            buf = null;
            tex.Apply(true, false);
            try { WriteQuiet(FarTexPath(), ImageConversion.EncodeToJPG(tex, 88)); }
            catch (System.Exception e) { Debug.LogWarning("Uzak uydu dokusu kaydedilemedi: " + e.Message); }
            tex.Apply(false, true);
            Setup(tex, "FarSatellite");
            SimEnvironment.SetFarTexture(tex);
            _attribution = true;
        }

        IEnumerator BuildMap()
        {
            int chunks = SimEnvironment.TerrainChunks;
            double half = SimEnvironment.TerrainSize * 0.5, span = SimEnvironment.TerrainSize / (double)chunks;
            // Bütün harita zoom 17; ayrıntı parçaları ayrıca zoom 18.
            List<Job> jobs = new List<Job>();
            for (int ci = 0; ci < chunks * chunks; ci++)
                jobs.AddRange(Jobs(-half + (ci % chunks) * span, -half + (ci / chunks) * span, span, ChunkZoom(ci), false));
            yield return StartCoroutine(Download(jobs, "Uydu görüntüsü indiriliyor"));
            if (_dlAborted) yield break;
            if (_dlFailed > 0)
            {
                _status = "Uydu görüntüsü: " + _dlFailed + " karo indirilemedi; sonraki açılışta kaldığı yerden sürer.";
                _statusUntil = Time.realtimeSinceStartup + 12f;
                yield break;
            }
            if (SimEnvironment.TerrainMats == null || SimEnvironment.TerrainMats.Length < chunks * chunks) yield break;
            for (int cz = 0; cz < chunks; cz++)
                for (int cx = 0; cx < chunks; cx++)
                {
                    int ci = cz * chunks + cx;
                    int size = ChunkSize(ci);
                    double px = span / size;
                    string label = "Uydu görüntüsü işleniyor (" + (ci + 1) + "/" + (chunks * chunks) + ")";
                    byte[] buf = new byte[size * size * 3];
                    _missing = 0;
                    yield return StartCoroutine(Compose(-half + cx * span + 0.5 * px, -half + cz * span + 0.5 * px, px, size, ChunkZoom(ci),
                        false, buf, null, label));
                    if (_missing > 0)
                    {
                        _status = "Uydu görüntüsü: bazı karolar okunamadı; sonraki açılışta yeniden denenir.";
                        _statusUntil = Time.realtimeSinceStartup + 12f;
                        yield break;
                    }
                    Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
                    tex.SetPixelData(buf, 0);
                    buf = null;
                    tex.Apply(true, false);
                    yield return null;
                    // Sıkıştırılmış (DXT1) doku: ekran kartında sekizde bir yer tutar ve sonraki açılışta çözme gerektirmez.
                    // Yüksek kaliteli sıkıştırma: hızlısı 4 x 4 piksellik bloklar bırakıyordu.
                    tex.Compress(true);
                    if (tex.format != TextureFormat.RGB24)
                    {
                        WriteQuiet(ChunkPath(ci), tex.GetRawTextureData());
                        WriteQuiet(ChunkPath(ci) + ".fmt", System.Text.Encoding.ASCII.GetBytes(((int)tex.format).ToString()));
                    }
                    tex.Apply(false, true);
                    Setup(tex, "TerrainSatellite" + ci);
                    SimEnvironment.SetTerrainTexture(SimEnvironment.TerrainMats[ci], tex, Vector2.one, Vector2.zero, DetailNoise);
                    yield return null;
                }
            SimEnvironment.SatelliteLoaded = true;
            _attribution = true;
        }

        /// <summary>İndirme durumu (boş = iş yok); gözlükteki gösterge bunu okur (IMGUI orada çizilmez).</summary>
        public static string StatusText = "";

        void LateUpdate()
        {
            if (_statusUntil > 0f && Time.realtimeSinceStartup > _statusUntil) { _status = ""; _statusUntil = -1f; }
            StatusText = _status;
        }

        void OnGUI()
        {
            if (_statusUntil > 0f && Time.realtimeSinceStartup > _statusUntil) { _status = ""; _statusUntil = -1f; }
            string s = _status;
            if (string.IsNullOrEmpty(s) && _attribution) s = "Uydu görüntüsü: Esri World Imagery  |  Yükseklik: AWS Terrain Tiles";
            if (string.IsNullOrEmpty(s)) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label);
                _style.fontSize = 11;
                _style.normal.textColor = new Color(1f, 1f, 1f, 0.8f);
            }
            GUI.Label(new Rect(8f, Screen.height - 20f, 800f, 18f), s, _style);
        }
    }
}
