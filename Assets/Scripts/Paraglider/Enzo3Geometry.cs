using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Bir kaburganın (ya da iki kaburga arası ara kesitin) uzaydaki çerçevesi.
    /// Kanat yerel eksenleri: X = sağ, Y = yukarı, Z = ileri. Orijin = iki karabinanın orta noktası.
    /// </summary>
    public struct RibFrame
    {
        /// <summary>Düz (açılmış) kanatta işaretli açıklık koordinatı (m).</summary>
        public float s;
        /// <summary>|s| / yarı açıklık.</summary>
        public float eta;
        public float chord;
        /// <summary>B bağlantı noktasının kemer üzerindeki konumu (X, Y).</summary>
        public Vector2 q;
        /// <summary>Kemer normali (X, Y) - kanat yüzeyinden dışa/yukarı.</summary>
        public Vector2 n;
        /// <summary>B bağlantı noktasının ileri-geri konumu (Z).</summary>
        public float zB;
        public float uB;
        public float vB;
        /// <summary>Veterin hatlara göre dönüşü (rad). Pozitif = burun aşağı.</summary>
        public float theta;
        /// <summary>Firar kenarı fren sapması (derece).</summary>
        public float brakeDeg;
        /// <summary>Hava girişinin açıklığı 0..1.</summary>
        public float inletOpen;
        /// <summary>Kapanma: bu veter oranından öndeki kısım alta katlanır (0 = katlanma yok).</summary>
        public float foldU;
        /// <summary>Katlanma açısı (rad).</summary>
        public float foldAng;
        /// <summary>Hücrenin sönme oranı 0..1 (profil kalınlığı azalır).</summary>
        public float deflate;
        /// <summary>Kanopinin karabina noktası etrafındaki duruşu (yunuslama / yatış / sapma).</summary>
        public Quaternion rot;

        /// <summary>Veter-normalize (u: 0 hücum kenarı - 1 firar kenarı, v: yukarı) noktayı kanat yerel uzayına çevirir.</summary>
        public Vector3 Point(float u, float v)
        {
            float du = (uB - u) * chord;
            float dv = (v - vB) * chord;
            float ct = Mathf.Cos(theta);
            float st = Mathf.Sin(theta);
            float fwd = du * ct + dv * st;
            float h = -du * st + dv * ct;
            return rot * new Vector3(q.x + n.x * h, q.y + n.y * h, zB + fwd);
        }

        public static RibFrame Lerp(RibFrame a, RibFrame b, float t)
        {
            RibFrame r;
            r.s = Mathf.Lerp(a.s, b.s, t);
            r.eta = Mathf.Lerp(a.eta, b.eta, t);
            r.chord = Mathf.Lerp(a.chord, b.chord, t);
            r.q = Vector2.Lerp(a.q, b.q, t);
            Vector2 nn = Vector2.Lerp(a.n, b.n, t);
            float len = nn.magnitude;
            r.n = len > 1e-6f ? nn / len : new Vector2(0f, 1f);
            r.zB = Mathf.Lerp(a.zB, b.zB, t);
            r.uB = Mathf.Lerp(a.uB, b.uB, t);
            r.vB = Mathf.Lerp(a.vB, b.vB, t);
            r.theta = Mathf.Lerp(a.theta, b.theta, t);
            r.brakeDeg = Mathf.Lerp(a.brakeDeg, b.brakeDeg, t);
            r.inletOpen = Mathf.Lerp(a.inletOpen, b.inletOpen, t);
            r.foldU = Mathf.Lerp(a.foldU, b.foldU, t);
            r.foldAng = Mathf.Lerp(a.foldAng, b.foldAng, t);
            r.deflate = Mathf.Lerp(a.deflate, b.deflate, t);
            r.rot = a.rot;
            return r;
        }
    }

    /// <summary>
    /// Kanat profili. Enzo 3'ün gerçek profil koordinatları kılavuzda yoktur; burada SharkNose
    /// girişli, yaklaşık %16.5 kalınlıkta genel bir yarışma profili kullanılır (varsayım).
    /// Hava girişi konumu kılavuzdaki CAD ölçülerinden alınmıştır.
    /// </summary>
    public static class WingAirfoil
    {
        public const float Thickness = 0.165f;
        public const float Camber = 0.020f;
        public const float CamberPos = 0.25f;
        public const float FlapHinge = 0.70f;
        const float ThicknessShift = 0.85f;
        const float SharkLift = 0.70f;

        static float HalfThickness(float u)
        {
            u = Mathf.Clamp01(u);
            float x = Mathf.Pow(u, ThicknessShift);
            float yt = 0.2969f * Mathf.Sqrt(x) - 0.1260f * x - 0.3516f * x * x
                       + 0.2843f * x * x * x - 0.1036f * x * x * x * x;
            return Mathf.Max(0f, 5f * Thickness * yt);
        }

        public static float CamberLine(float u)
        {
            u = Mathf.Clamp01(u);
            float p = CamberPos;
            if (u < p) return Camber / (p * p) * (2f * p * u - u * u);
            return Camber / ((1f - p) * (1f - p)) * ((1f - 2f * p) + 2f * p * u - u * u);
        }

        public static float Upper(float u)
        {
            return CamberLine(u) + HalfThickness(u);
        }

        /// <summary>Alt yüzey. inletOpen > 0 ise burun kısmı yukarı çekilir (SharkNose basamağı).</summary>
        public static float Lower(float u, float inletOpen)
        {
            float baseV = CamberLine(u) - HalfThickness(u);
            if (inletOpen <= 0f) return baseV;
            float top = Enzo3Data.InletTop;
            float bot = Enzo3Data.InletBottom;
            if (u >= bot) return baseV;
            float lift;
            if (u <= top)
            {
                float t = u / top;
                lift = SharkLift * t * t;
            }
            else
            {
                lift = SharkLift * (1f - (u - top) / (bot - top));
            }
            return baseV * (1f - lift * inletOpen);
        }

        /// <summary>Profil kesit alanı / veter² (sayısal integral).</summary>
        public static float SectionAreaCoefficient()
        {
            const int n = 120;
            float sum = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = (i + 0.5f) / n;
                sum += Upper(u) - Lower(u, 1f);
            }
            return sum / n;
        }

        /// <summary>
        /// Kapanmayı (u, v) noktasına uygular: hücre söner (kalınlık azalır) ve katlanma hattının
        /// önündeki kısım alt yüzeyin altına, geriye doğru katlanır.
        /// </summary>
        public static void ApplyCollapse(ref float u, ref float v, float foldU, float foldAng, float deflate)
        {
            if (deflate > 0.001f)
            {
                float cam = CamberLine(u);
                v = cam + (v - cam) * (1f - 0.88f * Mathf.Clamp01(deflate));
            }
            if (foldAng > 0.001f && foldU > 0.0005f && u < foldU)
            {
                // Keskin menteşe yerine yay: kumaş katlanma hattında yuvarlanarak alta döner.
                float vh = CamberLine(Mathf.Clamp01(foldU));
                float x = foldU - u;
                float y = v - vh;
                float rad = 0.030f + 0.045f * foldU;
                float arc = rad * foldAng;
                float ang, px, py;
                if (x < arc)
                {
                    ang = x / rad;
                    px = rad * Mathf.Sin(ang);
                    py = -rad * (1f - Mathf.Cos(ang));
                }
                else
                {
                    ang = foldAng;
                    float rest = (x - arc) * 0.82f; // sönen kumaş büzülür
                    px = rad * Mathf.Sin(ang) + rest * Mathf.Cos(ang);
                    py = -rad * (1f - Mathf.Cos(ang)) - rest * Mathf.Sin(ang);
                }
                u = foldU - (px + y * Mathf.Sin(ang));
                v = vh + (py + y * Mathf.Cos(ang));
            }
        }

        /// <summary>Fren sapmasını (u, v) noktasına uygular.</summary>
        public static void ApplyFlap(ref float u, ref float v, float brakeDeg)
        {
            if (brakeDeg <= 0.01f || u <= FlapHinge) return;
            float du = u - FlapHinge;
            float t = du / (1f - FlapHinge);
            float ang = brakeDeg * Mathf.Deg2Rad * t;
            u = FlapHinge + du * Mathf.Cos(ang);
            v -= du * Mathf.Sin(ang);
        }
    }

    /// <summary>Seçilen beden için hesaplanan fiziksel özellikler.</summary>
    [System.Serializable]
    public struct WingPhysicalProperties
    {
        public string sizeName;
        public float scaleRatio;
        // Kılavuz değerleri
        public float specFlatAreaM2;
        public float specProjectedAreaM2;
        public float specFlatSpanM;
        public float specProjectedSpanM;
        public float specRootChordM;
        public float gliderWeightKg;
        public float minFlightWeightKg;
        public float maxFlightWeightKg;
        public float lineLoadLimitKg;
        // Modelden hesaplanan değerler
        public float modelFlatAreaM2;
        public float modelProjectedAreaM2;
        public float modelFlatSpanM;
        public float modelProjectedSpanM;
        public float modelRootChordM;
        public float modelTipChordM;
        public float meanChordM;
        public float canopyHeightM;
        public float canopyVolumeM3;
        public float enclosedAirMassKg;
        // Yükleme
        public float flightWeightKg;
        public float wingLoadingFlatKgM2;
        public float wingLoadingProjectedKgM2;
        public bool withinWeightRange;
        // Karabina orta noktasına göre atalet (kg·m²): kanat kütlesi + içerideki hava.
        public float inertiaPitch;
        public float inertiaYaw;
        public float inertiaRoll;
        public Vector3 canopyCentroid;
        // Kontrol geometrisi
        public float speedTravelMm;
        public float speedBarPitchDeg;
    }

    /// <summary>Kanopinin anlık olağan dışı durumu (kapanma / stol) ve pilota göre duruşu.</summary>
    public struct CanopyState
    {
        /// <summary>Sol / sağ asimetrik kapanma: toplam açıklığın kapanan oranı (0..1) x ilerleme.</summary>
        public float collapseLeft;
        public float collapseRight;
        /// <summary>Önden kapanma 0..1.</summary>
        public float frontal;
        /// <summary>Stol 0..1.</summary>
        public float stall;
        /// <summary>Stoldaki çırpınma için -1..1 arası salınım değeri.</summary>
        public float pulse;
        /// <summary>Kanopinin karabina etrafındaki duruşu.</summary>
        public Quaternion attitude;

        public static CanopyState Normal
        {
            get
            {
                CanopyState s = new CanopyState();
                s.attitude = Quaternion.identity;
                return s;
            }
        }
    }

    /// <summary>Enzo 3'ün parametrik geometrisi: planform, kemer, kaburga çerçeveleri.</summary>
    public class Enzo3Geometry
    {
        public const float AirDensity = 1.225f;
        public const float MaxBrakeDeflectionDeg = 40f;
        /// <summary>B kolonu tutamağının azami çekme mesafesi (m) - varsayım.</summary>
        public const float BPullTravelM = 0.08f;
        /// <summary>Tam ağırlık kaydırmada karabinaların düşey farkının yarısı (m) - varsayım.</summary>
        public const float WeightShiftDropM = 0.045f;

        public Enzo3Size size;
        public Enzo3SizeSpec spec;
        public float k;
        public float halfSpan;
        public float cellSubWidthCenter;
        /// <summary>Sol uçtan sağ uca 102 kaburga.</summary>
        public RibFrame[] ribs;
        public Vector3 carabinerLeft;
        public Vector3 carabinerRight;
        public float speedBarPitchRad;
        /// <summary>Trim halinde veterin hat doğrultusuna dik düzleme göre açısı (rad, + burun aşağı).</summary>
        public float trimPitchRad;

        public int RibCount { get { return ribs.Length; } }

        /// <summary>Sağ taraf için 1..51 numaralı kaburganın dizideki indeksi (side = +1 sağ, -1 sol).</summary>
        public int RibIndex(int ribNumber, int side)
        {
            ribNumber = Mathf.Clamp(ribNumber, 1, Enzo3Data.RibsPerSide);
            int n = Enzo3Data.RibsPerSide;
            return side >= 0 ? n + ribNumber - 1 : n - ribNumber;
        }

        /// <summary>Alt yüzeyde nokta. ribNumber kesirli olabilir (ör. 7.5 = kaburga 7 ile 8'in ortası).</summary>
        public Vector3 LowerSurfacePoint(float ribNumber, int side, float u)
        {
            ribNumber = Mathf.Clamp(ribNumber, 1f, Enzo3Data.RibsPerSide);
            int r0 = Mathf.FloorToInt(ribNumber);
            int r1 = Mathf.Min(r0 + 1, Enzo3Data.RibsPerSide);
            RibFrame f = ribs[RibIndex(r0, side)];
            float t = ribNumber - r0;
            if (t > 1e-4f) f = RibFrame.Lerp(f, ribs[RibIndex(r1, side)], t);
            float v = WingAirfoil.Lower(u, f.inletOpen);
            WingAirfoil.ApplyFlap(ref u, ref v, f.brakeDeg);
            WingAirfoil.ApplyCollapse(ref u, ref v, f.foldU, f.foldAng, f.deflate);
            return f.Point(u, v);
        }

        static float BrakeDistribution(float eta)
        {
            float a = Mathf.Lerp(0.35f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(eta / 0.6f)));
            float b = 1f - 0.2f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((eta - 0.85f) / 0.15f));
            return a * b;
        }

        public static Enzo3Geometry Build(Enzo3Size size, float leftBrake, float rightBrake, float speedBar, float carabinerDistanceM,
            float leftBPull, float rightBPull, float weightShift, CanopyState state)
        {
            Enzo3Geometry g = new Enzo3Geometry();
            g.size = size;
            g.spec = Enzo3Data.Get(size);
            float k = g.spec.scaleRatio;
            g.k = k;

            int n = Enzo3Data.RibsPerSide;
            float half = 0.5f * (Enzo3Data.Sizes[0].cadSpanMm / 1000f) * k;
            g.halfSpan = half;

            // --- Hücre genişlikleri: merkezden uca doğrusal daralma ---
            float[] wrel = new float[n];
            float tot = 0f;
            for (int i = 0; i < n; i++)
            {
                wrel[i] = 1f - Enzo3Data.CellTaper * (i / (float)(n - 1));
                tot += (i == 0) ? 0.5f * wrel[i] : wrel[i];
            }
            float w0 = half / tot;
            float[] s = new float[n];
            s[0] = 0.5f * wrel[0] * w0;
            for (int i = 1; i < n; i++) s[i] = s[i - 1] + wrel[i] * w0;
            g.cellSubWidthCenter = w0;

            // --- Veter dağılımı ---
            float c0 = Enzo3Data.PlanC0 * k;
            float[] chord = new float[n];
            for (int i = 0; i < n; i++)
            {
                float e = s[i] / (half * (1f + Enzo3Data.PlanEps));
                chord[i] = c0 * Mathf.Pow(1f - Mathf.Pow(e, Enzo3Data.PlanP), Enzo3Data.PlanQ);
            }

            // --- Kemer: elips yayı. İzdüşüm yarı açıklığı ve düz yarı açıklık kılavuzdan. ---
            float projHalf = 0.5f * Enzo3Data.Sizes[0].projectedSpanM * k;
            float tMax = Enzo3Data.ArcTipParamDeg * Mathf.Deg2Rad;
            float ea = projHalf / Mathf.Sin(tMax);
            float lo = 0.05f * half, hi = 3f * half;
            for (int it = 0; it < 50; it++)
            {
                float mid = 0.5f * (lo + hi);
                if (EllipseArcLength(ea, mid, tMax) < half) lo = mid; else hi = mid;
            }
            float eb = 0.5f * (lo + hi);

            const int table = 600;
            float[] tt = new float[table + 1];
            float[] ll = new float[table + 1];
            tt[0] = 0f;
            ll[0] = 0f;
            float prev = ea;
            for (int i = 1; i <= table; i++)
            {
                float t = tMax * i / table;
                float d = Mathf.Sqrt(ea * ea * Mathf.Cos(t) * Mathf.Cos(t) + eb * eb * Mathf.Sin(t) * Mathf.Sin(t));
                tt[i] = t;
                ll[i] = ll[i - 1] + 0.5f * (prev + d) * (tMax / table);
                prev = d;
            }

            float riserB = Enzo3Data.RiserBMm / 1000f;
            float topY = riserB + (Enzo3Data.ArcTopHeightXXS - riserB) * k;
            float hy = 0.5f * (carabinerDistanceM > 0.2f ? carabinerDistanceM : Enzo3Data.ChestStrapM);
            g.carabinerRight = new Vector3(hy, 0f, 0f);
            g.carabinerLeft = new Vector3(-hy, 0f, 0f);

            // --- Hızlandırıcı: A kolonu kısalır, veter B bağlantısı etrafında burun aşağı döner ---
            float uA0 = Enzo3Data.Interp3(1f, Enzo3Data.TabAa);
            float uB0 = Enzo3Data.Interp3(1f, Enzo3Data.TabB);
            float dAB0 = (uB0 - uA0) * chord[0];
            float travel = Enzo3Data.SpeedTravelMm / 1000f * Mathf.Clamp01(speedBar);
            g.speedBarPitchRad = Mathf.Atan2(travel, dAB0);

            float xLE0 = -Enzo3Data.LeadingEdgeSweep * (c0 - chord[0]);
            float ref0 = xLE0 - uB0 * chord[0];

            RibFrame[] right = new RibFrame[n];
            int ti = 0;
            for (int i = 0; i < n; i++)
            {
                while (ti < table - 1 && ll[ti + 1] < s[i]) ti++;
                float seg = ll[ti + 1] - ll[ti];
                float f = seg > 1e-7f ? Mathf.Clamp01((s[i] - ll[ti]) / seg) : 0f;
                float t = Mathf.Lerp(tt[ti], tt[ti + 1], f);

                RibFrame r;
                r.s = s[i];
                r.eta = s[i] / half;
                r.chord = chord[i];
                r.q = new Vector2(ea * Mathf.Sin(t), topY + eb * (Mathf.Cos(t) - 1f));
                Vector2 nrm = new Vector2(eb * Mathf.Sin(t), ea * Mathf.Cos(t));
                r.n = nrm.normalized;
                float ribNo = i + 1f;
                r.uB = Enzo3Data.Interp3(ribNo, Enzo3Data.TabB);
                float xLE = -Enzo3Data.LeadingEdgeSweep * (c0 - chord[i]);
                r.zB = -Enzo3Data.CenterBTabAftXXS * k + ((xLE - r.uB * chord[i]) - ref0);
                r.inletOpen = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((ribNo - 40f) / 5f));
                r.vB = WingAirfoil.Lower(r.uB, r.inletOpen);
                r.theta = g.speedBarPitchRad;
                r.brakeDeg = 0f;
                r.foldU = 0f;
                r.foldAng = 0f;
                r.deflate = 0f;
                r.rot = Quaternion.identity;
                right[i] = r;
            }

            // --- Trim açısı: merkezde (A1 kolonu + A1 hattı) - (B kolonu + B1 hattı) = 12 mm olacak şekilde ---
            float trimDelta = Enzo3Data.TrimDeltaMm / 1000f;
            RibFrame cf = right[0];
            float vA0 = WingAirfoil.Lower(uA0, cf.inletOpen);
            float tLo = -0.25f, tHi = 0.25f;
            for (int it = 0; it < 40; it++)
            {
                float mid = 0.5f * (tLo + tHi);
                cf.theta = mid;
                float dA = (cf.Point(uA0, vA0) - g.carabinerRight).magnitude;
                float dB = (cf.Point(cf.uB, cf.vB) - g.carabinerRight).magnitude;
                if (dA - dB > trimDelta) tLo = mid; else tHi = mid;
            }
            g.trimPitchRad = 0.5f * (tLo + tHi);
            for (int i = 0; i < n; i++) right[i].theta = g.trimPitchRad + g.speedBarPitchRad;
            // B kolonunu çekmek o tarafta hücum açısını artırır (hızlandırıcıyı bırakmakla aynı yönde).
            float bRight = Mathf.Atan2(BPullTravelM * Mathf.Clamp01(rightBPull), dAB0);
            float bLeft = Mathf.Atan2(BPullTravelM * Mathf.Clamp01(leftBPull), dAB0);
            // Ağırlık kaydırma: o taraftaki karabina aşağı iner.
            float ws = Mathf.Clamp(weightShift, -1f, 1f);
            g.carabinerRight.y = -ws * WeightShiftDropM;
            g.carabinerLeft.y = ws * WeightShiftDropM;

            g.ribs = new RibFrame[2 * n];
            float lb = Mathf.Clamp01(leftBrake);
            float rb = Mathf.Clamp01(rightBrake);
            for (int i = 0; i < n; i++)
            {
                RibFrame r = right[i];
                float dist = BrakeDistribution(r.eta) * MaxBrakeDeflectionDeg;
                r.brakeDeg = rb * dist;
                r.theta -= bRight;
                g.ribs[n + i] = r;

                RibFrame l = right[i];
                l.s = -r.s;
                l.q = new Vector2(-r.q.x, r.q.y);
                l.n = new Vector2(-r.n.x, r.n.y);
                l.brakeDeg = lb * dist;
                l.theta -= bLeft;
                g.ribs[n - 1 - i] = l;
            }
            ApplyState(g, state);
            return g;
        }

        /// <summary>
        /// Kapanma ve stol biçim bozulmalarını kaburgalara uygular.
        /// Asimetrik: katlanma hattı hücum kenarından başlayıp uca doğru 45° ile firar kenarına iner
        /// (EN testlerindeki gibi); kapanan uç söner ve içe-aşağı sarkar.
        /// Önden: bütün hücum kenarı alta katlanır, uçlar öne gelir (at nalı).
        /// Stol: hücreler kısmen söner, açıklık daralır, uçlar geriye savrulur.
        /// </summary>
        static void ApplyState(Enzo3Geometry g, CanopyState st)
        {
            Quaternion att = st.attitude;
            if (att.x == 0f && att.y == 0f && att.z == 0f && att.w == 0f) att = Quaternion.identity;
            float frontal = Mathf.Clamp01(st.frontal);
            float stall = Mathf.Clamp01(st.stall);
            int n = g.ribs.Length / 2;

            // --- Asimetrik kapanma, 1. geçiş: kapanan taraf yük taşımaz, perde gibi aşağı sarkar ---
            // Seviye toplam açıklığın oranıdır: %50 = merkeze kadar, %80 = merkezi geçip karşı yarıya uzanır.
            float[] hang = new float[g.ribs.Length];
            for (int side = -1; side <= 1; side += 2)
            {
                float c = Mathf.Clamp01(side < 0 ? st.collapseLeft : st.collapseRight);
                if (c <= 0.001f) continue;
                float e0 = 1f - 2f * c;
                int total = g.ribs.Length;
                int first = side > 0 ? 0 : total - 1;
                Vector2 prevOrig = g.ribs[first].q;
                Vector2 prevNew = prevOrig;
                for (int j = 0; j < total; j++)
                {
                    int idx = side > 0 ? j : total - 1 - j;
                    RibFrame r = g.ribs[idx];
                    Vector2 orig = r.q;
                    float pos = ((idx < n) == (side < 0)) ? r.eta : -r.eta;
                    if (pos > e0 && j > 0)
                    {
                        float k = Mathf.Clamp01((pos - e0) / Mathf.Max(1f - e0, 0.05f));
                        float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 1.5f));
                        Vector2 d = orig - prevOrig;
                        float len = d.magnitude;
                        float phi0 = Mathf.Atan2(-d.y, side * d.x);
                        // Hedef: düşeyden biraz içe; uç hava akımıyla dalgalanır.
                        float target = Mathf.Deg2Rad * (104f + 10f * st.pulse * Mathf.Sin(k * 7f));
                        float phi = Mathf.Lerp(phi0, Mathf.Max(phi0, target), w);
                        len *= 1f - 0.22f * w;
                        r.q = prevNew + len * new Vector2(side * Mathf.Cos(phi), -Mathf.Sin(phi));
                        r.n = new Vector2(side * Mathf.Sin(phi), Mathf.Cos(phi));
                        // Sönen kumaş akımla geriye savrulur, burnu aşağı döner, büzülür.
                        r.zB -= (0.95f * k * w + 0.10f * st.pulse * Mathf.Sin(k * 11f + 1f) * w) * g.k;
                        r.theta += Mathf.Deg2Rad * 22f * w;
                        r.chord *= 1f - 0.18f * w;
                        hang[idx] = Mathf.Max(hang[idx], w);
                        g.ribs[idx] = r;
                    }
                    prevOrig = orig;
                    prevNew = g.ribs[idx].q;
                }
            }

            for (int i = 0; i < g.ribs.Length; i++)
            {
                RibFrame r = g.ribs[i];
                bool leftSide = i < n;
                float eta = r.eta;
                float foldU = 0f;
                float foldAng = 0f;
                float deflate = 0f;

                // --- Asimetrik kapanma, 2. geçiş: hücum kenarı 45° hat boyunca alta katlanır ---
                for (int side = -1; side <= 1; side += 2)
                {
                    float c = Mathf.Clamp01(side < 0 ? st.collapseLeft : st.collapseRight);
                    if (c <= 0.001f) continue;
                    float e0 = 1f - 2f * c;
                    float pos = (leftSide == (side < 0)) ? eta : -eta;
                    if (pos <= e0) continue;
                    float distM = (pos - e0) * g.halfSpan;
                    float raw = distM / Mathf.Max(r.chord, 0.05f);
                    const float maxFold = 0.90f;
                    float fu = maxFold * (float)System.Math.Tanh(raw / maxFold);
                    float full = Mathf.SmoothStep(0f, 1f, fu / maxFold);
                    foldU = Mathf.Max(foldU, fu);
                    foldAng = Mathf.Max(foldAng, Mathf.Deg2Rad * Mathf.Lerp(168f, 125f, full));
                    deflate = Mathf.Max(deflate, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fu * 1.5f)));
                    deflate = Mathf.Max(deflate, hang[i]);
                }

                // --- Önden kapanma: orta kısım alta dönüp aşağı çöker, uçlar öne gelip birbirine yaklaşır ---
                if (frontal > 0.001f)
                {
                    float edge = Mathf.Lerp(0.55f, 1.15f, frontal);
                    float cw = 1f - Mathf.SmoothStep(edge - 0.38f, edge, eta);
                    float wave = 1f + 0.16f * Mathf.Sin(eta * 12f + (leftSide ? 0.7f : 2.1f))
                                    + 0.08f * st.pulse * Mathf.Sin(eta * 21f);
                    float ff = (0.20f + 0.55f * frontal) * cw * wave;
                    foldU = Mathf.Max(foldU, Mathf.Clamp(ff, 0f, 0.80f));
                    foldAng = Mathf.Max(foldAng,
                        Mathf.Deg2Rad * 168f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(frontal * 1.8f)));
                    deflate = Mathf.Max(deflate, Mathf.Clamp01(1.05f * frontal) * cw);
                    // At nalı: orta geride ve aşağıda kalır, uçlar öne ve içe gelir.
                    float e2 = eta * eta;
                    r.zB += (2.7f * e2 - 0.30f * (1f - e2)) * frontal * g.k;
                    r.q.x *= 1f - 0.34f * frontal * eta;
                    r.q.y -= 0.85f * frontal * (1f - e2) * (1f - e2) * g.k;
                    r.theta += Mathf.Deg2Rad * 14f * frontal * cw;
                }

                // --- Stol ---
                if (stall > 0.001f)
                {
                    float flap = 0.5f + 0.5f * st.pulse * Mathf.Sin(eta * 9f + st.pulse * 3f);
                    deflate = Mathf.Max(deflate, stall * (0.40f + 0.25f * flap));
                    r.q.x *= 1f - 0.24f * stall * (0.4f + 0.6f * eta);
                    r.zB -= 0.85f * stall * eta * eta * eta * g.k;
                    r.q.y += 0.07f * stall * Mathf.Sin(eta * 31f + st.pulse * 2.5f) * g.k;
                    r.theta -= Mathf.Deg2Rad * 10f * stall;
                    if (eta > 0.72f)
                    {
                        float tip = (eta - 0.72f) / 0.28f;
                        foldU = Mathf.Max(foldU, 0.55f * tip * stall);
                        foldAng = Mathf.Max(foldAng, Mathf.Deg2Rad * 120f * stall * tip);
                    }
                }

                r.foldU = foldU;
                r.foldAng = foldAng;
                r.deflate = deflate;
                r.rot = att;
                g.ribs[i] = r;
            }
        }

        static float EllipseArcLength(float a, float b, float tMax)
        {
            const int steps = 200;
            float sum = 0f;
            float h = tMax / steps;
            for (int i = 0; i <= steps; i++)
            {
                float t = i * h;
                float d = Mathf.Sqrt(a * a * Mathf.Cos(t) * Mathf.Cos(t) + b * b * Mathf.Sin(t) * Mathf.Sin(t));
                float wgt = (i == 0 || i == steps) ? 0.5f : 1f;
                sum += wgt * d;
            }
            return sum * h;
        }

        public WingPhysicalProperties ComputeProperties(float flightWeightKg)
        {
            WingPhysicalProperties p = new WingPhysicalProperties();
            p.sizeName = spec.name;
            p.scaleRatio = spec.scaleRatio;
            p.specFlatAreaM2 = spec.flatAreaM2;
            p.specProjectedAreaM2 = spec.projectedAreaM2;
            p.specFlatSpanM = spec.flatSpanM;
            p.specProjectedSpanM = spec.projectedSpanM;
            p.specRootChordM = spec.rootChordM;
            p.gliderWeightKg = spec.gliderWeightKg;
            p.minFlightWeightKg = spec.minFlightWeightKg;
            p.maxFlightWeightKg = spec.maxFlightWeightKg;
            p.lineLoadLimitKg = spec.lineLoadLimitKg;

            float areaCoef = WingAirfoil.SectionAreaCoefficient();
            float flat = 0f, proj = 0f, vol = 0f;
            Vector3 centroid = Vector3.zero;
            int cells = ribs.Length - 1;
            Vector3[] cellPos = new Vector3[cells];
            float[] cellArea = new float[cells];
            float[] cellVol = new float[cells];
            for (int c = 0; c < cells; c++)
            {
                RibFrame a = ribs[c];
                RibFrame b = ribs[c + 1];
                float ds = Mathf.Abs(b.s - a.s);
                float dx = Mathf.Abs(b.q.x - a.q.x);
                float cm = 0.5f * (a.chord + b.chord);
                cellArea[c] = cm * ds;
                cellVol[c] = areaCoef * 0.5f * (a.chord * a.chord + b.chord * b.chord) * ds;
                flat += cellArea[c];
                proj += cm * dx;
                vol += cellVol[c];
                Vector3 pa = a.Point(0.42f, 0.03f);
                Vector3 pb = b.Point(0.42f, 0.03f);
                cellPos[c] = 0.5f * (pa + pb);
                centroid += cellPos[c] * cellArea[c];
            }
            centroid /= Mathf.Max(flat, 1e-6f);

            p.modelFlatAreaM2 = flat;
            p.modelProjectedAreaM2 = proj;
            p.modelFlatSpanM = 2f * halfSpan;
            p.modelProjectedSpanM = ribs[ribs.Length - 1].q.x - ribs[0].q.x;
            p.modelRootChordM = Enzo3Data.PlanC0 * k;
            p.modelTipChordM = ribs[0].chord;
            p.meanChordM = flat / Mathf.Max(2f * halfSpan, 1e-6f);
            int mid = ribs.Length / 2;
            p.canopyHeightM = ribs[mid].q.y - ribs[0].q.y;
            p.canopyVolumeM3 = vol;
            p.enclosedAirMassKg = vol * AirDensity;
            p.canopyCentroid = centroid;

            float sigma = spec.gliderWeightKg / Mathf.Max(flat, 1e-6f);
            float ip = 0f, iy = 0f, ir = 0f;
            for (int c = 0; c < cells; c++)
            {
                float m = sigma * cellArea[c] + AirDensity * cellVol[c];
                Vector3 r = cellPos[c];
                ip += m * (r.y * r.y + r.z * r.z);
                iy += m * (r.x * r.x + r.z * r.z);
                ir += m * (r.x * r.x + r.y * r.y);
            }
            p.inertiaPitch = ip;
            p.inertiaYaw = iy;
            p.inertiaRoll = ir;

            p.flightWeightKg = flightWeightKg;
            p.wingLoadingFlatKgM2 = flightWeightKg / Mathf.Max(spec.flatAreaM2, 1e-6f);
            p.wingLoadingProjectedKgM2 = flightWeightKg / Mathf.Max(spec.projectedAreaM2, 1e-6f);
            p.withinWeightRange = flightWeightKg >= spec.minFlightWeightKg - 0.01f
                                  && flightWeightKg <= spec.maxFlightWeightKg + 0.01f;
            p.speedTravelMm = Enzo3Data.SpeedTravelMm;
            p.speedBarPitchDeg = speedBarPitchRad * Mathf.Rad2Deg;
            return p;
        }
    }
}
