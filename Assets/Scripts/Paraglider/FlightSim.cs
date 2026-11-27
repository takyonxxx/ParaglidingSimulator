using UnityEngine;
using UnityEngine.InputSystem;

namespace ParaglidingSim
{
    /// <summary>
    /// Basit uçuş simülasyonu: kanat baktığı yöne süzülür, frenlere / hızlandırıcıya tepki verir,
    /// yere değince durur. Gamepad (Logitech F310/F710, XInput kipi) girişlerini de okur.
    ///
    /// Performans değerleri (Ozone yayımlamadığı için varsayım, üst ağırlık sınırında):
    ///   trim hızı 40 km/h, süzülüş oranı 11.5 ; tam hızlandırıcı 65 km/h, süzülüş 8.0
    ///
    /// Gerçek bir Enzo 3 uçuş kaydıyla (IGC) karşılaştırma (22.07.2021, 368 km, 8 sa 59 dk;
    /// rüzgâr 437 tam termik dönüşünün sürüklenmesinden, hızlar ISA yoğunluğuyla deniz seviyesine indirgenmiş):
    ///   - düz süzülüşte hava hızı: medyan 39 km/h, en sık 40-44 km/h  -> trim 40 km/h ile uyumlu
    ///   - 2 dakikadan uzun 38 süzülüşün toplamı: havaya göre süzülüş 10.8 (ortalama 41 km/h)
    ///     -> 11.5 ile uyumlu (hava kütlesinin alçalması/yükselmesi ayrılamaz, ±1 belirsiz)
    ///   - termik dönüşü: 29-30 km/h, yatış ~15°, tur 22 s, yarıçap ~32 m
    ///   - tam hızlandırıcı bu uçuşta kullanılmamış (%99'luk dilim 59 km/h): 65 km/h ve 8.0 hâlâ varsayım.
    /// Kayıtta kanat bedeni ve uçuş ağırlığı yok; değerler bu yüzden ağırlığa göre düzeltilmedi.
    /// </summary>
    [RequireComponent(typeof(ParagliderWing))]
    public class FlightSim : MonoBehaviour
    {
        public const float TrimSpeedKmh = 40f;
        public const float TopSpeedKmh = 65f;
        public const float MinSpeedKmh = 24f;
        public const float TrimGlide = 11.5f;
        public const float TopGlide = 8.0f;
        /// <summary>Karabina noktasının yerden yüksekliği bu değere inince pilot yere değmiş sayılır.</summary>
        public const float GroundContactM = 1.0f;
        /// <summary>
        /// Gamepad çubuğu ortadayken uygulanan fren: sakin havada kol ağırlığıyla temas konumu
        /// (boşluk alınmış, firar kenarına hafif dokunuş). Türbülanstaki aktif pilotaj konumu ~%20'dir
        /// (kılavuzdaki ~20 cm); ikisi de tahmindir, çünkü Enzo 3'ün toplam fren yolu yayımlanmamış.
        /// </summary>
        public const float RestBrake = 0.08f;
        /// <summary>Tam stolda geriye kayma hızı (m/s, negatif = geriye). Büyüklüğü tahmindir.</summary>
        public const float StallBackSpeedMs = -1.5f;

        public bool running;
        /// <summary>Tepki hassasiyeti: 1 = normal, küçük = yumuşak ve yavaş, büyük = sert ve çabuk.</summary>
        [Range(0.4f, 1.6f)] public float response = 1f;
        public bool Landed { get; private set; }
        /// <summary>Yere değme anındaki düşüş (m/s) ve ileri hız (km/h).</summary>
        public float LandingSinkMs { get; private set; }
        public float LandingSpeedKmh { get; private set; }
        public float AirSpeedKmh { get; private set; }
        public float SinkMs { get; private set; }
        public float GlideRatio { get; private set; }
        public float BankDeg { get { return _bank; } }
        public bool GamepadPresent { get { return Gamepad.current != null; } }
        /// <summary>Gamepad yokken ekrandaki sanal çubukların değeri (-1..1; y negatif = kendine çek = fren).</summary>
        [System.NonSerialized] public Vector2 virtualLeft, virtualRight;
        /// <summary>O an geçerli çubuk konumları (gamepad, sanal çubuk ya da klavye): gösterim için.</summary>
        public Vector2 StickLeft { get; private set; }
        public Vector2 StickRight { get; private set; }

        ParagliderWing _wing;
        WingManeuvers _man;
        float _bank, _bankV;
        float _bankLoad;       // süzgeçlenmiş |yatış| (rad): sürekli dönüşün yük katsayısı için
        float _speed;
        float _accel;          // süzgeçlenmiş ileri ivme (m/s²)
        float _stallTimer;     // 0..1: uzun süre tam fren -> 1 olunca stol
        float _stall;          // 0..1 stol oranı
        bool _stalled;
        bool _padLeft, _padRight;
        float _forcedStallT;
        float _spin, _spinDir, _spinTimer, _spinHeld;
        float _spinExitKick;   // 0..1: spin çıkışındaki öne atılma, zamanla söner
        float _stallExitKick;  // 0..1: stol çıkışındaki öne atılma; simetrik fren söndürür
        float _sinceStallExit = 99f;   // son stol çıkışından beri geçen süre (s)
        float _stallEntryT = 99f;      // stola girişten beri geçen süre (s)
        float _backfly;                // 0..1: kontrollü geri uçuş
        float _para;                   // 0..1: paraşütal stol (derin stol): kanat tepede açık görünür ama uçmaz
        /// <summary>0..1: paraşütal (derin) stol. Çıkış: elleri tamamen kaldır ya da hızlandırıcıya bas.</summary>
        public float Parachutal { get { return _para; } }
        /// <summary>
        /// Stoldan çıkış için frenin inmesi gereken düzey. Kılavuz: "birkaç santim fren bile kanadı stolda tutar;
        /// normal uçuşa dönmek için frenleri her zaman tamamen bırak". Bu düzey ile geri uçuş bölgesi (%45)
        /// arasında tutulan fren kanadı paraşütal stolda bırakır. Değerin kendisi tahmindir.
        /// </summary>
        public const float StallReleaseBrake = 0.20f;
        float _yawKick;                // stol çıkışında düzensiz dolmadan gelen sapma hızı (derece/s)
        bool _exitWasBackfly;
        /// <summary>0..1: stolda kanadın doldurulup dengelendiği geri uçuş (backfly) durumu.</summary>
        public float Backfly { get { return _backfly; } }
        float _airLiftPrev, _airPitch, _collapseRisk, _collapseAt = 1.2f;
        /// <summary>Bulunulan yerdeki türbülans (0..1), havanın düşey hızı (m/s) ve rüzgâr (km/h).</summary>
        public float Turbulence { get; private set; }
        public float AirLiftMs { get; private set; }
        public float WindKmhHere { get; private set; }
        public float GroundSpeedKmh { get; private set; }
        /// <summary>0..1: tek taraflı kopmaya (spine) ne kadar yaklaşıldığı; fren bırakılırsa sıfıra döner.</summary>
        public float SpinWarning { get; private set; }
        /// <summary>Bulut içinde olma derecesi 0..1.</summary>
        public float CloudDensity { get; private set; }
        /// <summary>Bulunulan yerde rüzgârın anlık yönü (derece, estiği yön) ve darbenin büyüklüğü (km/h).</summary>
        public float WindFromDegHere { get; private set; }
        public float GustKmh { get; private set; }
        Vector3 _windSmooth;
        bool _windInit;
        /// <summary>İç frenin kopma eşiğine uzaklığı (fren oranı; küçükse spin yakın).</summary>
        public float SpinMargin { get; private set; }
        /// <summary>En son içinde uçulan termik (yoksa null).</summary>
        public Thermal LastThermal { get; private set; }
        /// <summary>Deniz seviyesinden yükseklik (m).</summary>
        public float AltitudeAsl { get { return transform.position.y + SimEnvironment.SeaLevelM; } }
        bool _spinning;

        // ------------------------------------------------------------------ yedek paraşüt

        /// <summary>
        /// Kare yedeğin, azami yükte (115 kg) dengeli düşüş hızı (m/s). Modern kare yedekler için anılan
        /// 4.6-4.9 m/s aralığının ortası (EN 12491 sınırı 5.5 m/s); belirli bir modelin ölçümü değildir.
        /// </summary>
        public const float ReserveSinkMs = 4.8f;
        /// <summary>Atıştan hatların gerilmesine kadar geçen süre ve dolma süresi (s).</summary>
        public const float ReserveThrowS = 0.6f, ReserveInflateS = 1.6f;

        public bool ReserveDeployed { get; private set; }
        /// <summary>Atıştan beri geçen süre (s) ve kubbenin dolma oranı 0..1.</summary>
        public float ReserveTime { get; private set; }
        public float ReserveOpen { get; private set; }
        /// <summary>Son iniş yedekle mi yapıldı.</summary>
        public bool LandedUnderReserve { get; private set; }
        /// <summary>İniş suya mı oldu (deniz / lagün)?</summary>
        public bool LandedOnWater { get; private set; }

        /// <summary>İniş anının görüntüsü: karada toz (sert inişte), suda her zaman su sıçraması.</summary>
        void LandingEffect(Vector3 pos, float sinkMs, float dustScale)
        {
            LandedOnWater = SimEnvironment.WaterDepth(pos.x, pos.z) > 0.3f;
            float surface = SimEnvironment.SurfaceHeight(pos.x, pos.z);
            if (LandedOnWater)
                DustPuff.SpawnSplash(new Vector3(pos.x, surface, pos.z), Mathf.Clamp(0.35f + sinkMs / 5f, 0.4f, 1.5f));
            else if (sinkMs > 1.5f)
                DustPuff.Spawn(new Vector3(pos.x, surface, pos.z), Mathf.Clamp(sinkMs / dustScale, 0.25f, 1.3f));
        }
        float _curlL, _curlR;       // yere değen kanat ucunun kıvrılma oranı

        /// <summary>
        /// Pilotun kapladığı alanın altındaki en yüksek yer. Yamaçta pilotun önü / arkası / yanı merkezden
        /// daha yüksek bir zemine denk gelir (harness ileri doğru uzanır); iniş yüksekliği bu alanın en
        /// yüksek noktasına göre alınır ki gövdenin hiçbir yeri yamacın içine girmesin.
        /// </summary>
        float FootprintGround(Vector3 pos)
        {
            Vector3 f = transform.forward; f.y = 0f;
            f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
            Vector3 r = new Vector3(f.z, 0f, -f.x);
            float g = SimEnvironment.SurfaceHeight(pos.x, pos.z);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                Vector3 q = pos + f * (1.7f * Mathf.Cos(a)) + r * (0.9f * Mathf.Sin(a));
                g = Mathf.Max(g, SimEnvironment.SurfaceHeight(q.x, q.z));
            }
            return g;
        }
        float _reserveSink, _reserveTurn, _mainKilled, _killSide;
        Vector2 _swing, _swingV;
        Vector3 _resWind;
        bool _resWindInit;
        /// <summary>Yedek altındaki sarkaç salınımı (derece): x = sağ-sol, y = ön-arka.</summary>
        public Vector2 ReserveSwing { get; private set; }
        /// <summary>Ana kanat karabinalardan bırakıldı mı (yalnızca yedek açıkken mümkündür).</summary>
        public bool MainReleased { get; private set; }

