using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Oyun başlarken doğal görünümlü bir ortam kurar: tepeli arazi, gökyüzü ayarı ve
    /// kanadın yerden yüksekliği. Arazi (0,0) çevresinde düzdür ve y = 0'dadır.
    /// </summary>
    public static class SimEnvironment
    {
        public const float TerrainSize = 12000f;
        public const int Grid = 400;
        /// <summary>Arazinin sıfır seviyesinin (vadi tabanı) deniz seviyesinden yüksekliği (m).</summary>
        public const float SeaLevelM = 1200f;
        public const int TextureSize = 1024;
        /// <summary>Başlangıç yüksekliği (yerden, m). Panelden 50-5000 m arasında ayarlanır.</summary>
        public const float DefaultStartHeight = 750f;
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

        /// <summary>Göl havzaları ve baraj seti işlenmeden önceki ham arazi.</summary>
        static float RawHeightAndGully(float x, float z, out float gully)
        {
            float wx = x + 280f * (Mathf.PerlinNoise(x * 0.00045f + 101.3f, z * 0.00045f + 7.9f) - 0.5f);
            float wz = z + 280f * (Mathf.PerlinNoise(x * 0.00045f + 33.1f, z * 0.00045f + 71.7f) - 0.5f);
            float n1 = Mathf.PerlinNoise(wx * 0.00028f + 10.3f, wz * 0.00028f + 20.7f) - 0.5f;
            float rr = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(wx * 0.0011f + 3.1f, wz * 0.0011f + 7.7f) - 1f);
            rr *= rr;
            float n2 = Mathf.PerlinNoise(wx * 0.0030f + 50.1f, wz * 0.0030f + 70.9f) - 0.5f;
            float h = 760f * n1 + 300f * rr * (0.35f + Mathf.Clamp01(n1 + 0.5f)) + 55f * n2;
            // Su yarıkları: gürültünün sıfır çizgileri boyunca dar oluklar.
            float g = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(wx * 0.0052f + 5.5f, wz * 0.0052f + 9.1f) - 1f);
            g = g * g * g;
            float raised = Mathf.Clamp01((h - 60f) / 260f);
            gully = g * raised;
            h -= 42f * gully;
            float d = Mathf.Sqrt(x * x + z * z);
            float flat = Step(0f, 1f, Mathf.Clamp01((d - 150f) / 1700f));
            gully *= flat;
            return h * flat;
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
            Shader.SetGlobalVector("_PgSunDir", new Vector4(0.2f, 0.9f, -0.3f, 0f));
            PickVillages();
            BuildTerrain();
            BuildWater();
            BuildSettlements();
            if (Atmosphere.Instance == null) new GameObject("Atmosphere").AddComponent<Atmosphere>();

            ParagliderWing wing = ParagliderWing.Instance;
            if (wing != null)
            {
                Vector3 p = wing.transform.position;
                p.y = Height(p.x, p.z) + StartHeightAboveGround;
                wing.transform.position = p;
            }

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = 15000f;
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
            return Step(0.57f, 0.63f, fo + 0.18f * shade) * Step(0.03f, 0.10f, slope + 0.04f) * (1f - Step(380f, 560f, h));
        }

        /// <summary>Bir noktadaki orman yoğunluğu 0..1 (yükseklik ve eğimi kendisi hesaplar).</summary>
        public static float ForestAt(float x, float z)
        {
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
            VillageCentres.Clear();
            System.Random rng = new System.Random(5501);
            float half = TerrainSize * 0.5f - 400f;
            for (int tries = 0; tries < 6000 && VillageCentres.Count < 18; tries++)
            {
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * half;
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * half;
                if (x * x + z * z < 350f * 350f) continue;
                float h = Height(x, z);
                if (h > 240f) continue;
                float sx = (Height(x + 70f, z) - Height(x - 70f, z)) / 140f;
                float sz = (Height(x, z + 70f) - Height(x, z - 70f)) / 140f;
                if (sx * sx + sz * sz > 0.075f * 0.075f) continue;
                bool ok = true;
                for (int i = 0; i < VillageCentres.Count; i++)
                    if ((VillageCentres[i].x - x) * (VillageCentres[i].x - x) + (VillageCentres[i].z - z) * (VillageCentres[i].z - z) < 1000f * 1000f) { ok = false; break; }
                for (int i = 0; ok && i < Lakes.Count; i++)
                {
                    float lim = Lakes[i].radius * 1.12f + Lakes[i].band + 330f;
                    if ((Lakes[i].x - x) * (Lakes[i].x - x) + (Lakes[i].z - z) * (Lakes[i].z - z) < lim * lim) ok = false;
                }
                if (ok) VillageCentres.Add(new Vector3(x, h, z));
            }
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
                if (treeCount >= 13000 || slope > 0.55f || h > 600f) continue;
                // Ormanda sık, çayırda tek tük.
                if (roll > 0.92 * forest + 0.012) continue;
                bool conifer = h > 300f || n.z > 0.18f ? rng.NextDouble() < 0.8 : rng.NextDouble() < 0.15;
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
                bool ok = true;
                for (int j = 0; j < masts.Count; j++)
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

        static void BuildTerrain()
        {
            int n = Grid + 1;
            float half = TerrainSize * 0.5f;
            float step = TerrainSize / Grid;
            Vector3[] verts = new Vector3[n * n];
            Vector2[] uv = new Vector2[n * n];
            for (int iz = 0; iz < n; iz++)
            {
                for (int ix = 0; ix < n; ix++)
                {
                    float x = -half + ix * step;
                    float z = -half + iz * step;
                    verts[iz * n + ix] = new Vector3(x, Height(x, z), z);
                    uv[iz * n + ix] = new Vector2(ix / (float)Grid, iz / (float)Grid);
                }
            }
            _gridH = new float[n * n];
            for (int i = 0; i < verts.Length; i++) _gridH[i] = verts[i].y;
            int[] tris = new int[Grid * Grid * 6];
            int k = 0;
            for (int iz = 0; iz < Grid; iz++)
            {
                for (int ix = 0; ix < Grid; ix++)
                {
                    int a = iz * n + ix;
                    int b = a + 1;
                    int c = a + n;
                    int d = c + 1;
                    tris[k++] = a; tris[k++] = c; tris[k++] = b;
                    tris[k++] = b; tris[k++] = c; tris[k++] = d;
                }
            }
            Mesh mesh = new Mesh();
            mesh.name = "Terrain";
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.uv = uv;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GameObject go = new GameObject("Terrain");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Material template = Resources.Load<Material>("Paraglider/WingCloth");
            Material mat;
            if (template != null) mat = new Material(template);
            else mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            // Uzakta ufuk pusuna solan arazi gölgelendiricisi (varsa).
            Shader hazeShader = HazeShader();
            if (hazeShader != null)
            {
                mat = new Material(hazeShader);
                if (mat.HasProperty("_Detail")) mat.SetFloat("_Detail", 1f);
            }
            Texture2D tex = BuildTexture();
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 2f);
            mr.sharedMaterial = mat;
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
            for (int iy = 0; iy < size; iy++)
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
                    c = Color.Lerp(c, alpine, 0.8f * Step(180f, 460f, h));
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
                    if (slope < 0.20f && h < 330f)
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
                        float amount = Step(0.20f, 0.13f, slope) * Step(0.30f, 0.38f, mask) * Step(330f, 260f, h);
                        c = Color.Lerp(c, f * border, 0.92f * amount);
                        // Çit sıraları: bazı parsel sınırları boyunca koyu yeşil ağaç / çalı şeridi.
                        if (Mathf.Max(fx, fz) > 0.455f && Mathf.PerlinNoise(jx * 3.1f + 9f, jz * 2.7f + 4f) > 0.42f)
                            c = Color.Lerp(c, forest, 0.75f * amount);
                    }

                    // Köy içi: basılmış toprak, avlular; kenara doğru tarlalara karışır.
                    {
                        float yard = Step(260f, 90f, villageDist) * (0.55f + 0.3f * Mathf.PerlinNoise(x * 0.02f + 3f, z * 0.02f + 8f));
                        c = Color.Lerp(c, new Color(0.60f, 0.52f, 0.40f), yard);
                    }

                    // Orman: orta yükseklikte, daha çok gölgeli (kuzeye bakan) yamaçlarda, kümeler halinde.
                    float fo = Mathf.PerlinNoise(x * 0.0022f + 77f, z * 0.0022f + 41f)
                               + 0.35f * Mathf.PerlinNoise(x * 0.011f, z * 0.011f);
                    float shade = Mathf.Clamp01(0.5f + 1.5f * n.z);             // +z = kuzeye bakan
                    float forestAmount = Step(0.57f, 0.63f, fo + 0.18f * shade)
                                         * Step(0.03f, 0.10f, slope + 0.04f)
                                         * (1f - Step(380f, 560f, h));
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
                    c = Color.Lerp(c, scree, 0.7f * Step(600f, 800f, h) * Step(0.20f, 0.50f, slope + 0.15f));
                    // En yüksek, gölgeli yerlerde kar lekeleri
                    float sn = Mathf.PerlinNoise(x * 0.006f + 91f, z * 0.006f + 13f);
                    c = Color.Lerp(c, snow, Step(600f, 700f, h + 40f * shade) * Step(0.35f, 0.55f, sn));

                    float grain = 0.90f + 0.20f * Mathf.PerlinNoise(x * 0.05f, z * 0.05f);
                    float light = 0.72f + 0.42f * Mathf.Clamp01(Vector3.Dot(n, sun));
                    c *= grain * light;
                    c.r = Mathf.Clamp01(c.r); c.g = Mathf.Clamp01(c.g); c.b = Mathf.Clamp01(c.b);
                    c.a = 1f;
                    pix[iy * size + ix] = c;
                }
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
