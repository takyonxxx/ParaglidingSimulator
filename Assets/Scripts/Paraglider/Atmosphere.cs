using System.Collections.Generic;
using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>Bir noktadaki hava durumu.</summary>
    public struct AirSample
    {
        /// <summary>Yatay rüzgâr (m/s, havanın gittiği yön).</summary>
        public Vector3 wind;
        /// <summary>Havanın düşey hızı (m/s, + yukarı): termik + yamaç yükselmesi - lee çöküşü.</summary>
        public float lift;
        /// <summary>Türbülans şiddeti 0..1.</summary>
        public float turbulence;
        /// <summary>Yalnızca termikten gelen düşey hız (m/s).</summary>
        public float thermal;
        /// <summary>En çok katkı veren termiğin AirModel.Thermals içindeki sırası (-1 = yok).</summary>
        public int thermalIndex;
    }

    /// <summary>Yerden kopan bir termik: güneş alan, kuru ya da sırt üstü bir noktadan çıkar, rüzgârla yatar.</summary>
    public class Thermal
    {
        public Vector3 source;
        /// <summary>Çekirdekteki azami tırmanma (m/s), öğle güneşinde.</summary>
        public float strength;
        public float radius;
        public float period;
        public float phase;
        /// <summary>0..1: termiğin o anki canlılığı (termikler doğar ve söner).</summary>
        public float activity;
        public GameObject column;
        public Mesh columnMesh;
        public Material columnMat;
        public Transform cloud;
        public float cloudSize;
        /// <summary>Bulutun o anki gelişmişliği 0..1: termik çalıştıkça yavaşça büyür, sönünce yavaşça dağılır.</summary>
        public float cloudAmount;
        /// <summary>Bulutun tam gelişmiş dikey kalınlığı (m) ve o anki yatay / dikey ölçeği.</summary>
        public float cloudHeight, cloudWide = 1f, cloudTall = 1f;
        /// <summary>Başlangıç termiği: sönmez, pilotun yakınında hep çalışır.</summary>
        public bool pinned;
        /// <summary>Kaynaktaki arazi normali: o anki güneş açısına göre termiğin gücünü belirler.</summary>
        public Vector3 normal = Vector3.up;
        /// <summary>
        /// Güneş ilerledikçe kaynaklar yeniden seçilir. Yeri değişecek termik önce söner (fade 1 -> 0), bulutu
        /// dağılınca yeni kaynağına taşınır ve orada yeniden güçlenir. hasNext yoksa yalnızca söner (o saatte
        /// yeterince güneş almayan kaynak).
        /// </summary>
        public float fade = 1f;
        public bool retiring, hasNext;
        public Vector3 nextSource, nextNormal = Vector3.up;
        public float nextStrength, nextRadius;
        /// <summary>Biçim düzensizliği için tohum.</summary>
        public float seed;
        /// <summary>
        /// Kümülonimbüs gelişmişliği 0..1 (hava durumu ayarından): bulut kule gibi yükselir ve kararır, tabanına
        /// yaklaşan her şeyi içine çeker, en güçlü olduğu yerde altından yağmur çiseler.
        /// </summary>
        public float cb;
        public Renderer cloudRenderer;
        public float cloudShade = -1f;
    }

    /// <summary>
    /// Hava modeli. Ölçüm değil, bilinen kurallara dayanan bir yaklaşımdır:
    ///  - Güneş: enlem 36,54°K (Ölüdeniz), temmuz ortası (deklinasyon +21,5°); yerel güneş öğlesi 13:00.
    ///  - Rüzgâr: yere yakın zayıflar (gradyan), irtifayla artar.
    ///  - Yamaç: rüzgârın çarptığı yamaçta hava yükselir, arkasında (lee) çöker ve türbülans yapar.
    ///  - Termik: güneşe bakan, kuru ve dışbükey (sırt / tepe) yerlerden kopar; rüzgârla yatar;
    ///    çevresinde çöküş halkası vardır; bulut tabanında biter. Güç günün saatine bağlıdır.
    /// </summary>
    public static class AirModel
    {
        public const float LatitudeDeg = 36.54f;     // Ölüdeniz - Babadağ
        /// <summary>Mevsim: temmuz ortası (15 Temmuz'da güneşin deklinasyonu ~+21,5°; ay boyunca +23,1° -> +18,2°).</summary>
        public const float DeclinationDeg = 21.5f;
        public const float SolarNoonHour = 13f;

        /// <summary>Günün saati (ondalık saat). Gerçek zamanla akar.</summary>
        public static float TimeOfDay = 13f;
        /// <summary>"Simülatörü başlat" denince saatin alındığı değer; ayarlardan değiştirilir (varsayılan 13:00).</summary>
        public const float DefaultStartHour = 13f;
        public static float StartHour = DefaultStartHour;
        /// <summary>Rüzgârın estiği yön (derece, kuzeyden saat yönünde; 300 = kuzeybatıdan).</summary>
        /// <summary>
        /// Varsayılan rüzgâr: denizden (batı - güneybatı, 260°). Ölüdeniz'de yaz günü 13:00-14:00 arasında deniz
        /// meltemi eser; 1700 m pisti de bu yöne (265°) bakar.
        /// </summary>
        public const float DefaultWindFromDeg = 260f;
        public static float WindFromDeg = DefaultWindFromDeg;
        public static float WindKmh = 12f;
        /// <summary>
        /// Rüzgâr darbeliliği 0..1 (panel sürgüsü). 0 = düzgün esen rüzgâr; arttıkça rüzgâr hızı saniyeler
        /// içinde sıçrar (darbe) ve düşer (durgunluk), yönü de oynar. Darbeler kanada doğrudan etki eder.
        /// </summary>
        public static float Gustiness = 0.4f;

        /// <summary>
        /// Bir noktadaki anlık rüzgâr: ortalama rüzgâr + dakikalar ölçeğinde yavaş değişim (her zaman) +
        /// saniyeler ölçeğinde darbeler (Gustiness ile). Darbeler yer değiştirdikçe de değişir.
        /// </summary>
        public static Vector3 WindVector(Vector3 p, float agl)
        {
            float t = Time.time;
            float slow = 2f * Mathf.PerlinNoise(t / 45f, 5.1f) - 1f;
            float g1 = Mathf.PerlinNoise(t / 4.2f + p.x * 0.004f, 11.7f + p.z * 0.004f);
            float g2 = 2f * Mathf.PerlinNoise(t / 1.3f + p.x * 0.010f, 31.3f + p.z * 0.010f) - 1f;
            // Çarpık dağılım: çoğu zaman ortalamanın biraz altında, ara sıra sert darbe.
            float gust = (1.9f * g1 * g1 - 0.48f) + 0.40f * g2;
            // Fırtınaya doğru rüzgâr hem güçlenir hem darbelenir (CB'nin önünden gelen sağanak cephesi).
            float storm = Storm;
            float gusty = Mathf.Clamp01(Gustiness + 0.5f * storm);
            float mult = Mathf.Max(0.1f, 1f + 0.22f * slow + 0.80f * gusty * gust) * (1f + 0.45f * storm);
            float wob = (10f + 28f * gusty) * (2f * Mathf.PerlinNoise(t / 30f, 77.7f) - 1f)
                        + 14f * gusty * (2f * Mathf.PerlinNoise(t / 3f + p.z * 0.006f, 91.1f) - 1f);
            float to = (WindFromDeg + 180f + wob) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(to), 0f, Mathf.Cos(to)) * (WindSpeedAt(agl, p.y) * mult);
        }
        public static bool ShowThermals = true;
        /// <summary>
        /// Hava durumu 0..1 (panel sürgüsü): 0 açık gök, 0.25 güzel hava kümülüsü, 0.5 gelişen kümülüs,
        /// 0.75'ten sonra kümülonimbüs, 1 fırtına. Arttıkça bulutlar büyür ve kararır, güneş kapanır, rüzgâr
        /// darbelenir; güçlü termiklerin bulutu CB'ye döner (bulut çekimi, türbülans, altında çisenti).
        /// </summary>
        public static float Weather = 0.25f;
        /// <summary>Kapalılık 0..1: bulut örtüsünün güneşi kesme oranı.</summary>
        public static float Overcast { get { return Mathf.InverseLerp(0.35f, 0.95f, Weather); } }
        /// <summary>Fırtına gelişmişliği 0..1: hava durumu %50'nin üstünde başlar.</summary>
        public static float Storm { get { return Mathf.InverseLerp(0.5f, 1f, Weather); } }

        /// <summary>
        /// Noktadaki yağmur şiddeti 0..1: yalnızca iyice gelişmiş bir CB'nin tabanının altında, ortasına
        /// doğru artar (hafif çisenti).
        /// </summary>
        public static float RainAt(Vector3 p)
        {
            float best = 0f;
            for (int i = 0; i < Thermals.Count; i++)
            {
                Thermal t = Thermals[i];
                if (t.cb < 0.45f || t.cloud == null || t.cloudAmount < 0.3f) continue;
                Vector3 c = t.cloud.position;
                if (p.y > c.y + 120f) continue;
                float a = 0.40f * t.cloudSize * t.cloudWide;
                float dx = p.x - c.x, dz = p.z - c.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > a) continue;
                float r = (t.cb - 0.45f) / 0.55f * Mathf.Clamp01((a - d) / (0.45f * a));
                if (r > best) best = r;
            }
            return best;
        }
        /// <summary>
        /// Hava sertliği 0..1 (panel sürgüsü). 0.5 = normal gün. Termik gücünü (x0.4 .. x1.6) ve türbülansı
        /// (x0 .. x2) birlikte ölçekler. 0.5'in üstünde türbülanslı yerlerde kapanmalar olur.
        /// </summary>
        public static float Intensity = 0.5f;
        public static float ThermalGain { get { return 0.4f + 1.2f * Intensity; } }
        public static float TurbulenceGain { get { return 2f * Intensity; } }
        /// <summary>
        /// Zorluk 0..1: hava sertliği %50'de 0, %100'de 1. %50 ve üstünde türbülans kapanma yapar; zorluk
        /// arttıkça kapanmalar sıklaşır, büyür ve kanadı yeniden açmak güçleşir.
        /// </summary>
        public static float Difficulty { get { return Mathf.InverseLerp(0.5f, 1f, Intensity); } }
        public static bool CollapsesOn { get { return Intensity >= 0.495f; } }
        public static bool VarioSound = true;
        /// <summary>Arka planda hafif rüzgâr sesi (hava hızıyla güçlenir ve tizleşir).</summary>
        public static bool WindSound = true;

        public static readonly List<Thermal> Thermals = new List<Thermal>();

        /// <summary>
        /// Kıyıdaki bulut tabanı (m, deniz seviyesinden). Babadağ zirvesinin (1937 m) üstündedir; öğleden sonra
        /// yükselir: 10:00'da 2500 m, 13:00'te 2800 m, 17:00'de 3200 m. İç kesimlerde daha yüksektir (CloudBaseAt).
        /// </summary>
        public static float CloudBase
        {
            get { return 2500f + 100f * Mathf.Clamp(TimeOfDay - 10f, 0f, 7f); }
        }

        /// <summary>
        /// (x, z) noktasının üstündeki bulut tabanı. Deniz havası nemlidir, taban kıyıda alçaktır; içerilere doğru
        /// hava kurur ve taban yükselir: kıyıdan kuzeydoğuya (iç kesime) doğru ~9 km'de +800 m. Öğleden sonra iç
        /// kesimde 3600-4000 m'ye çıkar (üst sınır 4000 m). Değerler kural olarak seçildi, ölçüm değildir.
        /// </summary>
        public static float CloudBaseAt(float x, float z)
        {
            // İç kesim yönü: kuzeydoğu (deniz batı - güneybatıdadır).
            float inland = Mathf.Clamp01((0.64f * x + 0.77f * z + 3000f) / 9000f);
            return Mathf.Min(4000f, CloudBase + 800f * inland);
        }

        /// <summary>Termik gücünün günün saatine göre çarpanı: 09:30'da başlar, 14:30'da en güçlü, 19:30'da biter.</summary>
        public static float SolarFactor
        {
            get { return Mathf.Clamp01(Mathf.Sin(Mathf.PI * (TimeOfDay - 9.5f) / 10f)); }
        }

        /// <summary>Havanın gittiği yön (birim vektör). +Z kuzey, +X doğu.</summary>
        public static Vector3 WindDir
        {
            get
            {
                float to = (WindFromDeg + 180f) * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(to), 0f, Mathf.Cos(to));
            }
        }

        public static float WindSpeedAt(float agl, float y)
        {
            return WindKmh / 3.6f * (0.55f + 0.45f * Mathf.Clamp01(agl / 250f)) * (1f + 0.25f * Mathf.Clamp01(y / 2000f));
        }

        /// <summary>Güneşin yönü (yerden güneşe doğru birim vektör) ve yükseklik açısının sinüsü.</summary>
        public static Vector3 SunDirection(float hour, out float sinElevation)
        {
            float h = (hour - SolarNoonHour) * 15f * Mathf.Deg2Rad;
            float lat = LatitudeDeg * Mathf.Deg2Rad;
            float dec = DeclinationDeg * Mathf.Deg2Rad;
            float sinEl = Mathf.Sin(lat) * Mathf.Sin(dec) + Mathf.Cos(lat) * Mathf.Cos(dec) * Mathf.Cos(h);
            float el = Mathf.Asin(Mathf.Clamp(sinEl, -1f, 1f));
            float ax = -Mathf.Sin(h) * Mathf.Cos(dec);
            float ay = (Mathf.Sin(dec) - sinEl * Mathf.Sin(lat)) / Mathf.Cos(lat);
            float az = Mathf.Atan2(ax, ay);
            sinElevation = sinEl;
            float ce = Mathf.Cos(el);
            return new Vector3(Mathf.Sin(az) * ce, Mathf.Sin(el), Mathf.Cos(az) * ce);
        }

        /// <summary>Termik ekseninin, kaynağın zrel metre üstündeki rüzgâr altı kayması (m).</summary>
        public static float Lean(Thermal t, float zrel)
        {
            return (WindKmh / 3.6f) * zrel / CoreClimb(t);
        }

        /// <summary>Termik çekirdeğindeki havanın tipik yükselme hızı (m/s); sütunun yatıklığını belirler.</summary>
        public static float CoreClimb(Thermal t)
        {
            return Mathf.Max(1.5f, 0.9f * t.strength);
        }

        /// <summary>
        /// Termiğin zrel yüksekliğindeki yarıçapı. Düzgün bir boru değildir: yerde geniş bir toplanma
        /// alanı, ortada daralma, yukarı doğru genişleme ve bulut tabanında mantar gibi açılma; ayrıca
        /// yükseklik boyunca düzensiz şişip daralır.
        /// </summary>
        public static float RadiusAt(Thermal t, float zrel)
        {
            float top = Mathf.Max(200f, CloudBaseAt(t.source.x, t.source.z) - t.source.y);
            float f = Mathf.Clamp01(zrel / top);
            // Bulut tabanına yaklaşırken termik yayılır ve bulutun altını kaplar.
            float bulge = Mathf.Clamp01((f - 0.70f) / 0.30f);
            float r = t.radius * (0.70f + 0.45f * f + 0.60f * Mathf.Exp(-zrel / 140f) + 1.55f * bulge * bulge);
            return r * (0.85f + 0.30f * Mathf.PerlinNoise(zrel * 0.006f, t.seed + 9.1f));
        }

        /// <summary>Termik ekseninin zrel yüksekliğindeki yeri: rüzgârla yatar ve hafifçe kıvrılır.</summary>
        public static Vector3 Center(Thermal t, float zrel)
        {
            Vector3 dir = WindDir;
            Vector3 perp = new Vector3(dir.z, 0f, -dir.x);
            float k = Mathf.Clamp01(zrel / 200f);
            float side = t.radius * 0.45f * k * (2f * Mathf.PerlinNoise(zrel * 0.0035f, t.seed) - 1f);
            float along = t.radius * 0.30f * k * (2f * Mathf.PerlinNoise(zrel * 0.0030f, t.seed + 33.3f) - 1f);
            return t.source + dir * (Lean(t, zrel) + along) + perp * side + Vector3.up * zrel;
        }

        /// <summary>
        /// Noktanın bulut içinde olma derecesi 0..1 (0 = açık hava, 1 = bulutun derininde). Bulut, termiğin
        /// tepesinde düz tabanlı bir kubbe olarak düşünülür.
        /// </summary>
        public static float CloudDensity(Vector3 p)
        {
            float best = 0f;
            for (int i = 0; i < Thermals.Count; i++)
            {
                Thermal t = Thermals[i];
                if (t.cloud == null || t.cloudAmount < 0.05f) continue;
                Vector3 c = t.cloud.position;
                float dy = p.y - c.y;
                float hgt = t.cloudHeight * t.cloudTall;
                if (dy < 0f || dy > hgt) continue;
                float a = 0.46f * t.cloudSize * t.cloudWide;
                float dx = p.x - c.x, dz = p.z - c.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                // Kubbe: yükseldikçe daralır.
                a *= Mathf.Sqrt(Mathf.Clamp01(1f - 0.8f * dy / Mathf.Max(hgt, 1f)));
                if (d > a) continue;
                float dens = Mathf.Clamp01(dy / 45f) * Mathf.Clamp01((a - d) / 80f);
                if (dens > best) best = dens;
            }
            return best;
        }

        public static AirSample Sample(Vector3 p)
        {
            AirSample s = new AirSample();
            float ground = SimEnvironment.Height(p.x, p.z);
            float agl = Mathf.Max(0f, p.y - ground);
            Vector3 dir = WindDir;
            s.wind = WindVector(p, agl);

            // --- Yamaç yükselmesi ve lee ---
            const float e = 45f;
            float hx = (SimEnvironment.Height(p.x + e, p.z) - SimEnvironment.Height(p.x - e, p.z)) / (2f * e);
            float hz = (SimEnvironment.Height(p.x, p.z + e) - SimEnvironment.Height(p.x, p.z - e)) / (2f * e);
            float along = hx * dir.x + hz * dir.z;             // + = arazi rüzgârın gittiği yönde yükseliyor
            float fullWind = WindKmh / 3.6f;
            float ridge = along * fullWind * 1.15f * Mathf.Exp(-agl / 220f);
            // Lee izi sırtın rüzgâr altına doğru uzar: 300 m rüzgâr üstündeki eğime de bak.
            float ux = p.x - dir.x * 300f, uz = p.z - dir.z * 300f;
            float uhx = (SimEnvironment.Height(ux + e, uz) - SimEnvironment.Height(ux - e, uz)) / (2f * e);
            float uhz = (SimEnvironment.Height(ux, uz + e) - SimEnvironment.Height(ux, uz - e)) / (2f * e);
            float upAlong = uhx * dir.x + uhz * dir.z;
            float windK = Mathf.Clamp01(WindKmh / 25f);
            float lee = Mathf.Max(Mathf.Clamp01(-along * 3f), 0.7f * Mathf.Clamp01(-upAlong * 3f)) * Mathf.Exp(-agl / 320f);
            if (upAlong < 0f) ridge += upAlong * fullWind * 0.5f * Mathf.Exp(-agl / 320f);
            s.lift = ridge;
            float turb = lee * (0.35f + 0.9f * windK) * windK * 2.2f;
            // Mekanik türbülans: darbeli ve güçlü rüzgâr yere yakın havayı karıştırır.
            turb += 0.45f * Gustiness * windK * (0.35f + 0.65f * Mathf.Exp(-agl / 350f));

            // --- Termikler ---
            float solar = SolarFactor;
            float cloudBase = CloudBase;
            float th = 0f;
            float gain = ThermalGain;
            float bestContrib = 0.3f;
            s.thermalIndex = -1;
            float drag = 0f;       // termik içindeki havanın rüzgâra göre geride kalma oranı
            if (solar > 0.01f)
            {
                for (int i = 0; i < Thermals.Count; i++)
                {
                    Thermal t = Thermals[i];
                    if (t.activity < 0.02f) continue;
                    float zrel = p.y - t.source.y;
                    if (zrel < 0f) continue;
                    float top = Mathf.Max(200f, AirModel.CloudBaseAt(t.source.x, t.source.z) - t.source.y);
                    // Kaldırma bulut tabanında bitmez: bulutun içinde, kalınlığının büyük kısmı boyunca zayıflayarak sürer.
                    float inCloud = Mathf.Max(150f, 0.8f * t.cloudHeight * t.cloudTall);
                    if (zrel > top + inCloud) continue;
                    Vector3 axis = Center(t, zrel);
                    float dx = p.x - axis.x;
                    float dz = p.z - axis.z;
                    float r = RadiusAt(t, zrel);
                    // Bulut çekimi: CB'nin tabanına yaklaştıkça (son 600 m) yükselme zayıflamaz, güçlenir ve
                    // çok daha geniş bir alanı kaplar; bulutun içinde de sürer. Çıkmak için erken kaçmak gerekir.
                    float cb = t.cb;
                    float nearBase = zrel > top ? Mathf.Clamp01(1f - (zrel - top) / inCloud) : Mathf.Clamp01(1f - (top - zrel) / 600f);
                    r *= 1f + 1.4f * cb * nearBase;
                    float d2 = dx * dx + dz * dz;
                    if (d2 > 9f * r * r) continue;
                    float d = Mathf.Sqrt(d2);
                    // Yerden kopuş: ilk 120 m'de güçlenir; bulut tabanında söner.
                    float shape = Mathf.Clamp01(zrel / 120f);
                    if (zrel > top) shape *= 0.9f * Mathf.Clamp01(1f - (zrel - top) / inCloud);
                    else shape *= 0.75f + 0.25f * Mathf.Clamp01((top - zrel) / 300f) + 0.15f * Mathf.Clamp01(1f - (top - zrel) / 200f);
                    shape *= 1f + 0.6f * cb;
                    shape += 1.5f * cb * nearBase * nearBase;
                    float w0 = t.strength * solar * t.activity * shape * gain;
                    float q = d / r;
                    // Çekirdek düz tepeli: ortada geniş ve düzgün bir yükselme, kenarda hızlı düşüş.
                    float core = Mathf.Exp(-q * q * q);
                    // Termik havası yerden gelir ve çevredeki rüzgârdan yavaş sürüklenir; bu yüzden içinde
                    // dönen kanat sütunla birlikte yükselir, rüzgâr altından dışarı düşmez.
                    drag = Mathf.Max(drag, core * t.activity * 1.05f / CoreClimb(t));
                    float ring = (q - 1.9f) / 0.6f;
                    float contrib = w0 * (core - 0.22f * Mathf.Exp(-ring * ring));
                    th += contrib;
                    if (contrib > bestContrib) { bestContrib = contrib; s.thermalIndex = i; }
                    // Türbülans çekirdekte değil, termiğin dış kenarındadır (yükselen ve çöken havanın sınırı).
                    float edge = (q - 1.3f) / 0.30f;
                    turb += 0.07f * w0 * Mathf.Exp(-edge * edge);
                    // CB'nin çekim bölgesi çalkantılıdır.
                    turb += 0.22f * cb * nearBase * core;
                }
            }
            s.wind *= 1f - Mathf.Clamp(drag, 0f, 0.6f);
            s.thermal = th;
            s.lift += th;
            s.turbulence = Mathf.Clamp01((0.05f + 0.07f * solar + turb + 0.18f * Storm) * TurbulenceGain);
            return s;
        }
    }

    /// <summary>
    /// Gökyüzü ve hava: güneşi saate göre yerleştirir, termikleri araziden üretir, termik sütunlarını
    /// (saydam kırmızı) ve kümülüs bulutlarını çizer, vario sesini üretir.
    /// </summary>
    public class Atmosphere : MonoBehaviour
    {
        public static Atmosphere Instance { get; private set; }

        Light _sun;
        Material _sky;
        Material _cloudMat, _cloudBaseMat, _cloudHaloMat;
        readonly List<Transform> _extraClouds = new List<Transform>();
        readonly List<Transform> _driftClouds = new List<Transform>();
        readonly List<float> _driftSize = new List<float>();
        // Bulut gölgeleri: gölgelendiricilere verilen en yakın bulutlar (x, taban, z, yarıçap).
        const int ShadowClouds = 64;
        readonly Vector4[] _shadowClouds = new Vector4[ShadowClouds];
        readonly List<Vector4> _shadowAll = new List<Vector4>(96);
        static Vector3 _shadowRef;
        static readonly System.Comparison<Vector4> ShadowNearer = (a, b) =>
        {
            float da = (a.x - _shadowRef.x) * (a.x - _shadowRef.x) + (a.z - _shadowRef.z) * (a.z - _shadowRef.z);
            float db = (b.x - _shadowRef.x) * (b.x - _shadowRef.x) + (b.z - _shadowRef.z) * (b.z - _shadowRef.z);
            return da.CompareTo(db);
        };
        float _shadowT;

        /// <summary>
        /// Görünen bulutların (termik bulutları ve sürüklenen kümülüsler) yerini ve yarıçapını arazi ve deniz
        /// gölgelendiricilerine verir; gölge gerçekten bulutun altına (güneş açısına göre kaymış) düşer.
        /// Dizi kameraya yakından uzağa sıralıdır; 64'ten fazlası (ve mobilde 24'ten fazlası) atlanır.
        /// </summary>
        void UpdateCloudShadows()
        {
            _shadowT -= Time.deltaTime;
            if (_shadowT > 0f) return;
            _shadowT = 0.1f;
            _shadowAll.Clear();
            for (int i = 0; i < AirModel.Thermals.Count; i++)
            {
                Thermal t = AirModel.Thermals[i];
                if (t.cloud == null || !t.cloud.gameObject.activeSelf || t.cloudAmount < 0.08f) continue;
                Vector3 c = t.cloud.position;
                _shadowAll.Add(new Vector4(c.x, c.y, c.z, 0.46f * t.cloudSize * t.cloudWide));
            }
            for (int i = 0; i < _driftClouds.Count && i < _driftSize.Count; i++)
            {
                Transform d = _driftClouds[i];
                if (d == null || !d.gameObject.activeSelf) continue;
                float r = 0.46f * _driftSize[i] * d.localScale.x;
                if (r < 20f) continue;
                Vector3 c = d.position;
                _shadowAll.Add(new Vector4(c.x, c.y, c.z, r));
            }
            Camera cam = Camera.main;
            _shadowRef = cam != null ? cam.transform.position : Vector3.zero;
            _shadowAll.Sort(ShadowNearer);
            for (int i = 0; i < ShadowClouds; i++)
                _shadowClouds[i] = i < _shadowAll.Count ? _shadowAll[i] : Vector4.zero;
            Shader.SetGlobalVectorArray("_PgClouds", _shadowClouds);
        }
        Vector3 _cloudOffset;
        float _lastWindDeg = -999f, _lastWindKmh = -999f, _lastBase = -999f;
        float _giTimer, _rebuildTimer;
        FlightSim _sim;
        VarioAudio _vario;

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            SetupSun();
            BuildThermals(false);
            BuildClouds();
            SetupVario();
            UpdateSun(true);
        }

        void SetupSun()
        {
            _sun = RenderSettings.sun;
            if (_sun == null)
            {
                Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                    if (lights[i].type == LightType.Directional) { _sun = lights[i]; break; }
            }
            if (_sun == null)
            {
                GameObject go = new GameObject("Sun");
                _sun = go.AddComponent<Light>();
                _sun.type = LightType.Directional;
                _sun.shadows = LightShadows.Soft;
            }
            RenderSettings.sun = _sun;
            Material sky = RenderSettings.skybox;
            // Kendi gökyüzümüz: tepede mavi, ufukta ve ufkun altında tam olarak pus rengi (_PgHaze). Arazi ve deniz
            // de uzakta aynı renge solduğu için ufukta renk bandı kalmaz. (Unity'nin hazır gökyüzü ufku kendi
            // saçılım hesabıyla sarı-yeşile boyuyordu.) Gölgelendirici yoksa eski gökyüzüne düşülür.
            Shader ownSky = Resources.Load<Shader>("Paraglider/Sky");
            if (ownSky == null) ownSky = Shader.Find("ParaglidingSim/Sky");
            if (ownSky != null && ownSky.isSupported)
            {
                _sky = new Material(ownSky);
                RenderSettings.skybox = _sky;
            }
            else if (sky != null)
            {
                _sky = new Material(sky);
                // Daha gerçekçi güneş: küçük, parlak disk ve çevresinde yumuşak hale.
                if (_sky.HasProperty("_SunSize")) _sky.SetFloat("_SunSize", 0.034f);
                if (_sky.HasProperty("_SunSizeConvergence")) _sky.SetFloat("_SunSizeConvergence", 4.5f);
                // Ufuk altı pus rengindedir: uzaktaki arazi de aynı renge solduğu için ufuk çizgisi yumuşar.
                if (_sky.HasProperty("_SkyTint")) _sky.SetColor("_SkyTint", ClearSkyTint);
                if (_sky.HasProperty("_GroundColor")) _sky.SetColor("_GroundColor", SimEnvironment.HazeColor);
                RenderSettings.skybox = _sky;
            }
        }

        // Açık havada gök: doygun mavi. Kapalı havada griye döner.
        static readonly Color ClearSkyTint = new Color(0.32f, 0.50f, 0.78f);
        static readonly Color StormSkyTint = new Color(0.52f, 0.55f, 0.60f);
        // Kendi gökyüzü gölgelendiricimizin tepe rengi (_PgZenith).
        static readonly Color ClearZenith = new Color(0.20f, 0.42f, 0.80f);
        static readonly Color StormZenith = new Color(0.40f, 0.43f, 0.48f);

        GameObject _sunDisc;
        Material _sunDiscMat;
        bool _sunDiscTried;

        /// <summary>
        /// Sarı güneş diski ve halesi: kameranın çok uzağında, güneş yönünde duran, kameraya dönük dörtgen.
        /// Gökyüzünün kendi (bembeyaz) diski kapatılır. Kapalı havada söner.
        /// </summary>
        void UpdateSunDisc(Vector3 dir, float sinEl, float over)
        {
            if (!_sunDiscTried)
            {
                _sunDiscTried = true;
                Shader sh = Resources.Load<Shader>("Paraglider/SunDisc");
                if (sh == null) sh = Shader.Find("ParaglidingSim/SunDisc");
                if (sh != null && sh.isSupported)
                {
                    _sunDiscMat = new Material(sh);
                    Mesh m = new Mesh();
                    m.name = "SunDisc";
                    m.vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(1f, -1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(-1f, 1f, 0f) };
                    m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
                    m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                    m.RecalculateBounds();
                    _sunDisc = new GameObject("SunDisc");
                    _sunDisc.AddComponent<MeshFilter>().sharedMesh = m;
                    MeshRenderer mr = _sunDisc.AddComponent<MeshRenderer>();
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mr.sharedMaterial = _sunDiscMat;
                    if (_sky != null && _sky.HasProperty("_SunSize")) _sky.SetFloat("_SunSize", 0f);
                }
            }
            Camera cam = Camera.main;
            if (_sunDisc == null || cam == null) return;
            const float far = 9000f;
            _sunDisc.transform.position = cam.transform.position + dir.normalized * far;
            _sunDisc.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            _sunDisc.transform.localScale = Vector3.one * far * 0.16f;       // disk ~1.2 derece, hale ~9 derece
            float low = 1f - Mathf.Clamp01(sinEl * 2.4f);
            _sunDiscMat.SetColor("_Color", Color.Lerp(new Color(1f, 0.87f, 0.36f), new Color(1f, 0.50f, 0.18f), low));
            _sunDiscMat.SetColor("_Glow", Color.Lerp(new Color(1f, 0.82f, 0.48f), new Color(1f, 0.55f, 0.30f), low));
            _sunDiscMat.SetFloat("_Power", Mathf.Clamp01(sinEl * 12f + 0.3f) * (1f - 0.9f * over));
        }

        void UpdateSun(bool force)
        {
            float sinEl;
            Vector3 dir = AirModel.SunDirection(AirModel.TimeOfDay, out sinEl);
            Shader.SetGlobalVector("_PgSunDir", new Vector4(dir.x, Mathf.Max(dir.y, 0.05f), dir.z, 0f));
            // Pus ve yer ışığı güneşle birlikte değişir: alçak güneşte pus ısınır ve kararır.
            float dayK = Mathf.Clamp01(sinEl * 1.8f);
            float over = AirModel.Overcast;
            Color haze = Color.Lerp(new Color(0.80f, 0.55f, 0.40f), SimEnvironment.HazeColor, Mathf.Clamp01(sinEl * 2.6f))
                         * Mathf.Lerp(0.35f, 1f, dayK);
            // Kapalı havada pus grileşir ve kararır; güneş ışığı bulut örtüsünden süzülerek zayıflar.
            haze = Color.Lerp(haze, new Color(0.56f, 0.59f, 0.64f) * Mathf.Lerp(0.35f, 1f, dayK), 0.85f * over);
            Shader.SetGlobalColor("_PgHaze", haze);
            Shader.SetGlobalColor("_PgZenith", Color.Lerp(ClearZenith, StormZenith, 0.9f * over) * Mathf.Lerp(0.10f, 1f, dayK));
            Shader.SetGlobalFloat("_PgSunLight", Mathf.Lerp(0.15f, 1f, dayK) * (1f - 0.60f * over));
            Shader.SetGlobalFloat("_PgCloudCover", over);
            if (_sky != null && _sky.HasProperty("_GroundColor")) _sky.SetColor("_GroundColor", haze);
            if (_sun != null)
            {
                Vector3 d = dir;
                if (d.y < 0.02f) { d.y = 0.02f; d.Normalize(); }
                _sun.transform.rotation = Quaternion.LookRotation(-d, Vector3.up);
                float k = Mathf.Clamp01(sinEl * 1.8f);
                _sun.intensity = Mathf.Lerp(0.15f, 1.45f, k) * (1f - 0.65f * over);
                // Işık rengi beyaza yakın kalır: gökyüzü gölgelendiricisi bu rengi saçılımla çarptığı için sarı
                // ışık ufku yeşile boyar. Güneşin sarı diski ayrı çizilir (SunDisc).
                _sun.color = Color.Lerp(new Color(1f, 0.58f, 0.32f), new Color(1f, 0.97f, 0.90f), Mathf.Clamp01(sinEl * 2.4f));
                UpdateSunDisc(dir, sinEl, over);
                if (_sky != null)
                {
                    if (_sky.HasProperty("_Exposure")) _sky.SetFloat("_Exposure", Mathf.Lerp(0.55f, 1.20f, k) * (1f - 0.45f * over));
                    if (_sky.HasProperty("_AtmosphereThickness"))
                        _sky.SetFloat("_AtmosphereThickness", Mathf.Lerp(1.6f, 0.98f, Mathf.Clamp01(sinEl * 2f)));
                    if (_sky.HasProperty("_SkyTint")) _sky.SetColor("_SkyTint", Color.Lerp(ClearSkyTint, StormSkyTint, over));
                }
            }
            _giTimer -= Time.deltaTime;
            if (force || _giTimer <= 0f)
            {
                _giTimer = 8f;
                DynamicGI.UpdateEnvironment();
            }
        }

        // ------------------------------------------------------------------ termikler

        static float Convexity(float x, float z)
        {
            const float e2 = 180f;
            float h = SimEnvironment.Height(x, z);
            float around = 0.25f * (SimEnvironment.Height(x + e2, z) + SimEnvironment.Height(x - e2, z)
                                    + SimEnvironment.Height(x, z + e2) + SimEnvironment.Height(x, z - e2));
            return Mathf.Clamp((h - around) / 25f, -1f, 1f);
        }

        /// <summary>Yüzey türünün değiştiği sınır (kuru-yeşil, orman-açıklık): termiği koparan çizgiler.</summary>
        static float SurfaceEdge(float x, float z)
        {
            const float e = 110f;
            float dry = Mathf.Abs(SimEnvironment.Dryness(x + e, z) - SimEnvironment.Dryness(x - e, z))
                        + Mathf.Abs(SimEnvironment.Dryness(x, z + e) - SimEnvironment.Dryness(x, z - e));
            float forest = Mathf.Abs(SimEnvironment.ForestAt(x + e, z) - SimEnvironment.ForestAt(x - e, z))
                           + Mathf.Abs(SimEnvironment.ForestAt(x, z + e) - SimEnvironment.ForestAt(x, z - e));
            return Mathf.Clamp01(0.6f * dry + 0.6f * forest);
        }

        /// <summary>
        /// Termik kaynaklarını araziden seçer. İki aşama vardır, gerçekte olduğu gibi:
        ///  1) Toplayıcı: havanın ısındığı yer. Güneşi dik alan, kuru (kahverengi / bozkır, köy) yüzey iyi
        ///     ısınır; yeşil-nemli yüzey ve orman ısıyı buharlaşmaya harcar. Rüzgârdan korunan yerler
        ///     (rüzgâr altı yamaç, çukur, ağaçlarla çevrili açıklık) ısınan havayı tutar ve biriktirir;
        ///     rüzgâra açık yerde hava ısınamadan süpürülür.
        ///  2) Tetik: biriken sıcak havanın yerden koptuğu nokta. Sıcak hava rüzgârla ve yamaç yukarı
        ///     sürüklenir; bir sırt hattında, tepede ya da yüzeyin değiştiği sınırda (kuru-yeşil, orman
        ///     kenarı) kopar. Termiğin kaynağı bu tetik noktasıdır; gücü toplayıcıya bağlıdır.
        /// Seçim açılıştaki rüzgâr yönüne göre yapılır.
        /// </summary>
        void BuildThermals(bool live)
        {
            // live: uçuş sırasında güneş ilerlediği için yeniden seçim. Adaylar aynı noktalardır (aynı tohum); yalnızca
            // güneşlenmeleri, dolayısıyla puanları değişir. Sonuç eldeki termiklerle yumuşakça birleştirilir.
            if (!live) AirModel.Thermals.Clear();
            List<Thermal> picked = new List<Thermal>();
            System.Random rng = new System.Random(4217);
            float half = SimEnvironment.TerrainSize * 0.5f - 500f;
            float sinEl;
            // Kaynaklar simülasyonun o anki saatindeki güneşe göre seçilir (açılışta 13:00 = güneş tam güneyde, en
            // yüksekte). Eskiden saatten bağımsız, sabit 14:00 güneşi kullanılıyordu. Saat sonradan değişirse yerler
            // yeniden seçilmez; her termiğin gücü yamacının o anki güneşi ne kadar dik aldığına göre değişir (Update).
            Vector3 sun = AirModel.SunDirection(Mathf.Clamp(AirModel.TimeOfDay, 9f, 17f), out sinEl);
            Vector3 wind = AirModel.WindDir;
            float windK = Mathf.Clamp01(AirModel.WindKmh / 20f);
            const int candidates = 1400;
            List<Vector4> list = new List<Vector4>(candidates);    // tetik x, tetik z, puan, tetik yüksekliği
            List<Vector3> normals = new List<Vector3>(candidates);
            List<Vector4> info = new List<Vector4>(candidates);    // güneşlenme, kuruluk, korunma, tetik
            float sumIns = 0f, sumDry = 0f, sumForest = 0f;
            for (int i = 0; i < candidates; i++)
            {
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * half;
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * half;
                const float e = 60f;
                float hxp = SimEnvironment.Height(x + e, z), hxm = SimEnvironment.Height(x - e, z);
                float hzp = SimEnvironment.Height(x, z + e), hzm = SimEnvironment.Height(x, z - e);
                float gx = (hxp - hxm) / (2f * e), gz = (hzp - hzm) / (2f * e);
                Vector3 n = new Vector3(-gx, 1f, -gz).normalized;
                float insolation = Mathf.Clamp01(Vector3.Dot(n, sun));
                float dry = SimEnvironment.Dryness(x, z);
                float forest = SimEnvironment.ForestAt(x, z);
                float convex = Convexity(x, z);
                // Köy: koyu çatılar, taş ve toprak; çevresinden sıcak ve kurudur.
                float village = 0f;
                for (int v = 0; v < SimEnvironment.VillageCentres.Count; v++)
                {
                    Vector3 vc = SimEnvironment.VillageCentres[v];
                    float d2 = (vc.x - x) * (vc.x - x) + (vc.z - z) * (vc.z - z);
                    if (d2 < 300f * 300f) village = Mathf.Max(village, 1f - Mathf.Sqrt(d2) / 300f);
                }
                // Rüzgârdan korunma: rüzgâr altı yamaç (arazi rüzgârın gittiği yönde alçalıyor), çukur ve
                // ağaçlarla çevrili açıklık (kendisi ormansız, çevresi ormanlı).
                float along = gx * wind.x + gz * wind.z;
                float lee = Mathf.Clamp01(-along * 3.5f);
                float bowl = Mathf.Clamp01(-convex);
                float around = 0.25f * (SimEnvironment.ForestAt(x + 140f, z) + SimEnvironment.ForestAt(x - 140f, z)
                                        + SimEnvironment.ForestAt(x, z + 140f) + SimEnvironment.ForestAt(x, z - 140f));
                float clearing = Mathf.Clamp01(around - forest);
                float shelter = Mathf.Clamp01(0.6f * lee + 0.4f * bowl + 0.7f * clearing);
                float exposed = Mathf.Clamp01(along * 3.5f) * Mathf.Clamp01(convex);      // rüzgâra açık sırt yüzü
                float surface = Mathf.Max(0.30f + 0.70f * dry, 0.85f * village) * (1f - 0.65f * forest);
                // Su güneşte ısınmaz (ısıyı derine taşır, buharlaşır): göl üstünden termik kopmaz.
                if (SimEnvironment.WaterDepth(x, z) > 0f) surface *= 0.04f;
                float collector = insolation * surface * (1f + windK * (0.45f * shelter - 0.35f * exposed)) + 0.15f * village;

                // Tetik araması: sıcak hava rüzgârla ve yamaç yukarı sürüklenir; yol üstündeki en belirgin
                // sırt / sınır noktasında kopar.
                Vector3 drift = new Vector3(wind.x * (0.3f + 0.7f * windK) + gx * 2.2f, 0f, wind.z * (0.3f + 0.7f * windK) + gz * 2.2f);
                if (drift.sqrMagnitude < 1e-4f) drift = new Vector3(wind.x, 0f, wind.z);
                drift.Normalize();
                float tx = x, tz = z;
                float bestTrig = Mathf.Max(0f, convex) + SurfaceEdge(x, z);
                for (int k = 1; k <= 8; k++)
                {
                    float px = x + drift.x * 55f * k, pz = z + drift.z * 55f * k;
                    if (Mathf.Abs(px) > half || Mathf.Abs(pz) > half) break;
                    float trig = Mathf.Max(0f, Convexity(px, pz)) + SurfaceEdge(px, pz) - 0.04f * k;
                    if (trig > bestTrig + 0.05f) { bestTrig = trig; tx = px; tz = pz; }
                }
                float score = collector * (0.75f + 0.35f * Mathf.Clamp01(bestTrig)) + 0.05f * (float)rng.NextDouble();
                list.Add(new Vector4(tx, tz, score, SimEnvironment.Height(tx, tz)));
                normals.Add(n);
                info.Add(new Vector4(insolation, dry, shelter, bestTrig));
                sumIns += insolation; sumDry += dry; sumForest += forest;
            }
            int[] order = new int[list.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            System.Array.Sort(order, (a, b) => list[b].z.CompareTo(list[a].z));
            const float minSpacing = 750f;
            const int maxThermals = 46;
            float best = list[order[0]].z, worst = list[order[Mathf.Min(list.Count - 1, 400)]].z;
            float selIns = 0f, selDry = 0f, selShelter = 0f, selTrig = 0f;
            for (int i = 0; i < list.Count && picked.Count < maxThermals; i++)
            {
                Vector4 c = list[order[i]];
                bool ok = true;
                for (int j = 0; j < picked.Count; j++)
                {
                    Vector3 s = picked[j].source;
                    float dx = s.x - c.x, dz = s.z - c.y;
                    if (dx * dx + dz * dz < minSpacing * minSpacing) { ok = false; break; }
                }
                if (!ok) continue;
                Thermal t = new Thermal();
                t.source = new Vector3(c.x, c.w, c.y);
                float q = Mathf.InverseLerp(worst, best, c.z);
                t.strength = Mathf.Lerp(2.4f, 5.2f, q) * (0.85f + 0.3f * (float)rng.NextDouble());
                // Çoğu termik dar (75-135 m), yaklaşık dörtte biri geniş ve rahat dönülen türdendir (160-260 m).
                t.radius = rng.NextDouble() < 0.27 ? Mathf.Lerp(160f, 260f, (float)rng.NextDouble())
                                                   : Mathf.Lerp(75f, 135f, (float)rng.NextDouble());
                t.period = Mathf.Lerp(900f, 1500f, (float)rng.NextDouble());
                t.phase = (float)rng.NextDouble();
                t.activity = 1f;
                t.normal = normals[order[i]];
                t.seed = (float)rng.NextDouble() * 100f;
                picked.Add(t);
                Vector4 inf = info[order[i]];
                selIns += inf.x; selDry += inf.y; selShelter += inf.z; selTrig += inf.w;
            }
            int nSel = Mathf.Max(1, picked.Count);
            // Denetim özeti: seçilen kaynakların, rastgele arazi noktalarının ortalamasına göre nerede durduğu.
            SourceReport = L.T("Termik kaynakları: ") + picked.Count + " / " + candidates + L.T(" aday")
                           + L.T(" | güneşlenme ") + (selIns / nSel).ToString("F2") + L.T(" (arazi ort. ") + (sumIns / candidates).ToString("F2") + ")"
                           + L.T(" | kuruluk ") + (selDry / nSel).ToString("F2") + L.T(" (arazi ort. ") + (sumDry / candidates).ToString("F2") + ")"
                           + L.T(" | korunma ") + (selShelter / nSel).ToString("F2")
                           + L.T(" | tetik ") + (selTrig / nSel).ToString("F2")
                           + L.T(" | arazi orman ort. ") + (sumForest / candidates).ToString("F2")
                           + (SimEnvironment.RealLandCover ? " | yuzey: uydu goruntusu" : " | yuzey: uretilmis kurallar")
                           + " | gunes saati " + Mathf.Clamp(AirModel.TimeOfDay, 9f, 17f).ToString("F1");
            Debug.Log(SourceReport);
            if (live) MergeThermals(picked);
            else AirModel.Thermals.AddRange(picked);
            _selHour = AirModel.TimeOfDay;
        }

        /// <summary>Kaynakların en son seçildiği saat; güneş 15 dakika ilerleyince yeniden seçilir.</summary>
        float _selHour = -99f;

        /// <summary>
        /// Yeni seçimi eldeki termiklerle birleştirir. Yeri (200 m içinde) aynı kalan termik yerinde kalır, gücü yeni
        /// güneşlenmeye yaklaşır. Artık seçilmeyen termik söner ve boşta kalan yeni bir kaynağa taşınır; fazladan
        /// kaynak varsa yeni termik doğar. Hiçbir termik çalışırken yer değiştirmez.
        /// </summary>
        void MergeThermals(List<Thermal> picked)
        {
            List<Thermal> cur = AirModel.Thermals;
            bool[] used = new bool[picked.Count];
            List<Thermal> free = new List<Thermal>();
            for (int i = 0; i < cur.Count; i++)
            {
                Thermal t = cur[i];
                Vector3 at = t.hasNext ? t.nextSource : t.source;
                int best = -1;
                float bestD = 200f * 200f;
                for (int j = 0; j < picked.Count; j++)
                {
                    if (used[j]) continue;
                    float dx = picked[j].source.x - at.x, dz = picked[j].source.z - at.z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < bestD) { bestD = d2; best = j; }
                }
                if (best >= 0)
                {
                    used[best] = true;
                    if (t.hasNext) t.nextStrength = picked[best].strength;
                    else
                    {
                        t.strength = Mathf.Lerp(t.strength, picked[best].strength, 0.5f);
                        t.normal = picked[best].normal;
                        t.retiring = false;
                    }
                }
                else if (!t.pinned) free.Add(t);
            }
            int f = 0;
            System.Random rng = new System.Random(7001 + cur.Count);
            for (int j = 0; j < picked.Count; j++)
            {
                if (used[j]) continue;
                Thermal src = picked[j];
                if (f < free.Count)
                {
                    Thermal t = free[f++];
                    t.retiring = true;
                    t.hasNext = true;
                    t.nextSource = src.source;
                    t.nextNormal = src.normal;
                    t.nextStrength = src.strength;
                    t.nextRadius = src.radius;
                }
                else
                {
                    // Yeni termik: sıfırdan doğar, bulutu zamanla gelişir.
                    src.fade = 0f;
                    src.cloudAmount = 0f;
                    AttachCloud(src, rng);
                    cur.Add(src);
                }
            }
            for (; f < free.Count; f++)
            {
                free[f].retiring = true;
                free[f].hasNext = false;
            }
        }

        void AttachCloud(Thermal t, System.Random rng)
        {
            // Bulutun genişliği termiğin tepedeki genişliğiyle, yüksekliği gücüyle orantılıdır.
            float q = Mathf.InverseLerp(2.2f, 5.6f, t.strength);
            t.cloudSize = Mathf.Min(1500f, t.radius * Mathf.Lerp(5.0f, 7.5f, q));
            t.cloudHeight = Mathf.Lerp(150f, 420f, q);
            t.cloud = NewCloud(rng, t.cloudSize, t.cloudHeight);
            t.cloudRenderer = t.cloud.GetComponent<Renderer>();
        }

        /// <summary>Son termik kaynağı seçiminin özeti (Player.log'a da yazılır).</summary>
        public static string SourceReport = "";

        Material NewMat(Color c, bool transparent)
        {
            if (transparent)
            {
                // Saydam, ışıksız malzeme hazır bir varlıktan gelir: derlenmiş oyunda saydam gölgelendirici
                // çeşidinin bulunmasını bu sağlar (çalışma anında anahtar açmak yetmez).
                Material glow = Resources.Load<Material>("Paraglider/AirGlow");
                if (glow != null)
                {
                    Material g = new Material(glow);
                    if (g.HasProperty("_BaseColor")) g.SetColor("_BaseColor", c);
                    if (g.HasProperty("_Color")) g.SetColor("_Color", c);
                    if (g.HasProperty("_Cull")) g.SetFloat("_Cull", 0f);
                    g.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    return g;
                }
            }
            Material template = Resources.Load<Material>("Paraglider/WingCloth");
            Material m;
            if (template != null) m = new Material(template);
            else
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                m = new Material(sh);
            }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            if (transparent) ParagliderWing.MakeTransparent(m, c);
            else
            {
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            }
            return m;
        }

        /// <summary>Termik sütunu: kaynaktan bulut tabanına, rüzgârla yatan saydam kırmızı boru.</summary>
        void BuildColumn(Thermal t)
        {
            const int rings = 26;
            const int seg = 18;
            if (t.column == null)
            {
                t.column = new GameObject("Thermal");
                t.column.transform.SetParent(transform, false);
                t.columnMesh = new Mesh();
                t.columnMesh.name = "ThermalColumn";
                t.column.AddComponent<MeshFilter>().sharedMesh = t.columnMesh;
                MeshRenderer mr = t.column.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                t.columnMat = NewMat(new Color(1f, 0.10f, 0.06f, 0.05f), true);
                mr.sharedMaterial = t.columnMat;
            }
            // İç içe üç kabuk: üst üste binen soluk katmanlar kenarı yumuşak, ortası koyu bir bulut gibi
            // görünür. Yarıçap açıya ve yüksekliğe göre düzensizdir.
            float top = Mathf.Max(200f, AirModel.CloudBaseAt(t.source.x, t.source.z) - t.source.y);
            float[] shell = { 0.42f, 0.78f, 1.12f };
            int per = (rings + 1) * seg;
            Vector3[] v = new Vector3[per * shell.Length];
            int[] tris = new int[rings * seg * 6 * shell.Length];
            int k = 0;
            for (int sh = 0; sh < shell.Length; sh++)
            {
                for (int i = 0; i <= rings; i++)
                {
                    float f = i / (float)rings;
                    // Sütun bulut tabanının biraz üstüne, bulutun içine kadar uzar: açık üst ağızları
                    // (alttan bakınca halka gibi görünen kenarlar) bulutun içinde kalır.
                    float z = (top + 110f) * f;
                    float r = AirModel.RadiusAt(t, z) * shell[sh];
                    Vector3 c = AirModel.Center(t, z);
                    for (int j = 0; j < seg; j++)
                    {
                        float a = 2f * Mathf.PI * j / seg;
                        float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                        float wob = 0.80f + 0.40f * Mathf.PerlinNoise(ca * 1.4f + t.seed + sh * 7f, sa * 1.4f + z * 0.004f);
                        v[sh * per + i * seg + j] = c + new Vector3(ca * r * wob, 0f, sa * r * wob);
                    }
                }
                for (int i = 0; i < rings; i++)
                {
                    for (int j = 0; j < seg; j++)
                    {
                        int j1 = (j + 1) % seg;
                        int a = sh * per + i * seg + j, a1 = sh * per + i * seg + j1, b = a + seg, b1 = a1 + seg;
                        tris[k++] = a; tris[k++] = b; tris[k++] = b1;
                        tris[k++] = a; tris[k++] = b1; tris[k++] = a1;
                    }
                }
            }
            t.columnMesh.Clear();
            t.columnMesh.vertices = v;
            t.columnMesh.triangles = tris;
            t.columnMesh.RecalculateNormals();
            t.columnMesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------ bulutlar

        /// <summary>
        /// Kümülüs: tabanı düz ve geniş, üstü karnabahar gibi kabaran bulut. Büyük kütleler gövdeyi,
        /// üstlerine binen küçük kütleler kabarık tepeleri oluşturur; taban seviyesinin altı kesilir.
        /// height: bulutun dikey gelişimi (güçlü termik = yüksek bulut).
        /// </summary>
        Mesh BuildCloudMesh(System.Random rng, float size, float height)
        {
            const int lat = 11;
            const int lon = 18;
            int big = 10 + rng.Next(5);
            int small = 26 + rng.Next(14);
            List<Vector3> verts = new List<Vector3>((big + small) * (lat + 1) * lon);
            List<int> tris = new List<int>((big + small) * lat * lon * 6);
            List<Vector4> bodies = new List<Vector4>(big);
            for (int b = 0; b < big + small; b++)
            {
                Vector3 c;
                float rad, squash;
                if (b < big)
                {
                    // Gövde: tabana oturan geniş kütleler, ortada daha yüksek.
                    float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float dist = Mathf.Sqrt((float)rng.NextDouble()) * 0.85f;
                    float near = 1f - dist;
                    rad = size * Mathf.Lerp(0.20f, 0.32f, (float)rng.NextDouble()) * (0.60f + 0.55f * near);
                    c = new Vector3(Mathf.Cos(ang) * dist * size * 0.50f, 0f, Mathf.Sin(ang) * dist * size * 0.40f);
                    c.y = height * Mathf.Lerp(0.10f, 0.55f, (float)rng.NextDouble()) * (0.35f + near);
                    squash = Mathf.Lerp(0.70f, 0.95f, (float)rng.NextDouble());
                    bodies.Add(new Vector4(c.x, c.y, c.z, rad));
                }
                else
                {
                    // Kabarcıklar: bir gövdenin üst yarısına oturur (karnabahar dokusu).
                    Vector4 host = bodies[rng.Next(bodies.Count)];
                    float a1 = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float up = Mathf.Lerp(0.25f, 1.0f, (float)rng.NextDouble());
                    float side = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                    rad = host.w * Mathf.Lerp(0.32f, 0.55f, (float)rng.NextDouble());
                    c = new Vector3(host.x + Mathf.Cos(a1) * side * host.w * 0.85f, host.y + up * host.w * 0.75f,
                        host.z + Mathf.Sin(a1) * side * host.w * 0.85f);
                    squash = 0.9f;
                }
                int b0 = verts.Count;
                for (int i = 0; i <= lat; i++)
                {
                    float vv = Mathf.PI * i / lat;
                    float y = Mathf.Cos(vv), rr = Mathf.Sin(vv);
                    for (int j = 0; j < lon; j++)
                    {
                        float u = 2f * Mathf.PI * j / lon;
                        // Küre yüzeyi hafifçe pürüzlü: tam yuvarlak görünmesin.
                        float bump = 1f + 0.10f * Mathf.Sin(u * 3f + b) * rr + 0.07f * Mathf.Cos(vv * 4f + b * 1.7f);
                        Vector3 pnt = c + new Vector3(rr * Mathf.Cos(u) * rad * bump, y * rad * squash * bump, rr * Mathf.Sin(u) * rad * bump);
                        // Taban düzdür ama keskin bir kesik değildir: tabanın altına inen kısım yumuşakça yassılır.
                        if (pnt.y < 0f) pnt.y = -0.04f * rad * (1f - Mathf.Exp(pnt.y / (0.25f * rad)));
                        verts.Add(pnt);
                    }
                }
                for (int i = 0; i < lat; i++)
                {
                    for (int j = 0; j < lon; j++)
                    {
                        int j1 = (j + 1) % lon;
                        int a = b0 + i * lon + j, a1 = b0 + i * lon + j1, d = a + lon, d1 = a1 + lon;
                        tris.Add(a); tris.Add(a1); tris.Add(d1);
                        tris.Add(a); tris.Add(d1); tris.Add(d);
                    }
                }
            }
            Mesh m = new Mesh();
            m.name = "Cumulus";
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Bulut tabanı: bulutun altında duran yassı, gri gölgeli disk.</summary>
        Mesh BuildCloudBaseMesh(float size)
        {
            const int seg = 28;
            Vector3[] v = new Vector3[seg + 1];
            int[] t = new int[seg * 3];
            v[0] = new Vector3(0f, -2f, 0f);
            for (int i = 0; i < seg; i++)
            {
                float a = 2f * Mathf.PI * i / seg;
                float rr = 0.86f + 0.14f * Mathf.PerlinNoise(Mathf.Cos(a) * 1.5f + size * 0.01f, Mathf.Sin(a) * 1.5f);
                v[i + 1] = new Vector3(Mathf.Cos(a) * size * 0.56f * rr, -2f, Mathf.Sin(a) * size * 0.45f * rr);
                t[i * 3] = 0; t[i * 3 + 1] = i + 1; t[i * 3 + 2] = (i + 1) % seg + 1;
            }
            Mesh m = new Mesh();
            m.name = "CumulusBase";
            m.vertices = v;
            m.triangles = t;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        Transform NewCloud(System.Random rng, float size, float height)
        {
            GameObject go = new GameObject("Cloud");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = BuildCloudMesh(rng, size, height);
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sharedMaterial = _cloudMat;
            return go.transform;
        }

        /// <summary>
        /// Bulut malzemesi: kenarları bakış açısına göre saydamlaşan yumuşak gölgelendirici. Bulunamazsa
        /// (derleme sorunu) eski katı beyaz malzemeye düşer.
        /// </summary>
        Material NewCloudMaterial()
        {
            Shader soft = Resources.Load<Shader>("Paraglider/SoftCloud");
            if (soft == null) soft = Shader.Find("ParaglidingSim/SoftCloud");
            if (soft != null && soft.isSupported)
            {
                Material m = new Material(soft);
                m.SetColor("_Color", new Color(1f, 1f, 1f, 1f));
                m.SetColor("_Shade", new Color(0.60f, 0.65f, 0.74f, 1f));
                m.SetFloat("_Softness", 1.6f);
                m.SetFloat("_Opacity", 0.92f);
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 5;
                return m;
            }
            return NewMat(new Color(0.98f, 0.98f, 0.99f, 1f), false);
        }

        void BuildClouds()
        {
            _cloudMat = NewCloudMaterial();
            _cloudBaseMat = NewMat(new Color(0.55f, 0.57f, 0.62f, 0.92f), true);
            _cloudHaloMat = NewMat(new Color(1f, 1f, 1f, 0.20f), true);
            System.Random rng = new System.Random(991);
            for (int i = 0; i < AirModel.Thermals.Count; i++)
            {
                Thermal t = AirModel.Thermals[i];
                AttachCloud(t, rng);
                t.cloudAmount = 0.6f;
            }
            // Arazinin üstüne serpiştirilmiş küçük güzel hava kümülüsleri: termiğe bağlı değildir, rüzgârla
            // sürüklenir (sönmüş termiklerin kalıntısı gibi). Gökyüzünü boş bırakmaz.
            float inner = SimEnvironment.TerrainSize * 0.6f;
            for (int i = 0; i < 22; i++)
            {
                float sz = Mathf.Lerp(180f, 420f, (float)rng.NextDouble());
                Transform c = NewCloud(rng, sz, sz * Mathf.Lerp(0.22f, 0.40f, (float)rng.NextDouble()));
                c.position = new Vector3((float)(rng.NextDouble() * 2.0 - 1.0) * inner, 0f, (float)(rng.NextDouble() * 2.0 - 1.0) * inner);
                _driftClouds.Add(c);
                _driftSize.Add(sz);
            }
            // Ufka doğru uzak bulutlar (yalnızca görüntü).
            float far = SimEnvironment.TerrainSize * 0.5f;
            for (int i = 0; i < 30; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float d = far * Mathf.Lerp(1.15f, 2.6f, (float)rng.NextDouble());
                float sz = Mathf.Lerp(600f, 1400f, (float)rng.NextDouble());
                Transform c = NewCloud(rng, sz, sz * Mathf.Lerp(0.25f, 0.5f, (float)rng.NextDouble()));
                c.position = new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                _extraClouds.Add(c);
            }
        }

        // ------------------------------------------------------------------ yağmur (çisenti)

        MaterialPropertyBlock _mpb;
        const int RainDrops = 420;
        GameObject _rainGo;
        Mesh _rainMesh;
        Material _rainMat;
        Vector3[] _rainPos, _rainVerts;
        float _rain;
        /// <summary>Kameranın bulunduğu yerdeki yağmur şiddeti 0..1 (görüntü için yumuşatılmış).</summary>
        public float RainNow { get { return _rain; } }

        /// <summary>
        /// Çisenti: kameranın çevresindeki bir kutunun içinde düşen ince, yarı saydam damla çizgileri. Damlalar
        /// rüzgârla yatar; kutudan çıkan karşı yüzden geri girer. Yalnızca güçlü bir CB'nin altında görünür.
        /// </summary>
        void UpdateRain()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 cp = cam.transform.position;
            _rain = Mathf.MoveTowards(_rain, AirModel.RainAt(cp), Time.deltaTime / 4f);
            if (_rain < 0.02f)
            {
                if (_rainGo != null && _rainGo.activeSelf) _rainGo.SetActive(false);
                return;
            }
            const float box = 16f, boxY = 12f;
            if (_rainGo == null)
            {
                _rainGo = new GameObject("Rain");
                _rainMesh = new Mesh();
                _rainMesh.name = "Rain";
                _rainMesh.MarkDynamic();
                _rainPos = new Vector3[RainDrops];
                _rainVerts = new Vector3[RainDrops * 4];
                System.Random rng = new System.Random(4411);
                int[] tr = new int[RainDrops * 6];
                for (int i = 0; i < RainDrops; i++)
                {
                    _rainPos[i] = new Vector3((float)(rng.NextDouble() * 2.0 - 1.0) * box, (float)(rng.NextDouble() * 2.0 - 1.0) * boxY,
                        (float)(rng.NextDouble() * 2.0 - 1.0) * box);
                    int v = i * 4, k = i * 6;
                    tr[k] = v; tr[k + 1] = v + 1; tr[k + 2] = v + 2; tr[k + 3] = v; tr[k + 4] = v + 2; tr[k + 5] = v + 3;
                }
                _rainMesh.vertices = _rainVerts;
                _rainMesh.triangles = tr;
                _rainGo.AddComponent<MeshFilter>().sharedMesh = _rainMesh;
                MeshRenderer mr = _rainGo.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                _rainMat = NewMat(new Color(0.86f, 0.90f, 0.96f, 0.3f), true);
                mr.sharedMaterial = _rainMat;
            }
            if (!_rainGo.activeSelf) _rainGo.SetActive(true);
            Color rc = new Color(0.86f, 0.90f, 0.96f, 0.10f + 0.30f * _rain);
            if (_rainMat.HasProperty("_BaseColor")) _rainMat.SetColor("_BaseColor", rc);
            if (_rainMat.HasProperty("_Color")) _rainMat.SetColor("_Color", rc);

            // Damla hızı: düşüş + rüzgâr; kamera hareket ettikçe kutu onunla gelir (damlalar yerinde kalır gibi).
            Vector3 vel = Vector3.down * 7.5f + AirModel.WindDir * (AirModel.WindKmh / 3.6f);
            Vector3 streak = vel.normalized * 0.55f;
            Vector3 side = Vector3.Cross(streak, cam.transform.forward);
            side = side.sqrMagnitude > 1e-6f ? side.normalized * 0.010f : Vector3.right * 0.010f;
            float dt = Time.deltaTime;
            int shown = Mathf.RoundToInt(RainDrops * Mathf.Clamp01(0.25f + 0.75f * _rain));
            for (int i = 0; i < RainDrops; i++)
            {
                Vector3 q = _rainPos[i] + vel * dt;
                Vector3 rel = q - cp;
                if (rel.x > box) q.x -= 2f * box; else if (rel.x < -box) q.x += 2f * box;
                if (rel.y > boxY) q.y -= 2f * boxY; else if (rel.y < -boxY) q.y += 2f * boxY;
                if (rel.z > box) q.z -= 2f * box; else if (rel.z < -box) q.z += 2f * box;
                // Kamera çok uzağa sıçradıysa (yeniden başlatma) damlayı kutuya geri al.
                if ((q - cp).sqrMagnitude > 4f * box * box) q = cp + new Vector3(Mathf.Repeat(q.x, 2f * box) - box, Mathf.Repeat(q.y, 2f * boxY) - boxY, Mathf.Repeat(q.z, 2f * box) - box);
                _rainPos[i] = q;
                int v = i * 4;
                if (i >= shown) { _rainVerts[v] = _rainVerts[v + 1] = _rainVerts[v + 2] = _rainVerts[v + 3] = q; continue; }
                _rainVerts[v] = q - side;
                _rainVerts[v + 1] = q + side;
                _rainVerts[v + 2] = q + side - streak;
                _rainVerts[v + 3] = q - side - streak;
            }
            _rainMesh.vertices = _rainVerts;
            _rainMesh.bounds = new Bounds(cp, new Vector3(4f * box, 4f * boxY, 4f * box));
        }

        // ------------------------------------------------------------------ vario

        void SetupVario()
        {
            AudioListener listener = FindFirstObjectByType<AudioListener>();
            GameObject host;
            if (listener != null) host = listener.gameObject;
            else
            {
                host = Camera.main != null ? Camera.main.gameObject : gameObject;
                host.AddComponent<AudioListener>();
            }
            _vario = host.GetComponent<VarioAudio>();
            if (_vario == null) _vario = host.AddComponent<VarioAudio>();
        }

        void Update()
        {
            // Zaman gerçek hızda akar.
            AirModel.TimeOfDay += Time.deltaTime / 3600f;
            if (AirModel.TimeOfDay >= 24f) AirModel.TimeOfDay -= 24f;
            UpdateSun(false);
            // Güneş ilerledikçe (ya da saat sürgüsü oynatılınca) termik kaynakları o anki güneşe göre yeniden seçilir.
            if (Mathf.Abs(AirModel.TimeOfDay - _selHour) >= 0.25f) BuildThermals(true);

            _rebuildTimer -= Time.deltaTime;
            bool windChanged = _rebuildTimer <= 0f
                               && (Mathf.Abs(_lastWindDeg - AirModel.WindFromDeg) > 0.5f
                                   || Mathf.Abs(_lastWindKmh - AirModel.WindKmh) > 0.25f
                                   || Mathf.Abs(_lastBase - AirModel.CloudBase) > 12f);
            if (windChanged) _rebuildTimer = 0.35f;
            float tNow = Time.time;
            float sinElNow;
            Vector3 sunNow = AirModel.SunDirection(AirModel.TimeOfDay, out sinElNow);
            float solar = AirModel.SolarFactor;
            float cloudBase = AirModel.CloudBase;
            Vector3 dir = AirModel.WindDir;
            for (int i = 0; i < AirModel.Thermals.Count; i++)
            {
                Thermal t = AirModel.Thermals[i];
                // Yaşam döngüsü: termik zamanının ~%70'inde canlıdır.
                float cyc = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (tNow / t.period + t.phase));
                // O anki güneş açısı: güneşi dik alan yamaç güçlü, gölgede kalan zayıf termik verir
                // (sabah doğu, öğleden sonra batı yamaçları çalışır).
                float sunK = Mathf.Lerp(0.35f, 1.10f, Mathf.Clamp01(Vector3.Dot(t.normal, sunNow) / 0.95f));
                // Yer değiştirme: sönen termik bulutu da dağılınca yeni kaynağına taşınır ve orada yeniden güçlenir.
                t.fade = Mathf.MoveTowards(t.fade, t.retiring ? 0f : 1f, Time.deltaTime / 45f);
                if (t.retiring && t.hasNext && t.fade <= 0f && t.cloudAmount < 0.06f)
                {
                    t.source = t.nextSource;
                    t.normal = t.nextNormal;
                    t.strength = t.nextStrength;
                    t.radius = t.nextRadius;
                    t.hasNext = false;
                    t.retiring = false;
                    BuildColumn(t);
                }
                t.activity = (t.pinned ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((cyc - 0.12f) / 0.30f)) * sunK) * t.fade;
                if (windChanged || t.column == null) BuildColumn(t);
                float vis = t.activity * solar;
                bool show = AirModel.ShowThermals && vis > 0.04f;
                if (t.column.activeSelf != show) t.column.SetActive(show);
                if (show)
                {
                    Color c = new Color(1f, 0.10f, 0.06f, 0.018f + 0.010f * vis * t.strength);
                    if (t.columnMat.HasProperty("_BaseColor")) t.columnMat.SetColor("_BaseColor", c);
                    if (t.columnMat.HasProperty("_Color")) t.columnMat.SetColor("_Color", c);
                }
                if (t.cloud != null)
                {
                    float top = Mathf.Max(200f, AirModel.CloudBaseAt(t.source.x, t.source.z) - t.source.y);
                    Vector3 p = AirModel.Center(t, top);
                    p.y = AirModel.CloudBaseAt(t.source.x, t.source.z);
                    t.cloud.position = p;
                    // Bulut termiği gecikmeyle izler: termik çalıştıkça dakikalar içinde büyür, termik
                    // sönünce hemen kaybolmaz, yavaşça dağılır. Yatayda genişler, dikeyde gücüne göre kabarır.
                    // CB gelişmişliği: fırtına ayarı arttıkça önce en güçlü termiklerin, sonra daha fazlasının
                    // bulutu kümülonimbüse döner. Her termik için eşik sabittir (tohumundan).
                    float pick = Mathf.Repeat(Mathf.Sin(t.seed * 12.9898f) * 43758.547f, 1f);
                    float cbTarget = AirModel.Storm * Mathf.Clamp01((AirModel.Storm - 0.75f * pick) / 0.35f)
                                     * Mathf.InverseLerp(1.8f, 4.2f, t.strength);
                    t.cb = Mathf.MoveTowards(t.cb, cbTarget, Time.deltaTime / 6f);
                    float weather = AirModel.Weather;
                    float rate = vis > t.cloudAmount ? 1f / 70f : 1f / 200f;
                    if (t.cb > 0.05f) rate = 1f / 12f;
                    // Açık gökte (hava durumu 0) bulut neredeyse oluşmaz; CB kendi kendini besler, sönmez.
                    float amountTarget = Mathf.Max(Mathf.Clamp01(vis * 1.15f) * Mathf.Clamp01(0.15f + 3.4f * weather), t.cb);
                    t.cloudAmount = Mathf.MoveTowards(t.cloudAmount, amountTarget, rate * Time.deltaTime);
                    float wide = Mathf.Lerp(0.35f, 1f, Mathf.Sqrt(t.cloudAmount)) * (1f + 0.5f * weather + 0.9f * t.cb);
                    float tall = Mathf.Lerp(0.20f, 1f, t.cloudAmount) * (1f + 0.8f * weather + 3.4f * t.cb);
                    // Kararma: kule büyüdükçe tabanı ve gölgede kalan yüzü koyulaşır.
                    float shade = Mathf.Clamp01(0.55f * AirModel.Overcast + 0.75f * t.cb);
                    if (t.cloudRenderer != null && Mathf.Abs(shade - t.cloudShade) > 0.01f)
                    {
                        t.cloudShade = shade;
                        if (_mpb == null) _mpb = new MaterialPropertyBlock();
                        _mpb.SetColor("_Color", Color.Lerp(Color.white, new Color(0.66f, 0.68f, 0.72f), shade));
                        _mpb.SetColor("_Shade", Color.Lerp(new Color(0.60f, 0.65f, 0.74f), new Color(0.24f, 0.26f, 0.32f), shade));
                        t.cloudRenderer.SetPropertyBlock(_mpb);
                    }
                    t.cloud.localScale = new Vector3(wide, tall, wide);
                    t.cloudWide = wide;
                    t.cloudTall = tall;
                    bool cshow = t.cloudAmount > 0.04f;
                    if (t.cloud.gameObject.activeSelf != cshow) t.cloud.gameObject.SetActive(cshow);
                }
            }
            // Öbür bulutlar (ufuktakiler ve serpiştirilmişler) hava durumuyla birlikte büyür ve grileşir.
            float wNow = AirModel.Weather, overNow = AirModel.Overcast;
            if (_cloudMat != null && _cloudMat.HasProperty("_Shade"))
            {
                _cloudMat.SetColor("_Color", Color.Lerp(Color.white, new Color(0.70f, 0.72f, 0.76f), overNow));
                _cloudMat.SetColor("_Shade", Color.Lerp(new Color(0.60f, 0.65f, 0.74f), new Color(0.32f, 0.35f, 0.41f), overNow));
            }
            Vector3 extraScale = new Vector3(1f + 1.3f * wNow, 1f + 1.8f * wNow, 1f + 1.3f * wNow) * Mathf.Clamp01(0.2f + 3.2f * wNow);
            for (int i = 0; i < _extraClouds.Count; i++)
            {
                Vector3 p = _extraClouds[i].position;
                p.y = AirModel.CloudBaseAt(p.x, p.z) + 40f * Mathf.Sin(i * 1.7f);
                _extraClouds[i].position = p;
                _extraClouds[i].localScale = extraScale;
            }
            for (int i = 0; i < _driftClouds.Count; i++) _driftClouds[i].localScale = extraScale;
            UpdateRain();
            if (windChanged)
            {
                _lastWindDeg = AirModel.WindFromDeg;
                _lastWindKmh = AirModel.WindKmh;
                _lastBase = AirModel.CloudBase;
            }

            // Bulut gölgeleri rüzgârla kayar; termik gücü arttıkça (bulutlanma) belirginleşir.
            Vector3 w = AirModel.WindDir * (AirModel.WindKmh / 3.6f * 1.2f + 0.6f);
            _cloudOffset -= w * Time.deltaTime;
            Shader.SetGlobalVector("_PgCloudOffset", new Vector4(_cloudOffset.x, 0f, _cloudOffset.z, 0f));
            // Gölgenin koyuluğu güneşin gücüne bağlıdır: öğlen bulut gölgesi keskin, alçak güneşte soluktur.
            Shader.SetGlobalFloat("_PgCloudShadow", Mathf.Clamp01(0.55f + 0.45f * solar + 0.4f * overNow));
            // Serpiştirilmiş küçük bulutlar da rüzgârla sürüklenir; arazinin dışına çıkan karşı kenardan geri gelir.
            float wrap = SimEnvironment.TerrainSize * 0.62f;
            for (int i = 0; i < _driftClouds.Count; i++)
            {
                Vector3 cpos = _driftClouds[i].position + w * Time.deltaTime;
                if (cpos.x > wrap) cpos.x -= 2f * wrap; else if (cpos.x < -wrap) cpos.x += 2f * wrap;
                if (cpos.z > wrap) cpos.z -= 2f * wrap; else if (cpos.z < -wrap) cpos.z += 2f * wrap;
                cpos.y = AirModel.CloudBaseAt(cpos.x, cpos.z) + 25f * Mathf.Sin(i * 2.3f);
                _driftClouds[i].position = cpos;
            }
            UpdateCloudShadows();

            if (_vario != null)
            {
                if (_sim == null && ParagliderWing.Instance != null) _sim = ParagliderWing.Instance.GetComponent<FlightSim>();
                bool on = AirModel.VarioSound && _sim != null && _sim.running;
                _vario.active = on;
                // Yedek altında sürekli çöküş tonu çalmaz (düşüş zaten bekleniyor); tırmanma bipi kalır.
                float climbNow = on ? -_sim.SinkMs : 0f;
                if (on && _sim.ReserveDeployed) climbNow = Mathf.Max(climbNow, -2f);
                _vario.climb = climbNow;
                // Rüzgâr sesi: dururken hafif bir esinti; uçarken hava hızıyla güçlenir ve tizleşir (hatların ve
                // kaskın çevresindeki akım), türbülansta ve darbede dalgalanır.
                float speedK = _sim != null && _sim.running ? Mathf.Clamp01(_sim.AirSpeedKmh / 65f) : 0f;
                float ambient = 0.10f + 0.12f * Mathf.Clamp01(AirModel.WindKmh / 40f);
                float turbK = _sim != null && _sim.running ? _sim.Turbulence : 0f;
                // Arka plandaki esinti kısık tutulur; asıl ses kanadın kendi sesidir (hava hızına bağlı akım
                // hışırtısı, hatların ıslığı, kapanmada ve stolda kumaşın çırpınması).
                _vario.wind = AirModel.WindSound ? Mathf.Clamp01(0.45f * ambient + 0.70f * speedK * speedK + 0.15f * turbK) : 0f;
                _vario.windTone = speedK;
                float flutter = 0f;
                ParagliderWing wingNow = ParagliderWing.Instance;
                if (AirModel.WindSound && wingNow != null && _sim != null && _sim.running && !wingNow.mainReleased)
                {
                    CanopyState cs = wingNow.canopyState;
                    flutter = Mathf.Clamp01(Mathf.Max(Mathf.Max(cs.collapseLeft, cs.collapseRight) * 1.3f, Mathf.Max(cs.frontal, cs.stall)));
                }
                _vario.flutter = flutter;
                _vario.lineHiss = AirModel.WindSound && wingNow != null && !wingNow.mainReleased ? speedK : 0f;
            }
        }
    }

    /// <summary>
    /// Vario sesi: tırmanırken kesik bip (tırmanma arttıkça daha tiz ve sık), sert çöküşte alçak sürekli ton.
    /// Ses, ses iş parçacığında doğrudan üretilir (ses dosyası yoktur).
    /// </summary>
    public class VarioAudio : MonoBehaviour
    {
        public volatile float climb;
        public volatile bool active;
        /// <summary>Rüzgâr sesi düzeyi 0..1 ve tizliği 0..1 (ana iş parçacığı günceller).</summary>
        public volatile float wind;
        public volatile float windTone;
        /// <summary>Kumaş çırpınması 0..1 (kapanma / stol) ve hat ıslığı 0..1 (hava hızı).</summary>
        public volatile float flutter;
        public volatile float lineHiss;
        float _flutterLevel, _hissLevel, _svLow, _svBand, _flapLp, _flapLp2, _flapHp, _flapMod;
        uint _noise = 0x9E3779B9u;
        float _windLevel, _windLp1, _windLp2, _windHp, _gustLp;
        double _phase, _beep;
        float _amp;
        int _rate = 48000;

        void Awake()
        {
            _rate = AudioSettings.outputSampleRate;
            if (_rate <= 0) _rate = 48000;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            float c = climb;
            bool on = active;
            int frames = data.Length / channels;
            float windTarget = wind, tone = windTone;
            // Süzgeç katsayıları: yavaş hızda boğuk uğultu, hızlandıkça tizleşen hışırtı.
            float cut = Mathf.Lerp(260f, 1400f, tone);
            float lpK = 1f - Mathf.Exp(-2f * Mathf.PI * cut / _rate);
            float hpK = 1f - Mathf.Exp(-2f * Mathf.PI * 70f / _rate);
            float gustK = 1f - Mathf.Exp(-2f * Mathf.PI * 0.6f / _rate);
            float hissTarget = lineHiss, flutterTarget = flutter;
            float svK = 2f * Mathf.Sin(Mathf.PI * Mathf.Lerp(1300f, 3300f, tone) / _rate);
            float flapK = 1f - Mathf.Exp(-2f * Mathf.PI * 520f / _rate);
            float flapHpK = 1f - Mathf.Exp(-2f * Mathf.PI * 110f / _rate);
            float flapModK = 1f - Mathf.Exp(-2f * Mathf.PI * 4.5f / _rate);
            for (int i = 0; i < frames; i++)
            {
                // ---- Rüzgâr: süzülmüş gürültü, düzeyi saniyeler içinde kendiliğinden dalgalanır ----
                _noise ^= _noise << 13; _noise ^= _noise >> 17; _noise ^= _noise << 5;
                float white = (_noise & 0xFFFFFF) / 8388608f - 1f;
                _windLevel += (windTarget - _windLevel) * 0.00008f;
                if (_windLevel > 0.0005f || flutterTarget > 0.01f || _flutterLevel > 0.01f)
                {
                    _gustLp += (white - _gustLp) * gustK;                 // çok yavaş gürültü: esinti dalgası
                    _windLp1 += (white - _windLp1) * lpK;
                    _windLp2 += (_windLp1 - _windLp2) * lpK;              // iki kutuplu alçak geçiren
                    _windHp += (_windLp2 - _windHp) * hpK;                // en alttaki gümbürtüyü at
                    float wsamp = (_windLp2 - _windHp) * _windLevel * (1f + 28f * _gustLp) * 0.34f;
                    // ---- Hat ıslığı: hatların arkasındaki girdaplar dar bantlı, hızla tizleşen bir ıslık verir ----
                    _hissLevel += (hissTarget - _hissLevel) * 0.00008f;
                    if (_hissLevel > 0.02f)
                    {
                        float high = white - _svLow - 0.10f * _svBand;
                        _svBand += svK * high;
                        _svLow += svK * _svBand;
                        wsamp += _svBand * _hissLevel * _hissLevel * 0.010f * (1f + 14f * _gustLp);
                    }
                    // ---- Sönen kumaşın sesi: şaklama değil, yumuşak ve boğuk bir hışırtı. Düzeyi saniyede birkaç
                    // kez kendiliğinden kabarıp iner (kumaş akımda dalgalanır); ani vuruş yoktur. ----
                    _flutterLevel += (flutterTarget - _flutterLevel) * 0.00015f;
                    if (_flutterLevel > 0.01f)
                    {
                        _flapMod += (white - _flapMod) * flapModK;           // çok yavaş gürültü: dalgalanma
                        float env = 0.65f + 22f * _flapMod;
                        if (env < 0.2f) env = 0.2f; else if (env > 1.25f) env = 1.25f;
                        _flapLp += (white - _flapLp) * flapK;
                        _flapLp2 += (_flapLp - _flapLp2) * flapK;            // iki kutuplu: tiz hışırtıyı keser
                        _flapHp += (_flapLp2 - _flapHp) * flapHpK;           // gümbürtüyü atar
                        wsamp += (_flapLp2 - _flapHp) * env * _flutterLevel * 0.85f;
                    }
                    if (wsamp > 0.5f) wsamp = 0.5f; else if (wsamp < -0.5f) wsamp = -0.5f;
                    int wo = i * channels;
                    for (int ch = 0; ch < channels; ch++) data[wo + ch] += wsamp;
                }
                float target = 0f;
                double freq = 0.0;
                if (on && c > 0.15f)
                {
                    float cc = Mathf.Min(c, 8f);
                    freq = 520.0 + 115.0 * cc;
                    _beep += (1.9 + 1.05 * cc) / _rate;
                    if (_beep >= 1.0) _beep -= 1.0;
                    target = _beep < 0.5 ? 0.16f : 0f;
                }
                else if (on && c < -2.5f)
                {
                    freq = Mathf.Max(150f, 400f + 28f * (c + 2.5f));
                    target = 0.10f;
                }
                // Tık sesini önlemek için genlik yumuşak değişir.
                _amp += (target - _amp) * 0.004f;
                if (_amp < 0.0005f && target == 0f) { _phase = 0.0; continue; }
                _phase += freq / _rate;
                if (_phase >= 1.0) _phase -= 1.0;
                float s = Mathf.Sin((float)(_phase * 2.0 * System.Math.PI)) * _amp;
                int o = i * channels;
                for (int ch = 0; ch < channels; ch++) data[o + ch] += s;
            }
        }
    }
}