        /// <summary>
        /// Ana kanadı bırakır (hızlı açılır karabinalarla). Yalnızca yedek açıldıktan sonra yapılabilir;
        /// yedek olmadan kanadı bırakmak serbest düşüş demektir ve simde izin verilmez.
        /// </summary>
        public void ReleaseMain()
        {
            if (!ReserveDeployed || MainReleased || ReserveOpen < 0.9f) return;
            MainReleased = true;
            _wing.ReleaseMain();
            _wing.leftBrake = 0f;
            _wing.rightBrake = 0f;
        }
        /// <summary>0..1: yedek altındayken ana kanadın hâlâ uçma (yedeğe karşı çekme) oranı.</summary>
        public float MainWingFlying { get; private set; }
        ReserveChute _reserveChute;

        /// <summary>
        /// Yedeği atar. Yalnızca uçuşta ve bir kez; yeniden kullanmak için simülatör yeniden başlatılır
        /// ya da başlangıç yüksekliğine dönülür (yedek "paketlenir").
        /// </summary>
        public void DeployReserve()
        {
            if (!running || ReserveDeployed) return;
            ReserveDeployed = true;
            ReserveTime = 0f;
            ReserveOpen = 0f;
            _reserveSink = SinkMs;
            _reserveTurn = 0f;
            _mainKilled = 0f;
            _killSide = 0f;
            _swing = Vector2.zero;
            _swingV = new Vector2(Random.Range(-6f, 6f), Random.Range(-6f, 6f));   // açılış şoku bir salınım başlatır
            _resWindInit = false;
            ReserveSwing = Vector2.zero;
            MainWingFlying = 0f;
            CancelAuto();
            if (_man != null) _man.Recover();
            if (_reserveChute == null) _reserveChute = ReserveChute.Create(this);
        }

        /// <summary>Yedeği yeniden paketler (yeni uçuş için).</summary>
        public void RepackReserve()
        {
            ReserveDeployed = false;
            ReserveTime = 0f;
            ReserveOpen = 0f;
            LandedUnderReserve = false;
            MainReleased = false;
            if (_wing != null) _wing.mainReleased = false;
            if (_man != null)
            {
                _man.manualCollapseLeft = 0f;
                _man.manualCollapseRight = 0f;
                _man.groundCurlLeft = 0f;
                _man.groundCurlRight = 0f;
            }
        }

        /// <summary>
        /// Yedek altında hareket. Evreler: fırlatma (hatlar gerilene kadar kanat olduğu gibi düşer), dolma
        /// (açılış şoku: düşüş ve ileri hız hızla azalır) ve iniş. Kare yedek yönlendirilemez; yatayda
        /// rüzgârla sürüklenir. Frenler pilotta kalır: ana kanat etkisiz hale getirilmezse yedeğe karşı
        /// çeker (basitleştirilmiş downplane: artan düşüş, sallanma, dönme); söndürülünce düşüş ≈ 5 m/s olur.
        /// </summary>
        void ReserveStep(float dt)
        {
            ReserveTime += dt;
            ReserveOpen = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((ReserveTime - ReserveThrowS) / ReserveInflateS));
            float load = Mathf.Sqrt(Mathf.Max(40f, _wing.flightWeightKg) / 115f);
            float open = ReserveOpen;

            // Ana kanat pilotun elindedir: frenler çalışmaya devam eder. Yedek açıldıktan sonra ana kanat hâlâ
            // uçuyorsa yedekle birbirine karşı çeker (downplane eğilimi): düşüş artar, sistem sallanır ve
            // döner. Pilot ana kanadı etkisiz hale getirmelidir: tek freni dibe çekmek (o yarı kopar, kanat
            // söner) ya da iki freni birden derin çekmek yeter. Etkisizleşen kanat sönüp arkada sürüklenir.
            float lb = Mathf.Clamp01(_wing.leftBrake), rb = Mathf.Clamp01(_wing.rightBrake);
            float kill = Mathf.Max(Mathf.InverseLerp(0.55f, 0.90f, Mathf.Max(lb, rb)), Mathf.InverseLerp(0.40f, 0.70f, Mathf.Min(lb, rb)));
            // Ana kanat bırakıldıysa artık yedeğe karşı çeken bir şey yoktur; yük de kanadın ağırlığı kadar azalır.
            if (MainReleased)
            {
                kill = 1f;
                _mainKilled = 1f;
                load = Mathf.Sqrt(Mathf.Max(40f, _wing.flightWeightKg - _wing.Properties.gliderWeightKg) / 115f);
            }
            _mainKilled = Mathf.MoveTowards(_mainKilled, kill, (kill > _mainKilled ? 1.6f : 0.9f) * dt);
            float flying = (1f - _mainKilled) * open;          // ana kanadın yedeğe karşı çekme oranı
            MainWingFlying = flying;
            _stalled = false; _spinning = false; _stallTimer = 0f; _spinTimer = 0f;
            _stall = Mathf.MoveTowards(_stall, _mainKilled, 1.5f * dt);
            _spin = Mathf.MoveTowards(_spin, 0f, 2f * dt);
            _spiral = Mathf.MoveTowards(_spiral, 0f, (0.4f + 1.6f * open) * dt);
            if (_man != null)
            {
                // Nasıl söndürüldüğü görünüşü belirler. Tek fren: yalnızca o yarı kopar, kanat o uçtan
                // başlayarak söner ve akımda ip gibi uzayıp sarkar (öbür yarı da yük taşıyamaz, peşinden
                // gelir). İki fren: kanat simetrik stolda, at nalı biçiminde durur.
                float killOne = Mathf.InverseLerp(0.55f, 0.90f, Mathf.Max(lb, rb));
                float killBoth = Mathf.InverseLerp(0.40f, 0.70f, Mathf.Min(lb, rb));
                float sideTarget = killOne > killBoth + 0.05f && Mathf.Abs(rb - lb) > 0.25f ? (rb > lb ? 1f : -1f) : 0f;
                _killSide = Mathf.MoveTowards(_killSide, sideTarget, 2.2f * dt);
                float rope = 0.94f * _mainKilled * Mathf.Abs(_killSide);
                _man.manualCollapseRight = _killSide > 0f ? rope : 0f;
                _man.manualCollapseLeft = _killSide < 0f ? rope : 0f;
                _man.manualStall = Mathf.Max(_mainKilled * (1f - Mathf.Abs(_killSide)), 0.12f * open * (1f - Mathf.Abs(_killSide)));
                _man.manualPitch = Mathf.Lerp(-30f, 32f, flying) * Mathf.Max(open, _mainKilled);
            }

            // Açılış şoku: düşüş dengeli hıza, ileri hız sıfıra iner; dönüş ve yatış söner.
            // Ana kanat uçuyorsa düşüş belirgin biçimde artar ve kanat sistemi ileri çeker.
            float steady = Mathf.Lerp(ReserveSinkMs, 8.2f, flying) * load;
            // Salınan kubbe havayı döker: salınım büyüdükçe düşüş artar.
            steady *= 1f + 0.25f * Mathf.Pow(Mathf.Clamp01(_swing.magnitude / 25f), 2f);
            float targetSink = Mathf.Lerp(Mathf.Max(_reserveSink, 3f), steady, open);
            _reserveSink = Mathf.MoveTowards(_reserveSink, targetSink, (4f + 26f * open) * dt);
            _speed = Mathf.MoveTowards(_speed, 4.5f * flying, (1.5f + 9f * open) * dt);
            // Yatış: yedek altındaki sarkaç salınımı (aşağıda hesaplanır) + uçan ana kanadın sallaması.
            float swing = _swing.x + 16f * flying * Mathf.Sin(ReserveTime * 2.6f) * open;
            _bank = Mathf.MoveTowards(_bank, swing, (25f + 90f * open) * dt);
            _bankV = 0f;
            // Uçan ana kanat fren farkına göre sistemi döndürür; sönünce dönüş durur.
            float turnTarget = flying * (38f * (rb - lb) + 22f * Mathf.Sin(ReserveTime * 0.7f));
            _reserveTurn = Mathf.Lerp(_reserveTurn, turnTarget, 1f - Mathf.Exp(-dt / Mathf.Lerp(2.5f, 0.6f, open)));

            Vector3 canopyPos = transform.position + Vector3.up * 6f;
            AirSample air = AirModel.Sample(canopyPos);
            float heading = transform.eulerAngles.y + _reserveTurn * dt;

            // Sarkaç salınımı: pilot kubbenin altında iki eksende (sağ-sol, ön-arka) sallanır. Kare yedek
            // az sönümlüdür; salınımı rüzgâr darbeleri ve türbülans besler. Sakin havada birkaç derece,
            // darbeli rüzgârda ya da türbülansta 15-25 dereceye çıkar ve yönü sürekli değişir.
            if (!_resWindInit) { _resWind = air.wind; _resWindInit = true; }
            _resWind = Vector3.Lerp(_resWind, air.wind, 1f - Mathf.Exp(-dt / 2.5f));
            Vector3 gust = air.wind - _resWind;
            Quaternion yawOnly = Quaternion.Euler(0f, heading, 0f);
            float gustSide = Vector3.Dot(gust, yawOnly * Vector3.right), gustFore = Vector3.Dot(gust, yawOnly * Vector3.forward);
            float tNow = Time.time;
            float windK = Mathf.Clamp01(AirModel.WindKmh / 25f);
            float drive = 3.0f + 12f * air.turbulence + 7f * AirModel.Gustiness * windK;      // derece/s²
            float nSide = 2f * Mathf.PerlinNoise(tNow * 0.55f, 61.3f) - 1f, nFore = 2f * Mathf.PerlinNoise(tNow * 0.48f, 13.7f) - 1f;
            const float swingOmega = 1.65f, swingZeta = 0.06f;                                // periyot ≈ 3.8 s
            Vector2 swingAcc = new Vector2(
                -swingOmega * swingOmega * _swing.x - 2f * swingZeta * swingOmega * _swingV.x + 6f * gustSide + 2.6f * drive * nSide,
                -swingOmega * swingOmega * _swing.y - 2f * swingZeta * swingOmega * _swingV.y + 6f * gustFore + 2.6f * drive * nFore);
            _swingV += swingAcc * (open * dt);
            _swing += _swingV * dt;
            if (_swing.magnitude > 30f) { _swing = _swing.normalized * 30f; _swingV *= 0.5f; }
            ReserveSwing = _swing;
            transform.rotation = Quaternion.Euler(_swing.y, heading, -_bank);
            Vector3 fwd = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            Vector3 pos = transform.position + fwd * (_speed * dt) + air.wind * dt;
            // Yedeğin düşüş hızı havaya göredir; yere göre düşüş, havanın düşey hareketiyle birlikte hesaplanır:
            // bastırıcıda (çöken hava: termik çevresi, lee) daha hızlı iner, kaldırıcıda (termik, yamaç
            // yükselmesi) yavaşlar; kaldırıcı düşüş hızından güçlüyse yedekle bile yükselir. Türbülans
            // düşeyde sarsar.
            float gustUp = (2f * Mathf.PerlinNoise(Time.time * 1.1f, 17.9f) - 1f) + 0.5f * (2f * Mathf.PerlinNoise(Time.time * 3.7f, 41.3f) - 1f);
            float airVertical = air.lift + 1.5f * air.turbulence * gustUp;
            float vertical = _reserveSink - airVertical;
            pos.y -= vertical * dt;

            float ground = FootprintGround(pos) + GroundContactM;
            Turbulence = air.turbulence;
            AirLiftMs = air.lift;
            WindKmhHere = air.wind.magnitude * 3.6f;
            WindFromDegHere = Mathf.Repeat(Mathf.Atan2(-air.wind.x, -air.wind.z) * Mathf.Rad2Deg, 360f);
            GroundSpeedKmh = (fwd * _speed + air.wind).magnitude * 3.6f;
            if (pos.y <= ground)
            {
                pos.y = ground;
                transform.position = pos;
                Landed = true;
                LandedUnderReserve = true;
                LandingSinkMs = Mathf.Max(0f, vertical);
                LandingEffect(pos, Mathf.Max(LandingSinkMs, 2.5f), 5f);
                LandingSpeedKmh = GroundSpeedKmh;
                _bank = 0f;
                transform.rotation = Quaternion.Euler(0f, heading, 0f);
                StopSim();
                AirSpeedKmh = 0f;
                SinkMs = 0f;
                return;
            }
            transform.position = pos;
            AirSpeedKmh = _speed * 3.6f;
            SinkMs = vertical;
            GlideRatio = vertical > 0.05f ? (GroundSpeedKmh / 3.6f) / vertical : 0f;
        }

        /// <summary>Simülatörün kendi yaptığı hazır hareketler.</summary>
        public enum AutoManeuver { None, Wingover, Spiral, Spin }
        public AutoManeuver Auto { get; private set; }
        float _autoT, _autoSide = 1f, _autoMark;
        int _autoPhase;

        /// <summary>Hazır hareketi başlatır (gerekirse simülatörü de). Frenleri bitene kadar sim yönetir.</summary>
        public void StartAuto(AutoManeuver m)
        {
            if (!running) StartSim();
            if (_man != null) _man.Recover();
            Auto = m;
            _autoT = 0f;
            _autoPhase = 0;
            _autoSide = 1f;
            _autoMark = 0f;
        }

        public void CancelAuto()
        {
            if (Auto == AutoManeuver.None) return;
            Auto = AutoManeuver.None;
            _wing.extraWeightShift = 0f;
        }

        /// <summary>Hazır hareketin o anki adımının kısa açıklaması (panel için).</summary>
        public string AutoStatus { get; private set; }

        void RunAuto(float dt)
        {
            if (Auto == AutoManeuver.None) return;
            _autoT += dt;
            float lt = 0f, rt = 0f, ws = 0f;
            bool done = false;
            switch (Auto)
            {
                case AutoManeuver.Wingover:
                {
                    // Sarkacı kendi doğal ritminde it: yarım periyotta bir taraf değiştir; her yarımın ilk
                    // %86'sında o tarafın freni + ağırlığı verilir, kısa bir an bırakılıp öbür tarafa geçilir.
                    // Fren sürekli tutulursa kanat salınmaz, o yöne spirale girer; bu yüzden zamanlama şarttır.
                    // Uçuş modelindeki yatış sarkacıyla aynı frekans (bedenin asılma boyuna bağlı).
                    float hangM = Enzo3Data.ArcTopHeightXXS * Enzo3Data.Get(_wing.size).scaleRatio;
                    float omegaN = 1.04f * Mathf.Sqrt(9.81f / hangM) * Mathf.Sqrt(Mathf.Clamp(response, 0.4f, 1.6f));
                    float period = 2f * Mathf.PI / (omegaN * 0.893f);          // sönümlü doğal periyot (M beden ≈6,2 s)
                    float half = 0.5f * period;
                    float ph = Mathf.Repeat(_autoT, period);
                    _autoSide = ph < half ? 1f : -1f;
                    bool pull = Mathf.Repeat(ph, half) < 0.86f * half;
                    if (_autoT < 3f * period)
                    {
                        if (pull)
                        {
                            if (_autoSide > 0f) rt = 0.75f; else lt = 0.75f;
                            ws = 0.6f * _autoSide;
                        }
                        AutoStatus = L.T("Wingover: ") + (pull ? (_autoSide > 0f ? L.T("sağ fren") : L.T("sol fren")) : L.T("bırak"))
                                     + L.T(", yatış ") + Mathf.Abs(_bank).ToString("F0") + "°";
                    }
                    else
                    {
                        AutoStatus = L.T("Wingover: çıkış, salınım sönüyor");
                        done = _autoT > 3f * period + 2f && Mathf.Abs(_bank) < 12f || _autoT > 3f * period + 9f;
                    }
                    break;
                }
                case AutoManeuver.Spiral:
                {
                    // Ağırlık + iç fren tutulur, spiral derinleşir; çıkışta iç fren bırakılır ve
                    // kısa bir süre dış frenle dönüş yavaşlatılır.
                    if (_autoT < 10f)
                    {
                        rt = 0.70f;
                        ws = 1f;
                        AutoStatus = L.T("Spiral: giriş, yatış ") + Mathf.Abs(_bank).ToString("F0") + "°";
                    }
                    else if (_autoT < 16f)
                    {
                        lt = 0.30f;
                        ws = -0.4f;
                        AutoStatus = L.T("Spiral: çıkış, dış fren");
                    }
                    else
                    {
                        AutoStatus = L.T("Spiral: çıkış");
                        done = _spiral < 0.02f && Mathf.Abs(_bank) < 12f || _autoT > 24f;
                    }
                    break;
                }
                case AutoManeuver.Spin:
                {
                    // 0: iki frenle yavaşla. 1: sağ fren dibe, sol hafif -> sağ yarı kopar.
                    // 2: ~2 tur tut. 3: eller yukarı, akımın yapışmasını bekle. 4: öne-yana atılmayı atılmanın
                    // büyüklüğüne göre frenle yakala. 5: hafif frenle sönümle, hızın toparlanmasını bekle.
                    if (_autoPhase == 0)
                    {
                        lt = rt = 0.60f;
                        AutoStatus = L.T("Spin: yavaşlama (") + AirSpeedKmh.ToString("F0") + L.T(" km/h)");
                        if (_autoT > 3f) _autoPhase = 1;
                    }
                    else if (_autoPhase == 1)
                    {
                        lt = 0.45f;
                        rt = 1f;
                        AutoStatus = L.T("Spin: sağ fren dipte");
                        if (_spinning) { _autoPhase = 2; _autoMark = _autoT; }
                        else if (_autoT > 9f) done = true;
                    }
                    else if (_autoPhase == 2)
                    {
                        lt = 0.15f;
                        rt = 1f;
                        AutoStatus = L.T("Spin: dönüyor (") + (_autoT - _autoMark).ToString("F1") + " s)";
                        if (_autoT - _autoMark > 3.2f) { _autoPhase = 3; _autoMark = _autoT; }
                    }
                    else if (_autoPhase == 3)
                    {
                        // Eller yukarı: akım yapışana ve kanat öne atılmaya başlayana kadar beklenir.
                        float k = _autoT - _autoMark;
                        AutoStatus = _spin > 0.25f ? L.T("Spin: fren bırakıldı, kanat hâlâ dönüyor") : L.T("Spin: akım yapıştı, kanat öne atılıyor");
                        float pitchNow = _man != null ? _man.PitchDeg : 0f;
                        if ((k > 0.5f && pitchNow > 14f) || k > 2.2f) { _autoPhase = 4; _autoMark = _autoT; }
                    }
                    else if (_autoPhase == 4)
                    {
                        // Yakalama: atılma ne kadar büyükse o kadar fren; kanat geri gelmeye başlayınca bırakılır.
                        float k = _autoT - _autoMark;
                        float pitchNow = _man != null ? _man.PitchDeg : 0f;
                        lt = rt = Mathf.Clamp(0.22f + pitchNow / 85f, 0.22f, 0.60f);
                        // Yana dalışı karşı ağırlıkla dengele.
                        ws = Mathf.Clamp(-_bank / 45f, -0.7f, 0.7f);
                        AutoStatus = L.T("Spin: öne atılmayı yakala (%") + (lt * 100f).ToString("F0") + L.T(" fren)");
                        if ((k > 0.5f && pitchNow < 7f) || k > 2.8f) { _autoPhase = 5; _autoMark = _autoT; }
                    }
                    else
                    {
                        // Sönümleme: hafif frenle kanat pilotun üstüne oturana ve hız toparlanana kadar.
                        float k = _autoT - _autoMark;
                        lt = rt = k < 1.6f ? 0.15f : 0.08f;
                        ws = Mathf.Clamp(-_bank / 60f, -0.5f, 0.5f);
                        AutoStatus = L.T("Spin: sönümleme, hız toparlanıyor (") + AirSpeedKmh.ToString("F0") + L.T(" km/h)");
                        done = k > 3.0f && Mathf.Abs(_bank) < 10f && _speed > 0.8f * TrimSpeedKmh / 3.6f || k > 8f;
                    }
                    break;
                }
            }
            if (done)
            {
                Auto = AutoManeuver.None;
                AutoStatus = null;
                ws = 0f;
            }
            float r = 4f * dt;
            _wing.leftBrake = Mathf.MoveTowards(_wing.leftBrake, lt, r);
            _wing.rightBrake = Mathf.MoveTowards(_wing.rightBrake, rt, r);
            _wing.extraWeightShift = Mathf.MoveTowards(_wing.extraWeightShift, ws, 2.5f * dt);
        }
        public bool Spinning { get { return _spinning; } }
        float _spiral;         // 0..1: dönüş tutuldukça derinleşen spiral

        public float Spiral { get { return _spiral; } }

        public bool Stalled { get { return _stalled; } }
        /// <summary>0..1: stola ne kadar yaklaşıldığı (1 olunca stol başlar).</summary>
        public float StallProgress { get { return _stalled ? 1f : Mathf.Clamp01(_stallTimer); } }

        void Awake()
        {
            _wing = GetComponent<ParagliderWing>();
            _man = GetComponent<WingManeuvers>();
        }

        public float HeightAboveGround
        {
            get { return transform.position.y - SimEnvironment.SurfaceHeight(transform.position.x, transform.position.z); }
        }

        public void Toggle()
        {
            if (running) StopSim();
            else StartSim();
        }

        public void StartSim()
        {
            if (_man == null) _man = GetComponent<WingManeuvers>();
            if (Landed || HeightAboveGround < GroundContactM + 1f)
            {
                Vector3 p = transform.position;
                p.y = SimEnvironment.SurfaceHeight(p.x, p.z) + SimEnvironment.StartHeightAboveGround;
                transform.position = p;
            }
            Landed = false;
            running = true;
            // Gözlük: uçuş başlarken görünüm o anki baş konumuna ve bakış yönüne ortalanır.
            if (VRBridge.Active) VRBridge.RecenterRequest = true;
            // Her uçuş ayarlardaki başlangıç saatinde başlar (varsayılan 13:00, temmuz); saat gerçek hızda akar ve
            // termikler güneşi izler.
            AirModel.TimeOfDay = AirModel.StartHour;
            RepackReserve();
            _speed = TrimSpeedKmh / 3.6f;
            if (_man != null)
            {
                _man.Recover();
                _man.floorAgl = GroundContactM;
                _man.pilotControlled = true;
            }
        }

        public void StopSim()
        {
            running = false;
            _stalled = false;
            _stall = 0f;
            _spiral = 0f;
            _spin = 0f;
            _spinning = false;
            _spinTimer = 0f;
            _stallTimer = 0f;
            _accel = 0f;
            _bankLoad = 0f;
            _spinExitKick = 0f;
            _stallExitKick = 0f;
            _backfly = 0f;
            _para = 0f;
            _stallEntryT = 99f;
            _airPitch = 0f;
            _windInit = false;
            _collapseRisk = 0f;
            Auto = AutoManeuver.None;
            AutoStatus = null;
            if (_man != null)
            {
                _man.floorAgl = 25f;
                _man.pilotControlled = false;
                _man.forceStallRequest = false;
                _man.manualStall = 0f;
                _man.manualPitch = 0f;
                _man.manualCollapseLeft = 0f;
                _man.manualCollapseRight = 0f;
                _man.groundCurlLeft = 0f;
                _man.groundCurlRight = 0f;
            }
        }

        bool _showPilotBefore = true;

        void Update()
        {
            if (!Application.isPlaying || _wing == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            // VR: kamera pilotun gözüne oturur (VRRig bu konumu okur); gözlük etkinken kanat birinci şahıs çizilir
            // (harness, gövde, kollar ve tutamaklar görünür; yalnızca baş çizilmez), başlat / durdur isteği ve
            // kumanda çubuğundan hızlandırıcı uygulanır.
            VRBridge.SeatPosition = _wing.PilotEyeWorld;
            VRBridge.SeatRotation = transform.rotation * Quaternion.Euler(-VRBridge.SeatReclineDeg, 0f, 0f);
            VRBridge.HasSeat = true;
            if (VRBridge.SeatPositionNow == null)
            {
                VRBridge.SeatPositionNow = () => _wing != null ? _wing.PilotEyeWorld : VRBridge.SeatPosition;
                VRBridge.SeatRotationNow = () => this != null
                    ? transform.rotation * Quaternion.Euler(-VRBridge.SeatReclineDeg, 0f, 0f) : VRBridge.SeatRotation;
            }
            VRBridge.Flying = running;
            if (VRBridge.Active)
            {
                if (!_wing.firstPerson) { _wing.firstPerson = true; _wing.showPilot = true; }
                if (VRBridge.ToggleRequest) Toggle();
                _wing.speedBar = Mathf.Clamp01(_wing.speedBar + 0.6f * VRBridge.SpeedBarRate * dt);
            }
            else
            {
                // Masaüstü / telefon: pilot gözünden bakış açıksa kanat birinci şahıs çizilir (gövde görünür).
                bool fp = OrbitCamera.PilotView;
                if (_wing.firstPerson != fp)
                {
                    if (fp) { _showPilotBefore = _wing.showPilot; _wing.showPilot = true; }
                    else _wing.showPilot = _showPilotBefore;
                    _wing.firstPerson = fp;
                }
            }
            VRBridge.ToggleRequest = false;
            ReadGamepad(dt);
            if (!running)
            {
                // Dururken yatış sıfıra döner.
                if (Mathf.Abs(_bank) > 0.05f)
                {
                    _bank = Mathf.MoveTowards(_bank, 0f, 40f * dt);
                    transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, -_bank);
                }
                return;
            }

            if (ReserveDeployed)
            {
                ReserveStep(dt);
                return;
            }

            RunAuto(dt);

            // Hızlandırıcıdayken eller B kolonlarındadır: B çekişi hücum açısını az değiştirir,
            // fren gibi kanadı stola / spine sokmaz.
            float bScale = 1f - 0.65f * _wing.BHandleMode;
            float left = Mathf.Clamp01(_wing.leftBrake) * bScale;
            float right = Mathf.Clamp01(_wing.rightBrake) * bScale;
            float both = Mathf.Min(left, right);
            float bar = Mathf.Clamp01(_wing.speedBar);
            // Kılavuz: "B hatlarını sertçe çekmek tam stolla sonuçlanır" (Enzo 3'te B-stol yapılamaz). Küçük B girdisi
            // hücum açısını az değiştirir (yukarıdaki ölçek), ama iki tutamak birden dibe çekilirse kanat stola girer.
            float rawBoth = Mathf.Min(Mathf.Clamp01(_wing.leftBrake), Mathf.Clamp01(_wing.rightBrake));
            bool bMode = _wing.BHandleMode > 0.5f;
            bool bFirm = bMode && rawBoth > 0.85f;          // stola sokan sert çekiş
            bool bHeld = bMode && rawBoth > 0.50f;          // stolu sürdüren çekiş
            // Asılma boyu (karabinadan kanopiye, kolon dahil): CCC hat tablosundan, bedenle ölçeklenir
            // (XXS 7,42 m ... M 8,26 m ... XL 8,76 m). Sarkaç frekansı ve kanopinin hava örnekleme yüksekliği buna bağlıdır.
            Enzo3SizeSpec spec = Enzo3Data.Get(_wing.size);
            float lineM = Enzo3Data.ArcTopHeightXXS * spec.scaleRatio;

            // --- Polar ---
            float load = Mathf.Sqrt(Mathf.Max(40f, _wing.flightWeightKg)
                                    / Mathf.Max(40f, ParagliderWing.OptimumWeightKg(_wing.size)));
            float vTrim = TrimSpeedKmh / 3.6f;
            float vBar = Mathf.Lerp(vTrim, TopSpeedKmh / 3.6f, bar);
            // Kılavuz: "yarım hızlandırıcıya kadar süzülüş açısı ve kararlılık belirgin biçimde bozulmaz". Kaybın
            // yalnızca %12'si ilk yarıdadır, gerisi ikinci yarıda gelir (oranlar tahmin; Ozone polar yayımlamıyor).
            float glideLoss = bar < 0.5f ? 0.12f * (bar / 0.5f)
                : Mathf.Lerp(0.12f, 1f, Mathf.Pow((bar - 0.5f) / 0.5f, 1.4f));
            float glideBar = Mathf.Lerp(TrimGlide, TopGlide, glideLoss);
            float sink = vBar / glideBar;
            // Simetrik fren: yavaşlar; az frende çöküş hafif azalır, çok frende hızla artar.
            float vBrake = Mathf.Lerp(vBar, MinSpeedKmh / 3.6f, Mathf.Pow(both, 0.8f));
            // Eğri gerçek uçuş kaydına göre yumuşatıldı (çıkarım, doğrudan ölçüm değil): pilot bütün gün
            // 29-30 km/h ile termik döndüğü için asgari düşüş ~33 km/h'de (%35 fren), termik hızında
            // (%60 fren) düşüş trimdekinin yalnızca ~%5 üstünde olmalı. Stola yakın bölüm aynı kaldı.
            float brakeSink = both < 0.35f ? Mathf.Lerp(1f, 0.92f, both / 0.35f)
                : both < 0.6f ? Mathf.Lerp(0.92f, 1.05f, (both - 0.35f) / 0.25f)
                : both < 0.8f ? Mathf.Lerp(1.05f, 1.60f, (both - 0.6f) / 0.2f)
                : Mathf.Lerp(1.60f, 4.6f, (both - 0.8f) / 0.2f);
            sink *= brakeSink;
            // Tek taraflı fren de biraz sürükleme yaratır.
            float diffBrake = Mathf.Abs(right - left);
            vBrake *= 1f - 0.10f * diffBrake;
            float vTarget = vBrake * load;
            sink *= load;

            // Kapanma / stol sırasında ileri hız düşer (düşüşü WingManeuvers ekler).
            CanopyState cs = _wing.canopyState;
            float upset = Mathf.Max(cs.frontal, cs.stall, 0.6f * Mathf.Max(cs.collapseLeft, cs.collapseRight));
            vTarget *= 1f - 0.65f * Mathf.Clamp01(upset);
            // Spiralde kanat hızlanır (yük katsayısı artar).
            vTarget *= 1f + 0.75f * _spiral;

            // --- Stol: iki fren uzun süre tam çekili kalırsa kanat hızını yitirir ve stola girer ---
            // Tam frende ~1.5 s, %85 frende ~4 s sürer; fren %80'in altına inince sayaç geri sarar.
            bool maneuver = _man != null && _man.Current != ManeuverKind.None;
            if (_man != null && _man.forceStallRequest)
            {
                // "Stola gir": kanat stola sokulur; çıkış pilotun ellerini kaldırmasına bağlıdır.
                _man.forceStallRequest = false;
                _stalled = true;
                _forcedStallT = 1.5f;
                _stallEntryT = 0f;
            }
            _forcedStallT = Mathf.Max(0f, _forcedStallT - dt);
            // Stol çıkışının ilk anlarında kanat henüz uçmuyordur (hız düşük): öne atılmayı yakalamak için fren erken ve
            // fazla çekilirse akım yeniden kopar ve kanat tekrar stola düşer. Yakalama, kanat pilotun önüne geçerken
            // ölçülü frenle (%30-50) yapılmalıdır.
            if (!_stalled && _sinceStallExit < 1.4f && both > 0.55f && _speed < 0.70f * vTrim * load)
            {
                _stalled = true;
                _stallEntryT = 0f;
                _stallTimer = 1f;
            }
            if (!_stalled)
            {
                // Kapanma sürerken de geçerlidir: derin fren kapanmış kanadı da stola sokar.
                // Stol frenle değil hızla gelir: derin fren kanadı önce yavaşlatır, akım ancak hız stol hızına
                // inince kopar. Hızlı uçarken freni dibe çekmek bu yüzden daha uzun sürer; zaten asgari
                // hızda uçan kanat biraz daha frenle hemen kopar.
                // Kılavuz: "kapanmış kanat fiilen daha küçük bir kanattır; kanat yükü ve stol hızı artar, normalden
                // daha az frenle stola / spine girer". Kapanma oranına göre stol freni %80'den %58'e kadar iner.
                float shut = Mathf.Clamp01(Mathf.Max(cs.frontal, Mathf.Max(cs.collapseLeft, cs.collapseRight)));
                float stallAt = 0.80f - 0.22f * shut;
                if (both > stallAt)
                {
                    float slowK = Mathf.Clamp01((0.80f - _speed / (vTrim * load)) / 0.16f);
                    _stallTimer += Mathf.Lerp(0.18f, 0.68f, (both - stallAt) / 0.2f) * Mathf.Lerp(0.45f, 1.6f, slowK) * dt;
                }
                else if (bFirm) _stallTimer += 0.70f * dt;                 // B tutamakları dipte: ~1,5 s'de stol
                else _stallTimer = Mathf.Max(0f, _stallTimer - 0.8f * dt);
                if (_stallTimer >= 1f)
                {
                    _stalled = true;
                    _stallEntryT = 0f;
                    if (maneuver && _man != null)
                    {
                        _man.Recover();   // stol kapanmanın yerini alır
                        maneuver = false;
                    }
                }
            }
            else if (_stalled && !bHeld && (both < StallReleaseBrake || (bar > 0.30f && both < 0.45f)) && _forcedStallT <= 0f)
            {
                // Frenler bırakıldı: kanat yeniden uçmaya başlar ve sertçe öne atılır. Pilot atılmayı
                // simetrik frenle yakalamazsa kanat pilotun önüne dalar ve hücum kenarı kapanır.
                _stalled = false;
                _stallTimer = 0f;
                // Atılmanın büyüklüğü bırakma anına bağlıdır: kanat ne kadar gerideyse o kadar uzun yol alıp
                // hızlanır. Önce geri uçuşta (backfly) kanat doldurulup pilotun üstüne getirilmişse atılma
                // yarıdan azdır; derin stoldan, kanat arkadayken bırakmak en sert atılmayı verir.
                float pitchAtRelease = _man != null ? _man.PitchDeg : 0f;
                float behind = Mathf.Clamp(0.85f + (-pitchAtRelease - 10f) / 45f, 0.6f, 1.35f);
                _exitWasBackfly = _backfly > 0.6f;
                // Paraşütal stoldan çıkışta kanat zaten pilotun üstündedir: atılma küçüktür.
                _stallExitKick = (_exitWasBackfly ? 0.45f : 1f) * behind * Mathf.Lerp(1f, 0.45f, _para);
                // İki yarı aynı anda dolmaz: önce dolan yarı öne geçer, kanat o yöne doğru yatıp sapar.
                // Geri uçuştan temiz çıkışta bu düzensizlik küçüktür.
                float uneven = (_exitWasBackfly ? 0.35f : 1f) * behind;
                _bankV += Random.Range(-1f, 1f) * 24f * uneven;
                _yawKick = Random.Range(-1f, 1f) * 30f * uneven;
                _sinceStallExit = 0f;
                // Asimetrik bırakma: bir fren hâlâ derindeyse o yarı stolda kalır, diğeri uçmaya başlar -> spin.
                if (Mathf.Max(left, right) > 0.6f && Mathf.Abs(right - left) > 0.35f)
                {
                    _spinning = true;
                    _spinDir = right >= left ? 1f : -1f;
                    _spinTimer = 0f;
                    _spinHeld = 0f;
                }
            }
            // Kanat stoldan bir anda çıkmaz: hücreler ortadan uçlara doğru yaklaşık bir saniyede dolar.
            _stall = Mathf.MoveTowards(_stall, _stalled ? 1f : 0f, (_stalled ? 1.6f : 1.15f) * dt);
            if (_stall > 0.001f)
            {
                // Tam stolda kanat uçmayı bırakır ve pilotla birlikte geriye kayar (tail slide / backfly):
                // ileri hız sıfırı geçip hafif negatife düşer.
                // Geri uçuş (backfly): stoldayken eller biraz kaldırılırsa (fren %45-75) kanat açıklığı boyunca
                // yeniden dolar, pilotun üstünde durur ve düzgünce geriye uçar; düşüş azalır, çırpınma diner.
                // Kontrollü çıkışın hazırlık evresidir.
                // Paraşütal (derin) stol: kanat tepede ve açık görünür ama uçmaz; ileri hız neredeyse yoktur, kanat
                // dikine iner (kılavuz: "düzgün toparlamış gibi görünür ama tam ileri hareket olmadan dikine inmeyi sürdürür").
                float stallV = Mathf.Lerp(Mathf.Lerp(StallBackSpeedMs, -3.2f, _backfly), 1.2f, _para);
                float stallSink = Mathf.Lerp(Mathf.Lerp(8.8f, 6.0f, _backfly), 5.2f, _para);
                vTarget = Mathf.Lerp(vTarget, stallV, _stall);
                sink = Mathf.Lerp(sink, stallSink * load, _stall);
            }
            if (_stalled) _stallEntryT += dt;
            bool backflyZone = _stalled && _forcedStallT <= 0f && both >= 0.45f && both < 0.75f && _stallEntryT > 1.2f;
            _backfly = Mathf.MoveTowards(_backfly, backflyZone ? 1f : 0f, (backflyZone ? 0.9f : 2.5f) * dt);
            // Stoldayken frenler geri uçuş bölgesinin altına indirilip tamamen bırakılmazsa: paraşütal stol.
            bool paraZone = _stalled && !bHeld && _forcedStallT <= 0f && both < 0.45f && _stallEntryT > 1.2f;
            _para = Mathf.MoveTowards(_para, paraZone ? 1f : 0f, (paraZone ? 0.8f : 2.5f) * dt);

            // --- Tek taraflı stol / negatif dönüş (spin) ---
            // Mekanizma: bir yarıya, o yarının hızına göre fazla fren verilirse hücum açısı kritik açıyı aşar,
            // akım kopar; o yarı ileri gitmeyi bırakıp geriye kayar, diğer yarı uçmaya devam eder ve kanat
            // kendi içindeki bir eksen etrafında "yassı" döner. Spiralden farkı: hız düşük, G düşük, iç fren
            // basıncı kaybolur.
            //  - Stol freni hıza bağlıdır: trim hızında ve üstünde tek frenin tamamı bile yetmez (kanat
            //    yalnızca yatar / spirale girer); termik hızında (≈30 km/h) %85, stol hızına yakın %72 yeter.
            //  - Dönüşün içindeki yarı daha yavaş uçar: yavaş ve dar dönüşte iç fren daha erken koparır.
            //  - Asimetrik kapanmada uçan alan küçülür: açık tarafa fazla fren (aşırı düzeltme) spine sokar.
            //  - Histerezis: akım, kopma noktasındaki frende geri yapışmaz; fren %40'ın altına inmelidir.
            // Çıkış: iç freni bırak -> kanat öne ve yana atılır (spin ne kadar sürdüyse o kadar sert),
            // atılma simetrik frenle yakalanır. İki fren birden derin çekilirse spin tam stola çevrilir.
            {
                float sideSign = right >= left ? 1f : -1f;
                float bSide = Mathf.Max(left, right);
                bool collapsing = _man != null && (_man.Current == ManeuverKind.AsymmetricLeft
                                                   || _man.Current == ManeuverKind.AsymmetricRight);
                if (!_spinning)
                {
                    float spinRate = 0f;
                    if (diffBrake > 0.45f && !_stalled && (!maneuver || collapsing))
                    {
                        float yaw = 9.81f * Mathf.Tan(Mathf.Clamp(_bank, -35f, 35f) * Mathf.Deg2Rad) / Mathf.Max(_speed, 4f);
                        float vHalf = _speed - sideSign * yaw * 1.2f;     // frenlenen yarının hızı
                        float vr = vHalf / (vTrim * load);
                        // Termik dönüşünde (≈30 km/h, iç fren %60-85) kanat kopmaz; kopma için ya stol hızına
                        // (≈25 km/h) yaklaşmak ya da yavaş uçuşta iç freni dibe çekmek gerekir.
                        float stallBrake = Mathf.Lerp(0.72f, 1.05f, Mathf.Clamp01((vr - 0.62f) / 0.33f));
                        stallBrake -= 0.30f * Mathf.Max(cs.collapseLeft, cs.collapseRight);
                        float excess = Mathf.Clamp01((bSide - stallBrake) / 0.15f);
                        float slowness = Mathf.Clamp01((1f - vr) / 0.30f);
                        SpinMargin = stallBrake - bSide;
                        // Hızla yatış değiştiren (salınan) kanatta akım daha geç kopar.
                        float swinging = Mathf.Clamp01(Mathf.Abs(_bankV) / 40f);
                        spinRate = excess * Mathf.Lerp(0.3f, 1.4f, slowness * slowness) * (1f - 0.7f * swinging);
                        // Tek fren dibe çekilip tutulursa hız ne olursa olsun o yarı sonunda kopar (≈5-6 s).
                        // Kopma birden olmaz: önce o taraf yumuşar, kanat yavaşlar ve çöker (uyarı evresi);
                        // bu evrede fren bırakılırsa kanat hemen toparlar. Tutmaya devam edilirse spin başlar.
                        spinRate = Mathf.Max(spinRate, Mathf.InverseLerp(0.88f, 1f, bSide) * 0.24f * (1f - 0.6f * swinging));
                    }
                    if (spinRate > 0.001f) _spinTimer += spinRate * dt;
                    else _spinTimer = Mathf.Max(0f, _spinTimer - 1.6f * dt);   // fren bırakılınca çabuk toparlar
                    if (_spinTimer >= 1f)
                    {
                        _spinning = true;
                        _spinDir = sideSign;
                        _spinTimer = 0f;
                        _spinHeld = 0f;
                        if (collapsing && _man != null) _man.Recover();   // spin kapanmanın yerini alır
                    }
                }
                else
                {
                    float held = _spinDir > 0f ? right : left;
                    _spinHeld += dt;
                    if (held < 0.25f)
                    {
                        // Akım geri yapıştı: kanat öne ve dönüş yönüne doğru atılır.
                        _spinning = false;
                        _spinExitKick = Mathf.Clamp01(0.50f + _spinHeld / 2.5f);
                        // Atılma simetrik değildir: uçan yarı önde olduğu için kanat dönüş yönüne doğru
                        // yana da dalar (yatış darbesi).
                        _bankV += _spinDir * 55f * _spinExitKick;
                    }
                    else if (both > 0.70f)
                    {
                        // İki fren de derin: spin tam stola çevrildi (simetrik başlangıç noktası).
                        _spinning = false;
                        _stalled = true;
                        _forcedStallT = 0.5f;
                    }
                }
                // Uyarı evresi: sayaç %30'u geçince frenlenen taraf yumuşamaya, kanat yavaşlayıp çökmeye başlar.
                SpinWarning = _spinning ? 0f : Mathf.Clamp01((_spinTimer - 0.30f) / 0.70f);
                if (SpinWarning > 0.001f)
                {
                    vTarget *= 1f - 0.22f * SpinWarning;
                    sink *= 1f + 0.5f * SpinWarning;
                }
                // Çıkış ani değildir: fren bırakıldıktan sonra akımın kopan yarıya geri yapışması zaman alır
                // ve kanat dönme ataletiyle yarım tur kadar daha döner; dönüş giderek yavaşlar.
                _spin = Mathf.MoveTowards(_spin, _spinning ? 1f : 0f,
                    (_spinning ? 2.5f : 0.30f + 0.6f * (1f - _spin)) * dt);
                if (_spin > 0.001f)
                {
                    vTarget = Mathf.Lerp(vTarget, 2f, _spin);
                    sink = Mathf.Lerp(sink, Mathf.Max(sink, 6.5f * load), _spin);
                }
                // Çıkış atılması simetrik frenle sönümlenir; fren yoksa kanat pilotun önüne dalar.
                _spinExitKick = Mathf.MoveTowards(_spinExitKick, 0f, (0.4f + 1.2f * both) * dt);
                _stallExitKick = Mathf.MoveTowards(_stallExitKick, 0f, (0.7f + 1.8f * both) * dt);
            }

            // Rakkas enerjisi: pilot kanadın altından geçerken (yatış hızı en yüksekken) yükseklik hıza
            // döner, tepe noktasında (yatış hızı sıfır) hız yeniden yüksekliğe çevrilir.
            float swing = Mathf.Clamp01(Mathf.Abs(_bankV) / 70f);
            vTarget *= 1f + 0.35f * swing * (1f - _stall) * (1f - _spin);

            // Hız değişimi: fren çekince çabuk yavaşlar; bırakınca (özellikle stoldan çıkarken) hızla toparlar.
            float prevSpeed = _speed;
            float resp = Mathf.Clamp(response, 0.4f, 1.6f);
            float rate = vTarget < _speed ? (_stalled ? 8f : 3.6f * resp)
                : Mathf.Lerp(3.2f * resp, 7f, Mathf.Clamp01((vTarget - _speed) / 8f));
            _speed = Mathf.MoveTowards(_speed, vTarget, rate * dt);
            float a = (_speed - prevSpeed) / Mathf.Max(dt, 1e-4f);
            _accel = Mathf.Lerp(_accel, a, 1f - Mathf.Exp(-dt / 0.12f));
            // --- Hava kütlesi: rüzgâr, termik, yamaç yükselmesi, lee çöküşü, türbülans ---
            // Kanopi pilotun ~7 m üstündedir; iki kanat ucu ayrı ayrı örneklenir (bir uç termikteyse
            // o taraf kalkar ve kanat termikten dışarı yatmak ister).
            Vector3 canopyPos = transform.position + Vector3.up * lineM;
            AirSample air = AirModel.Sample(canopyPos);
            Vector3 spanDir = Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * Vector3.right;
            float tipM = 0.5f * spec.projectedSpanM;                       // izdüşüm açıklığının yarısı (XXS 4,7 ... XL 5,55 m)
            float liftRight = AirModel.Sample(canopyPos + spanDir * tipM).lift;
            float liftLeft = AirModel.Sample(canopyPos - spanDir * tipM).lift;
            float tn = Time.time;
            float gustRoll = 2f * Mathf.PerlinNoise(tn * 1.7f, 3.3f) - 1f;
            float gustPitch = 2f * Mathf.PerlinNoise(tn * 1.3f, 27.1f) - 1f;
            float gustUp = (2f * Mathf.PerlinNoise(tn * 1.1f, 17.9f) - 1f) + 0.5f * (2f * Mathf.PerlinNoise(tn * 3.7f, 41.3f) - 1f);
            // Rüzgâr darbesi: anlık rüzgârın son birkaç saniyenin ortalamasından farkı. Kanat ataleti
            // yüzünden darbeyi önce hava hızı değişimi olarak hisseder: karşıdan darbe kanadı kaldırır ve
            // geriye yatırır, arkadan darbe (ya da darbenin kesilmesi) düşürür ve öne atar; yandan darbe
            // rüzgâr üstü kanadı kaldırıp kanadı yatırır.
            if (!_windInit) { _windSmooth = air.wind; _windInit = true; }
            _windSmooth = Vector3.Lerp(_windSmooth, air.wind, 1f - Mathf.Exp(-dt / 2.5f));
            Vector3 gustVec = air.wind - _windSmooth;
            Vector3 noseDir = Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * Vector3.forward;
            float gustHead = -Vector3.Dot(gustVec, noseDir);       // + = karşıdan darbe
            float gustCross = Vector3.Dot(gustVec, spanDir);       // + = soldan sağa darbe
            GustKmh = gustVec.magnitude * 3.6f;
            WindFromDegHere = Mathf.Repeat(Mathf.Atan2(-air.wind.x, -air.wind.z) * Mathf.Rad2Deg, 360f);
            float airLift = air.lift + 1.5f * air.turbulence * gustUp + 0.30f * gustHead;
            // Kaldırmaya girerken kanat geride kalır, çıkarken öne atılır.
            float dLift = (air.lift - _airLiftPrev) / Mathf.Max(dt, 1e-4f);
            _airLiftPrev = air.lift;
            _airPitch = Mathf.Lerp(_airPitch, Mathf.Clamp(-9f * dLift - 2.4f * gustHead, -20f, 20f), 1f - Mathf.Exp(-dt / 0.35f));
            // Bulut içi: görüş kapanır, hava daha sarsıntılıdır.
            CloudDensity = AirModel.CloudDensity(canopyPos);
            air.turbulence = Mathf.Clamp01(air.turbulence + 0.22f * CloudDensity * AirModel.TurbulenceGain);
            Turbulence = air.turbulence;
            AirLiftMs = air.lift;
            WindKmhHere = air.wind.magnitude * 3.6f;

            // Son girilen termik (radar göstergesi için).
            if (air.thermalIndex >= 0 && air.thermal > 0.6f && air.thermalIndex < AirModel.Thermals.Count)
                LastThermal = AirModel.Thermals[air.thermalIndex];

            // Türbülansta kapanma: hava sertliği zorluk ayarıdır. %50'de (dahil) başlar: seyrek, küçük uç
            // kapanmaları. Sürgü yükseldikçe eşik düşer (daha hafif türbülans da kapatır), kapanmalar
            // sıklaşır, büyür (%100'de açıklığın dörtte üçüne kadar) ve önden kapanma payı artar.
            // Eller yukarıda ve hızlandırıcıda risk yüksektir; hafif frenle (aktif pilotaj) kanat basınçlı
            // kalır ve risk düşer, ama zorluk arttıkça bu koruma da zayıflar.
            float harsh = AirModel.Difficulty;
            float collapseThr = Mathf.Lerp(0.42f, 0.16f, harsh);
            if (_man != null && AirModel.CollapsesOn && _man.Current == ManeuverKind.None && !_stalled && !_spinning
                && air.turbulence > collapseThr)
            {
                float guard = both > 0.12f && both < 0.5f ? Mathf.Lerp(0.30f, 0.55f, harsh) : 1f;
                _collapseRisk += (air.turbulence - collapseThr) * (0.5f + 1.9f * harsh) * guard * (1f + 1.5f * bar) * dt;
                if (_collapseRisk > _collapseAt)
                {
                    _collapseRisk = 0f;
                    _collapseAt = Random.Range(0.6f, 1.5f);
                    if (Random.value > Mathf.Lerp(0.18f, 0.36f, harsh))
                        _man.TriggerAt(Random.value < 0.5f ? ManeuverKind.AsymmetricLeft : ManeuverKind.AsymmetricRight,
                            Random.Range(0.18f, 0.34f) + 0.42f * harsh);
                    else
                        _man.TriggerAt(ManeuverKind.Frontal, Random.Range(0.25f, 0.45f) + 0.45f * harsh);
                    maneuver = true;
                }
            }
            else _collapseRisk = Mathf.Max(0f, _collapseRisk - 0.2f * dt);

            // Sarkaç: kanat yavaşlarken pilot ileri savrulur (kanat geride kalır), hızlanırken kanat öne atılır.
            if (_man != null)
            {
                _man.manualStall = Mathf.Max(_stall * Mathf.Lerp(1f, 0.50f, _backfly) * Mathf.Lerp(1f, 0.30f, _para),
                                             0.55f * _spin, 0.20f * SpinWarning);
                // Kapanmanın şiddeti dinamik basınçla (hızın karesi) artar: hızlandırıcıda kapanma serttir.
                _man.difficulty = AirModel.Difficulty;
                _man.energy = Mathf.Clamp(Mathf.Pow(_speed / (vTrim * load), 2f) * (1f + 0.35f * bar), 0.7f, 1.9f);
                _man.manualPitch = maneuver ? 0f : 0.95f * resp * Mathf.Atan2(_accel, 9.81f) * Mathf.Rad2Deg
                                              // Stol: akım koptuğu an kanat frenlenir, pilot ataletle öne savrulur
                                              // (kanat sertçe arkaya düşer); sonra pilot altına sallanır ve kanat
                                              // arkada asılı kalır. Geri uçuşta kanat pilotun üstüne yaklaşır.
                                              - (Mathf.Lerp(30f, 9f, _backfly) * Mathf.Lerp(1f, 0.25f, _para) + 30f * Mathf.Exp(-_stallEntryT / 0.55f)) * _stall
                                              // Derin stolda kanat pilotun üstünde öne-arkaya sallanır (yunuslama salınımı).
                                              - 6f * Mathf.Sin(_stallEntryT * 1.7f) * _stall * (1f - _backfly) * (1f - _para)
                                              - 10f * _spin
                                              + 40f * _spinExitKick * (1f - _spin)   // spin çıkışında, akım yapışınca öne atılma
                                              + 48f * _stallExitKick * Mathf.Clamp01(1f - 1.0f * both)   // stol çıkışında sert öne atılma; simetrik fren keser
                                              + _airPitch + 12f * air.turbulence * gustPitch;
            }

            // --- Dönüş: fren farkı + ağırlık kaydırma yatış verir, yatış dönüş hızını belirler ---
            // Ağırlık tek başına yumuşak döndürür; asıl yatışı fren farkı verir.
            // Pilot derin fren çektiği yana kendiliğinden yatar: fren farkı %35'i geçince ağırlık o yana kaymaya başlar,
            // %62'de (bir fren %70, öbürü dinlenme konumunda) tamdır. Böylece çubukla çekilen %70 fren, hazır
            // hareketlerin "%70 fren + tam ağırlık" girdisiyle aynı dönüşü verir; çubuğu yana itmek gerekmez.
            // Hafif frenle yapılan termik dönüşü (fark < %35) değişmez. Çubukla / hazır hareketle verilen ağırlık eklenir.
            float brakeDiff = right - left;
            float lean = Mathf.Sign(brakeDiff) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.62f, Mathf.Abs(brakeDiff)));
            float weight = Mathf.Clamp(_wing.extraWeightShift + lean, -1f, 1f);
            float steer = Mathf.Clamp(brakeDiff + 0.45f * weight, -1f, 1f)
                          * (1f - _stall) * (1f - _spin);
            // Küçük girdilerde yumuşak, sona doğru artan yatış (üstel eğri).
            // Fren etkinliği dinamik basınçla (hızın karesiyle) artar: hızlı kanat aynı frene daha çok yatar.
            float authority = Mathf.Clamp(Mathf.Pow(_speed / (vTrim * load), 2f), 0.85f, 1.4f);
            float bankTarget = Mathf.Min(55f, 40f * resp) * authority * Mathf.Sign(steer) * Mathf.Pow(Mathf.Abs(steer), 1.25f);
            // Spiral: dönüş girdisi tutuldukça yatış kendiliğinden derinleşir; tam frende ~8 s içinde
            // kanat neredeyse pilotla aynı hizaya (80° yatış) gelir. Girdi bırakılınca yavaşça toparlar.
            float hold = Mathf.Abs(steer);
            bool against = steer * _bank < 0f && hold > 0.15f;
            if (against || _spin > 0.05f)
            {
                // Karşı girdi spirali çözer, ama hemen değil: kanat enerjisini yitirene kadar dönmeyi sürdürür (tam karşı
                // girdiyle ~3 s, hafif girdiyle ~6 s). Kılavuz: "sert karşı girdiyle çıkış saldırgan bir tırmanma ve öne
                // atılmayla sonuçlanır": sert çıkışta kanat öne atılır, simetrik frenle yakalanmalıdır.
                _spiral = Mathf.Max(0f, _spiral - (0.10f + 0.25f * hold + 2f * _spin) * dt);
                if (against && hold > 0.5f) _spinExitKick = Mathf.Max(_spinExitKick, 0.75f * hold * _spiral);
            }
            // Spiral yalnızca güçlü ve tutulan girdiyle derinleşir; termik dönüşündeki orta girdi
            // (yatış 20-35°) sabit bir dönüş verir, kendiliğinden spirale dönmez.
            else if (hold > 0.58f && diffBrake > 0.35f && Mathf.Abs(_bank) > 22f && _stall < 0.1f)
                // Kılavuz: "Enzo 3 spirale düşmeden önce neredeyse 360 derece döner". Derinleşme yavaş başlar
                // (ilk tur normal bir dönüştür), sonra kendini besleyerek hızlanır; tam girdiyle toplam ~6,5 s.
                _spiral = Mathf.Min(1f, _spiral + (0.03f + 0.42f * _spiral) * Mathf.InverseLerp(0.58f, 1f, hold) * dt);
            // Kılavuz: "çok derin spiralde (düşüş > 14 m/s) kanat spiralde kararlı kalma eğilimi gösterebilir; her zaman
            // karşı ağırlık ve dış frenle çıkarmaya hazır ol". Çok derin spiral girdi bırakılınca kendiliğinden çözülmez.
            else if (_spiral > 0.90f && hold < 0.15f)
                _spiral = Mathf.Max(0f, _spiral - 0.01f * dt);
            else
                _spiral = Mathf.Max(0f, _spiral - (hold < 0.10f ? 0.18f : 0.10f) * dt);
            if (_spiral > 0.001f)
            {
                float dirSign = Mathf.Abs(_bank) > 1f ? Mathf.Sign(_bank) : Mathf.Sign(steer);
                float deep = Mathf.SmoothStep(0f, 1f, _spiral);
                bankTarget = dirSign * Mathf.Lerp(Mathf.Abs(bankTarget), 80f, deep);
            }
            // Yatış bir sarkaçtır: pilot kanadın lineM kadar altında asılıdır, doğal frekans sqrt(g/L)
            // (XXS 7,42 m: 1,15 rad/s, periyot 5,5 s; M 8,26 m: 1,09 rad/s, 5,8 s; XL 8,76 m: 1,06 rad/s, 5,9 s:
            // büyük beden daha ağır yatar ve salınır). Sönüm düşüktür (0.45): sert dönüş girişinde kanat hedefi
            // biraz aşar ve frenler bu ritimle sağ-sol verilirse salınım her seferinde büyür (rakkas / wingover).
            float omega = 1.04f * Mathf.Sqrt(9.81f / lineM) * Mathf.Sqrt(resp), zeta = 0.45f;
            float acc = omega * omega * (bankTarget - _bank) - 2f * zeta * omega * _bankV;
            // Kanat uçları arasındaki kaldırma farkı kanadı kaldırmadan dışarı yatırır; türbülans sarsar.
            acc += (-7f * (liftRight - liftLeft) + 55f * air.turbulence * gustRoll + 9f * gustCross)
                   * (1f - _stall) * (1f - _spin);
            _bankV += acc * dt;
            _bank += _bankV * dt;
            if (Mathf.Abs(_bank) > 85f)
            {
                _bank = 85f * Mathf.Sign(_bank);
                if (_bankV * _bank > 0f) _bankV = 0f;
            }
            float bankRad = _bank * Mathf.Deg2Rad;
            float turnRate = 9.81f * Mathf.Tan(Mathf.Clamp(bankRad, -1.4f, 1.4f)) / Mathf.Max(_speed, 4f) * Mathf.Rad2Deg;
            turnRate = Mathf.Clamp(turnRate, -135f, 135f);
            // Stol çıkışındaki düzensiz dolmadan gelen sapma, kanat dolunca söner.
            turnRate += _yawKick;
            _yawKick = Mathf.MoveTowards(_yawKick, 0f, 22f * dt);
            // Spin tutuldukça dönüş hızlanır.
            turnRate += _spinDir * Mathf.Lerp(170f, 290f, Mathf.Clamp01(_spinHeld / 3f)) * _spin;
            // Yük katsayısından gelen ek düşüş sürekli dönüşe aittir; salınımın tepe noktasındaki anlık
            // yatış bunu vermez (oradaki yükseklik değişimini enerji alışverişi terimi verir).
            _bankLoad = Mathf.Lerp(_bankLoad, Mathf.Abs(bankRad), 1f - Mathf.Exp(-dt / 2.5f));
            sink /= Mathf.Pow(Mathf.Max(0.3f, Mathf.Cos(Mathf.Min(Mathf.Abs(bankRad), _bankLoad))), 1.5f);
            // Enerji alışverişi: hızlanırken kanat dalar (düşüş artar), yavaşlarken hızını yüksekliğe
            // çevirir (fren pompasında ve spiral çıkışında kısa süreli tırmanma / flare).
            float exchange = 0.55f * _speed * _accel / 9.81f * (1f - _stall) * (1f - _spin);
            sink += Mathf.Clamp(exchange, -5f, 6f);
            // Derin spiralde düşüş 15 m/s'yi geçer.
            sink += 11f * _spiral * _spiral * load;

            float heading = transform.eulerAngles.y + turnRate * dt;
            transform.rotation = Quaternion.Euler(0f, heading, -_bank);

            Vector3 fwd = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            // Hava hızı + rüzgâr = yer hızı; havanın düşey hareketi düşüşten çıkar.
            Vector3 pos = transform.position + fwd * (_speed * dt) + air.wind * dt;
            pos.y -= (sink - airLift) * dt;

            // İniş pilotun yere değmesidir, kanadın değil. Yatık dönüşte pilot karabinaların altında değil
            // yanında asılıdır: gövdenin en alt noktası yatışa göre hesaplanır ve o noktanın altındaki
            // araziyle karşılaştırılır. Kanat ucu daha önce yere değerse iniş sayılmaz, uç kıvrılır.
            float ground = FootprintGround(pos) + GroundContactM;
            Vector3 body = pos + transform.rotation * new Vector3(0f, -GroundContactM, 0f);
            float bodyLow = body.y - 0.35f * Mathf.Abs(Mathf.Sin(bankRad));     // gövde yarıçapı
            if (bodyLow <= SimEnvironment.SurfaceHeight(body.x, body.z) || pos.y <= ground)
            {
                pos.y = ground;
                transform.position = pos;
                Landed = true;
                _curlL = 0f; _curlR = 0f;
                if (_man != null) { _man.groundCurlLeft = 0f; _man.groundCurlRight = 0f; }
                LandingSinkMs = Mathf.Max(0f, sink - airLift + (_man != null ? _man.SinkRate : 0f));
                // Karada sert inişte toz kalkar (yumuşak inişte neredeyse hiç); suda her zaman su sıçrar.
                LandingEffect(pos, LandingSinkMs, 6f);
                LandingSpeedKmh = Mathf.Abs(_speed) * 3.6f;
                _bank = 0f;
                _bankV = 0f;
                transform.rotation = Quaternion.Euler(0f, heading, 0f);
                if (_man != null) _man.Recover();
                StopSim();
                AirSpeedKmh = 0f;
                SinkMs = 0f;
                return;
            }
            transform.position = pos;

            // Kanat ucu yere değerse: kumaş yerin altına giremez, değen bölüm içeri doğru kıvrılıp söner.
            // Yere sürten uç kanadı o yana çeker (sapma), yatışın artmasını durdurur ve hızı keser.
            {
                float etaL = 2f, etaR = 2f;
                Enzo3Geometry geo = _wing.Geometry;
                if (geo != null && geo.ribs != null && !_wing.mainReleased
                    && pos.y - SimEnvironment.SurfaceHeight(pos.x, pos.z) < 30f)
                {
                    int half = geo.ribs.Length / 2;
                    Transform wt = _wing.transform;
                    for (int i = 0; i < geo.ribs.Length; i += 2)
                    {
                        RibFrame r = geo.ribs[i];
                        Vector3 wp = wt.TransformPoint(r.Point(r.uB, r.vB));
                        if (wp.y > SimEnvironment.SurfaceHeight(wp.x, wp.z) + 0.12f) continue;
                        if (i < half) etaL = Mathf.Min(etaL, r.eta); else etaR = Mathf.Min(etaR, r.eta);
                    }
                }
                // Yerin altında kalan en içteki kaburgaya kadar kıvrılır; yerden kalkınca yavaşça dolar.
                float wantL = etaL <= 1f ? Mathf.Max(_curlL, 0.5f * (1f - etaL) + 0.05f) : 0f;
                float wantR = etaR <= 1f ? Mathf.Max(_curlR, 0.5f * (1f - etaR) + 0.05f) : 0f;
                _curlL = Mathf.MoveTowards(_curlL, Mathf.Min(wantL, 0.6f), (wantL > _curlL ? 3.5f : 0.5f) * dt);
                _curlR = Mathf.MoveTowards(_curlR, Mathf.Min(wantR, 0.6f), (wantR > _curlR ? 3.5f : 0.5f) * dt);
                if (_man != null) { _man.groundCurlLeft = _curlL; _man.groundCurlRight = _curlR; }
                float drag = (etaR <= 1f ? _curlR : 0f) - (etaL <= 1f ? _curlL : 0f);   // + = sağ uç yerde
                if (drag != 0f)
                {
                    _yawKick = Mathf.Clamp(_yawKick + 160f * drag * dt, -60f, 60f);
                    if (_bankV * drag > 0f) _bankV *= Mathf.Exp(-6f * dt);
                    _bankV -= 45f * drag * dt;
                    _speed = Mathf.Max(_speed - 9f * Mathf.Abs(drag) * dt, 3f);
                }
            }

            // Yakalanmayan öne atılma: kanat pilotun çok önüne geçerse hücum kenarı kapanır.
            // Stol çıkışından sonraki atılma en serttir: yakalanmazsa kanat pilotun önüne ve altına dalar,
            // tam önden kapanır ve kontrol kaybedilir (ardından zincirleme kapanma gelir).
            _sinceStallExit += dt;
            if (_man != null && _man.Current == ManeuverKind.None && _man.PitchDeg > 40f && _stall < 0.2f)
            {
                if (_sinceStallExit < 2.5f && !_exitWasBackfly) _man.TriggerDive(1.1f);
                else _man.TriggerAt(ManeuverKind.Frontal, Mathf.Clamp(0.35f + (_man.PitchDeg - 40f) / 35f, 0.35f, 1f));
            }

            // Yere göre düşey hız (vario değeri): kanadın havaya göre düşüşü - havanın yükselmesi.
            float totalSink = sink - airLift + (_man != null ? _man.SinkRate : 0f);
            GroundSpeedKmh = (fwd * _speed + air.wind).magnitude * 3.6f;
            // Darbe anında hava hızı göstergesi de oynar (kanat henüz hızını ayarlayamamıştır).
            AirSpeedKmh = (_speed + gustHead) * 3.6f;
            SinkMs = totalSink;
            // Süzülüş oranı yere göredir: yer hızı / yere göre düşüş (rüzgâr ve hava hareketi dahil).
            GlideRatio = totalSink > 0.05f && _speed > 0f ? (GroundSpeedKmh / 3.6f) / totalSink : 0f;
        }

        // ------------------------------------------------------------------ gamepad

        void ReadGamepad(float dt)
        {
            Gamepad pad = Gamepad.current;
            // Çubuklar: gamepad varsa ondan; yoksa ekrandaki sanal çubuklardan ve klavyeden.
            Vector2 ls, rs;
            Keyboard kb = Keyboard.current;
            if (pad != null)
            {
                ls = pad.leftStick.ReadValue();
                rs = pad.rightStick.ReadValue();
                if (pad.startButton.wasPressedThisFrame) Toggle();
            }
            else
            {
                ls = virtualLeft;
                rs = virtualRight;
                if (kb != null)
                {
                    // Sol çubuk W/S/A/D, sağ çubuk ok tuşları; Shift basılıyken yarım.
                    float amt = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed ? 0.5f : 1f;
                    if (kb.sKey.isPressed) ls.y -= amt;
                    if (kb.wKey.isPressed) ls.y += amt;
                    if (kb.aKey.isPressed) ls.x -= amt;
                    if (kb.dKey.isPressed) ls.x += amt;
                    if (kb.downArrowKey.isPressed) rs.y -= amt;
                    if (kb.upArrowKey.isPressed) rs.y += amt;
                    if (kb.leftArrowKey.isPressed) rs.x -= amt;
                    if (kb.rightArrowKey.isPressed) rs.x += amt;
                    if (kb.spaceKey.wasPressedThisFrame) Toggle();
                    const float kbBar = 0.6f;
                    if (kb.eKey.isPressed) _wing.speedBar = Mathf.Clamp01(_wing.speedBar + kbBar * dt);
                    if (kb.qKey.isPressed) _wing.speedBar = Mathf.Clamp01(_wing.speedBar - kbBar * dt);
                    if (kb.rKey.wasPressedThisFrame && _man != null) { _man.ResetHeight(); Landed = false; RepackReserve(); }
                    if (kb.tKey.wasPressedThisFrame) DeployReserve();
                    if (kb.gKey.wasPressedThisFrame) ReleaseMain();
                }
                ls = Vector2.ClampMagnitude(ls, 1f);
                rs = Vector2.ClampMagnitude(rs, 1f);
            }
            StickLeft = ls;
            StickRight = rs;

            // Çubuğu kendine çek = fren artar, ileri it = fren azalır (çubuk bırakılınca fren yerinde kalır).
            // Çubuk konumu doğrudan fren seviyesidir; bırakınca fren sıfıra döner.
            // (Çubuğa dokunulmadıkça paneldeki sürgüler geçerli kalır.)
            // Fren eğrisi doğrusal değil, artan (expo): çubuğun ilk yarısı ince ayardır (yarı çubuk ≈ %26
            // fren), sona doğru hızla dolar ve tam çubukta %100 olur. Gerçek frende de ilk santimler hafif,
            // son santimler ağır ve etkilidir; aktif pilotaj çubuğun ilk yarısında rahatça yapılır.
            float ly = BrakeCurve(StickBrake(ls.y));
            float ry = BrakeCurve(StickBrake(rs.y));
            // Ağırlık kaydırma: sol çubuk sola = ağırlık sola, sağ çubuk sağa = ağırlık sağa.
            // (Otomatik kurtarma kendi ağırlığını verirken karışmaz.)
            // Hazır hareket sürerken frenleri sim yönetir; çubuk belirgin biçimde çekilirse pilot devralır.
            if (Auto != AutoManeuver.None && (ly > 0.35f || ry > 0.35f)) CancelAuto();
            bool autoCtl = Auto != AutoManeuver.None;
            bool autoManeuver = _man != null && _man.Current != ManeuverKind.None && !_man.pilotControlled;
            if (!autoManeuver && !autoCtl)
            {
                float shiftLeft = StickBrake(ls.x);
                float shiftRight = StickBrake(-rs.x);
                // VR'da ağırlık başın yana eğilmesinden gelir.
                float shiftTarget = VRBridge.Active ? VRBridge.WeightShift : shiftRight - shiftLeft;
                _wing.extraWeightShift = Mathf.MoveTowards(_wing.extraWeightShift, shiftTarget, 2.2f * Mathf.Clamp(response, 0.4f, 1.6f) * dt);
            }

            // Çubuk ortadan ileri itilirse eller daha da yukarı kalkar (fren tamamen boş).
            _wing.leftHandUp = StickBrake(-ls.y);
            _wing.rightHandUp = StickBrake(-rs.y);
            float brakeRate = 3.5f * Mathf.Clamp(response, 0.4f, 1.6f) * dt;
            if (autoCtl)
            {
                // Frenleri RunAuto yönetiyor.
            }
            else if (VRBridge.Active && VRBridge.BrakesValid)
            {
                // VR: frenler doğrudan ellerin yüksekliğidir (eğri yok): el nerede ise fren orada.
                _wing.leftBrake = Mathf.MoveTowards(_wing.leftBrake, VRBridge.LeftBrake, 6f * dt);
                _wing.rightBrake = Mathf.MoveTowards(_wing.rightBrake, VRBridge.RightBrake, 6f * dt);
                _padLeft = _padRight = true;
            }
            else if (running)
            {
                // Uçuşta çubuk ortadayken eller aktif pilotaj konumundadır (RestBrake); çubuk geri çekildikçe
                // fren buradan %100'e çıkar, ileri itildikçe eller kalkar ve fren %0'a iner.
                // Hızlandırıcıdayken eller B tutamağındadır: ortada çekiş yoktur.
                float rest = RestBrake * (1f - _wing.BHandleMode);
                float lt = ly > 0f ? Mathf.Lerp(rest, 1f, ly) : rest * (1f - _wing.leftHandUp);
                float rt = ry > 0f ? Mathf.Lerp(rest, 1f, ry) : rest * (1f - _wing.rightHandUp);
                _wing.leftBrake = Mathf.MoveTowards(_wing.leftBrake, lt, brakeRate);
                _wing.rightBrake = Mathf.MoveTowards(_wing.rightBrake, rt, brakeRate);
                _padLeft = _padRight = true;
            }
            else
            {
                if (ly > 0f || _padLeft)
                {
                    _wing.leftBrake = Mathf.MoveTowards(_wing.leftBrake, ly, brakeRate);
                    _padLeft = ly > 0f || _wing.leftBrake > 0.001f;
                }
                if (ry > 0f || _padRight)
                {
                    _wing.rightBrake = Mathf.MoveTowards(_wing.rightBrake, ry, brakeRate);
                    _padRight = ry > 0f || _wing.rightBrake > 0.001f;
                }
            }

            // Buradan sonrası yalnızca gerçek gamepad tuşlarıdır.
            if (pad == null) return;

            // Yön tuşları: ileri = hızlandırıcı artar, geri = azalır.
            const float barRate = 0.6f;
            if (pad.dpad.up.isPressed) _wing.speedBar = Mathf.Clamp01(_wing.speedBar + barRate * dt);
            if (pad.dpad.down.isPressed) _wing.speedBar = Mathf.Clamp01(_wing.speedBar - barRate * dt);

            // LB = iki freni bırak.
            if (pad.leftShoulder.wasPressedThisFrame)
            {
                _wing.leftBrake = 0f;
                _wing.rightBrake = 0f;
            }

            if (_man != null)
            {
                if (pad.buttonWest.wasPressedThisFrame) _man.Trigger(ManeuverKind.AsymmetricLeft);   // X
                if (pad.buttonEast.wasPressedThisFrame) _man.Trigger(ManeuverKind.AsymmetricRight);  // B
                if (pad.buttonNorth.wasPressedThisFrame) _man.Trigger(ManeuverKind.Frontal);         // Y
                if (pad.rightShoulder.wasPressedThisFrame) _man.Trigger(ManeuverKind.FullStall);     // RB
                if (pad.buttonSouth.wasPressedThisFrame) _man.Recover();                             // A
                if (pad.selectButton.wasPressedThisFrame)                                            // Back
                {
                    _man.ResetHeight();
                    Landed = false;
                    RepackReserve();
                }
            }
            // Yedek: iki çubuğa birden basılır (L3 + R3); tek çubuk basışı yanlışlıkla atmasın.
            if ((pad.leftStickButton.wasPressedThisFrame && pad.rightStickButton.isPressed)
                || (pad.rightStickButton.wasPressedThisFrame && pad.leftStickButton.isPressed))
                {
                    // İlk basış yedeği atar; yedek açıldıktan sonraki basış ana kanadı bırakır.
                    if (!ReserveDeployed) DeployReserve();
                    else ReleaseMain();
                }

            // Kamera: yön tuşları sol/sağ = çevir, LT/RT = uzaklaş/yakınlaş.
            OrbitCamera cam = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            if (cam != null)
            {
                if (pad.dpad.left.isPressed) cam.yaw -= 70f * dt;
                if (pad.dpad.right.isPressed) cam.yaw += 70f * dt;
                float zoom = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                if (Mathf.Abs(zoom) > 0.05f)
                    cam.distance = Mathf.Clamp(cam.distance * (1f - 0.9f * zoom * dt), cam.minDistance, cam.maxDistance);
            }
        }

        /// <summary>Artan fren eğrisi: 0.35·x + 0.65·x³ (x = 0.5 için 0.26, x = 0.8 için 0.61, x = 1 için 1).</summary>
        public static float BrakeCurve(float x)
        {
            x = Mathf.Clamp01(x);
            return 0.35f * x + 0.65f * x * x * x;
        }

        /// <summary>Çubuk kendine çekilince (y negatif) 0..1 fren; ölü bölge %12.</summary>
        static float StickBrake(float y)
        {
            float pull = -y;
            if (pull < 0.12f) return 0f;
            return Mathf.Clamp01((pull - 0.12f) / 0.86f);
        }
    }
}
