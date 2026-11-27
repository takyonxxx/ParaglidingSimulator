using UnityEngine;

namespace ParaglidingSim
{
    public enum ManeuverKind { None, AsymmetricLeft, AsymmetricRight, Frontal, FullStall }

    /// <summary>
    /// Kapanma ve stol canlandırmaları. Gerçek bir uçuş fiziği değildir; hareketin sırası, açıları ve
    /// süreleri uçuş testlerinde (EN 926-2 / DHV güvenlik testleri) ve kanat kılavuzlarında tarif edilen
    /// davranışa göre ayarlanmış, yay-sönüm modeliyle yumuşatılmış bir senaryodur:
    ///  - Asimetrik kapanma: kanat kapanan tarafa yatar, o yöne döner ve öne dalar; açık taraf hızlanır,
    ///    kapanan taraf merkezden uca doğru yeniden dolar.
    ///  - Önden kapanma: hücum kenarı boydan boya alta katlanır, kanat durup pilotun arkasına düşer,
    ///    at nalı biçimi alır; açılınca öne atılır ve sarkaç sönümlenir.
    ///  - Stol: frenler tam çekilir, kanat arkaya düşer, söner ve çırpınır; pilot dikey düşer.
    ///    Frenler bırakılınca kanat sertçe öne atılır, pilot altına sallanır.
    /// </summary>
    [RequireComponent(typeof(ParagliderWing))]
    public class WingManeuvers : MonoBehaviour
    {
        [Header("Seviyeler (0..1)")]
        // Enzo 3'te kanadın ortası çok sağlam, uçları (kulaklar) daha yumuşaktır: tipik kapanma kanadın
        // yarısı değil, uç kapanmasıdır (pilot anlatımı, 50+ saat). Varsayılan bu yüzden %30.
        [Tooltip("Asimetrik kapanmada kapanan açıklık oranı. 0.5 = kanadın yarısı.")]
        [Range(0.2f, 0.9f)] public float asymmetricLevel = 0.3f;
        [Tooltip("Önden kapanmanın veter derinliği / şiddeti.")]
        [Range(0.2f, 1f)] public float frontalLevel = 0.7f;
        [Tooltip("Stolun derinliği ve süresi.")]
        [Range(0.3f, 1f)] public float stallLevel = 0.8f;

        /// <summary>Açıkken pilot kapanmalarda kurtarma frenlerini kendisi uygular.</summary>
        public bool autoRecovery = true;
        /// <summary>Kapanma düşüşünün durduğu yerden yükseklik (m). Simülatör çalışırken yere kadar iner.</summary>
        [System.NonSerialized] public float floorAgl = 25f;
        /// <summary>Uçuş simülasyonunun verdiği stol oranı (0..1) ve yunuslama hedefi (derece, + = öne).</summary>
        /// <summary>
        /// Simülatör çalışırken doğru: pilot otomatik düzeltme yapmaz, kanat yalnızca kendi kendine
        /// açılabildiği durumlarda açılır; gerisi joystick ile verilen frene bağlıdır.
        /// </summary>
        [System.NonSerialized] public bool pilotControlled;
        /// <summary>Simülatörde "Stola gir" isteği; FlightSim tüketir.</summary>
        [System.NonSerialized] public bool forceStallRequest;
        float _amt;       // asimetrik kapanmanın o anki oranı (pilot kontrollü kipte)
        float _earlyOpen; // önden kapanmada pilotun fren darbesiyle açılmanın başladığı an
        float _diveT;     // önden kapanmanın başındaki dalış evresinin süresi (0 = yok)
        [System.NonSerialized] public float manualStall;
        [System.NonSerialized] public float manualPitch;
        /// <summary>
        /// Uçuş simülasyonunun doğrudan verdiği tek taraflı sönme (0..1, açıklığın sönen oranı). Yedek altında
        /// tek frenle etkisiz hale getirilen kanat için kullanılır: o taraftan sönüp ip gibi sarkar.
        /// </summary>
        [System.NonSerialized] public float manualCollapseLeft, manualCollapseRight;
        /// <summary>
        /// Kapanma anındaki dinamik basınç oranı (trim hızında 1). Uçuş simülasyonu her karede yazar; hareket
        /// başladığı andaki değer o kapanmanın şiddetini belirler.
        /// </summary>
        [System.NonSerialized] public float energy = 1f;
        /// <summary>
        /// Zorluk 0..1 (hava sertliği %50 -> 0, %100 -> 1). Arttıkça türbülans kanadı kapalı tutar:
        /// kendiliğinden açılma yavaşlar ve %90'ın üstünde (0.8) tamamen durur; pompa daha derin ve daha
        /// uzun olmalıdır; kapanan kanat daha sert döner; önden kapanma daha uzun kapalı kalır.
        /// </summary>
        [System.NonSerialized] public float difficulty;
        /// <summary>Yere değen kanat ucunun kıvrılması (toplam açıklığın oranı); uçuş simülasyonu verir.</summary>
        [System.NonSerialized] public float groundCurlLeft;
        [System.NonSerialized] public float groundCurlRight;
        // Kumaşın o an gösterilen biçimi. Kanat bir karede biçim değiştiremez: hücreler ancak içindeki hava
        // boşaldıkça söner (hızlı) ve hava girişlerinden doldukça açılır (daha yavaş). Hedef durum ne kadar
        // ani değişirse değişsin (dalış, zincirleme kapanma, hareketin bitmesi) gösterilen biçim bu hızlarla
        // ve hep bir önceki biçimden devam ederek izler.
        float _shLeft, _shRight, _shFrontal, _shStall, _shPulse;
        FlightSim _flight;
        bool _wasGrounded;
        float _groundedT, _groundSign = 1f, _groundPitch = 95f;

        static float Follow(float shown, float target, float closeRate, float openRate, float dt)
        {
            return Mathf.MoveTowards(shown, target, (target > shown ? closeRate : openRate) * dt);
        }
        float _energy = 1f;

        public ManeuverKind Current { get { return _kind; } }
        /// <summary>Yerden yükseklik (m).</summary>
        public float HeightAboveGround
        {
            get { return transform.position.y - SimEnvironment.SurfaceHeight(transform.position.x, transform.position.z); }
        }
        public float SinkRate { get { return _sink; } }
        /// <summary>Yakalanmayan öne atılmadan doğan zincirleme kapanma sayısı.</summary>
        public int Cascades { get; private set; }

        ParagliderWing _wing;
        ManeuverKind _kind = ManeuverKind.None;
        float _t;
        float _level;
        // Kanopi duruşu (derece) ve açısal hızları: yay-sönüm ile hedefe gider.
        float _pitch, _roll, _yaw;
        float _pitchV, _rollV, _yawV;
        float _sink, _turnRate;
        float _savedLeft, _savedRight, _savedBar;
        bool _brakesTaken;

        void Awake()
        {
            _wing = GetComponent<ParagliderWing>();
        }

        /// <summary>Kanopinin o anki yunuslaması (derece, + = pilotun önünde).</summary>
        public float PitchDeg { get { return _pitch; } }

        /// <summary>
        /// Yakalanmayan sert öne atılma: kanat pilotun önüne / altına dalar ve tam önden kapanır.
        /// diveSeconds: dalış evresinin süresi.
        /// </summary>
        public void TriggerDive(float diveSeconds)
        {
            if (_kind != ManeuverKind.None) return;
            Trigger(ManeuverKind.Frontal);
            if (_kind != ManeuverKind.Frontal) return;
            _level = 1f;
            _diveT = diveSeconds;
        }

        /// <summary>Hareketi verilen seviyeyle başlatır (panel sürgüsünü değiştirmez).</summary>
        public void TriggerAt(ManeuverKind kind, float level)
        {
            if (_kind != ManeuverKind.None) return;
            Trigger(kind);
            if (_kind == kind) _level = Mathf.Clamp01(level);
        }

        public void Trigger(ManeuverKind kind)
        {
            if (kind == ManeuverKind.None)
            {
                Recover();
                return;
            }
            if (_kind != ManeuverKind.None) return;
            if (pilotControlled && kind == ManeuverKind.FullStall)
            {
                forceStallRequest = true;
                return;
            }
            _amt = 0f;
            _earlyOpen = -1f;
            _diveT = 0f;
            _energy = pilotControlled ? Mathf.Clamp(energy, 0.7f, 1.9f) : 1f;
            _kind = kind;
            _t = 0f;
            _level = kind == ManeuverKind.Frontal ? frontalLevel
                : kind == ManeuverKind.FullStall ? stallLevel : asymmetricLevel;
            if (!pilotControlled && (kind == ManeuverKind.FullStall || autoRecovery))
            {
                _savedLeft = _wing.leftBrake;
                _savedRight = _wing.rightBrake;
                _savedBar = _wing.speedBar;
                _brakesTaken = true;
            }
        }

        /// <summary>Hareketi keser, kanadı normale döndürür.</summary>
        public void Recover()
        {
            if (_brakesTaken)
            {
                _wing.leftBrake = _savedLeft;
                _wing.rightBrake = _savedRight;
                _wing.speedBar = _savedBar;
                _brakesTaken = false;
            }
            _wing.extraWeightShift = 0f;
            _kind = ManeuverKind.None;
        }

        /// <summary>Kanadı yerden başlangıç yüksekliğine geri koyar.</summary>
        public void ResetHeight()
        {
            Vector3 p = transform.position;
            p.y = SimEnvironment.SurfaceHeight(p.x, p.z) + SimEnvironment.StartHeightAboveGround;
            transform.position = p;
        }

        static float Ease(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        // Kritik altı sönümlü yay: değer hedefe salınarak yaklaşır (sarkaç hareketi).
        static void Spring(ref float value, ref float vel, float target, float omega, float zeta, float dt)
        {
            float acc = omega * omega * (target - value) - 2f * zeta * omega * vel;
            vel += acc * dt;
            value += vel * dt;
        }

        void Update()
        {
            if (!Application.isPlaying || _wing == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _t += dt;

            CanopyState st = CanopyState.Normal;
            float pitchT = 0f, rollT = 0f, yawT = 0f;
            float sinkT = 0f, turnT = 0f;
            float omega = 2.6f, zeta = 0.32f;

            switch (_kind)
            {
                case ManeuverKind.AsymmetricLeft:
                case ManeuverKind.AsymmetricRight:
                {
                    // 0-0.35 s kapanma, bekleme, sonra ~1.4 s içinde merkezden uca doğru açılma.
                    float sign = _kind == ManeuverKind.AsymmetricLeft ? -1f : 1f;
                    float hold = 1.5f + 2.4f * (_level - 0.2f);
                    if (_brakesTaken) hold *= 0.65f; // karşı fren ve pompalama açılmayı hızlandırır
                    float tOpen = 0.35f + hold;
                    float p;
                    if (_t < 0.35f) p = Ease(_t / 0.35f);
                    else if (_t < tOpen) p = 1f;
                    else p = 1f - Ease((_t - tOpen) / 1.4f);
                    if (pilotControlled)
                    {
                        // Kılavuz: küçük kapanma kendiliğinden açılır; büyüğü kapalı kalabilir ve
                        // kapanan taraftaki sert, uzun (1-2 s) fren pompasıyla açılır.
                        if (_t < 0.35f) _amt = _level * Ease(_t / 0.35f);
                        else
                        {
                            float natural = _t > 1.0f
                                ? Mathf.Lerp(0.35f, 0f, Mathf.Clamp01((_level - 0.35f) / 0.30f)) : 0f;
                            float diff = Mathf.Clamp01(difficulty);
                            // Kendiliğinden açılma zorlukla hızla azalır; %90'ın üstünde hiç olmaz.
                            natural *= diff >= 0.8f ? 0f : Mathf.Pow(1f - diff, 1.5f);
                            float closedBrake = sign < 0f ? _wing.leftBrake : _wing.rightBrake;
                            // Pompa: zorluk arttıkça daha derin çekmek gerekir ve aynı fren daha yavaş açar.
                            float pumpThr = Mathf.Lerp(0.30f, 0.55f, diff);
                            float pumpRate = closedBrake > pumpThr ? 0.9f * closedBrake * (1f - 0.55f * diff) : 0f;
                            float before = _amt;
                            _amt = Mathf.Max(0f, _amt - (natural + pumpRate) * dt);
                            // Kapanan yarı dolduğu an yeniden taşımaya başlar: kanat karşı yöne doğru silkinir
                            // ve hızlanarak öne atılır (kapanma ne kadar büyük ve hızlıysa o kadar sert).
                            if (before > 0.03f && _amt <= 0.03f)
                            {
                                float snap = Mathf.Clamp(_level / 0.5f, 0.3f, 1.6f) * _energy;
                                _rollV += sign * 30f * snap;
                                _pitchV += 16f * snap;
                                _yawV -= sign * 14f * snap;
                            }
                        }
                        p = _level > 0.001f ? _amt / _level : 0f;
                    }
                    float amount = _level * p;
                    if (sign < 0f) st.collapseLeft = amount; else st.collapseRight = amount;
                    // Açık yarı uçmaya devam eder, kapanan yarı sürükleme yapar: yatış, dönüş ve öne dalış
                    // kapanan alanla ve hızın karesiyle büyür.
                    float k = _level / 0.5f * _energy * (1f + 0.4f * Mathf.Clamp01(difficulty));
                    if (_brakesTaken)
                    {
                        // Pilot ~0.3 s tepki süresiyle açık tarafa ağırlık verip karşı fren uygular,
                        // kapanan tarafı açılırken bir kez pompalar, sonra frenleri bırakır.
                        float react = Ease((_t - 0.30f) / 0.35f);
                        float open = Mathf.Clamp(0.22f + 0.30f * _level, 0f, 0.48f) * react * p;
                        float pump = 0.45f * Mathf.Clamp01(Mathf.Sin(Mathf.PI * Mathf.Clamp01((_t - tOpen + 0.3f) / 0.7f)));
                        // Ağırlık: gövde açık taraftaki karabinaya yüklenir, açılana kadar orada kalır.
                        _wing.extraWeightShift = -sign * 0.60f * react * p;
                        if (sign < 0f)
                        {
                            _wing.rightBrake = Mathf.Max(_savedRight, open);
                            _wing.leftBrake = Mathf.Max(_savedLeft, pump);
                        }
                        else
                        {
                            _wing.leftBrake = Mathf.Max(_savedLeft, open);
                            _wing.rightBrake = Mathf.Max(_savedRight, pump);
                        }
                    }
                    // Açık taraftaki fren dönüşü, yatışı ve öne dalmayı keser (elle çekilen fren de sayılır).
                    float openBrake = sign < 0f ? _wing.rightBrake : _wing.leftBrake;
                    float lean = Mathf.Clamp01(-sign * _wing.WeightShift / 0.8f);
                    float counter = 1f - 0.46f * Mathf.Clamp01(openBrake / 0.4f) - 0.24f * lean;
                    k *= counter;
                    // Karşı fren / ağırlık verilmezse dönüş giderek sıkılaşıp spirale döner.
                    if (pilotControlled)
                        k *= 1f + 1.2f * Mathf.Clamp01((_t - 1.5f) / 4f) * counter * counter;
                    // Kanat kapanan tarafa yatar ve o yöne döner; açık taraf hızlandığı için öne dalar.
                    rollT = -sign * 26f * k * p;
                    yawT = sign * 30f * k * p;
                    pitchT = 24f * k * p * Mathf.Clamp01(_t / 0.9f);
                    turnT = sign * 62f * k * p;
                    sinkT = 6.5f * k * p;
                    if ((pilotControlled ? (_amt <= 0.001f && _t > 0.6f) : _t > tOpen + 1.4f) && Settled()) Recover();
                    break;
                }
                case ManeuverKind.Frontal:
                {
                    // 0-0.25 s kapanma; kanat arkaya düşer; yaklaşık 0.5-1.2 s sonra açılıp hemen öne atılır.
                    // Büyük kapanma daha uzun kapalı kalır ve açılınca çok daha sert öne atılır.
                    float big = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_level - 0.6f) / 0.4f));
                    float hold = 0.30f + 0.85f * _level + 1.4f * big;
                    if (_brakesTaken) hold *= 0.75f; // kısa fren darbesi hücum kenarını daha çabuk doldurur
                    if (pilotControlled) hold *= 1f + 0.8f * Mathf.Clamp01(difficulty);   // sert havada daha uzun kapalı kalır
                    float tOpen = 0.25f + hold;
                    if (pilotControlled)
                    {
                        // Kılavuz: önden kapanma normalde kendiliğinden açılır; kısa simetrik fren hızlandırır.
                        float sym = Mathf.Min(_wing.leftBrake, _wing.rightBrake);
                        // Zorluk arttıkça hücum kenarını doldurmak için daha belirgin bir fren darbesi gerekir.
                        if (_earlyOpen < 0f && _t > 0.30f && sym > Mathf.Lerp(0.20f, 0.40f, Mathf.Clamp01(difficulty))) _earlyOpen = _t;
                        if (_earlyOpen >= 0f) tOpen = Mathf.Min(tOpen, _earlyOpen);
                        // Çok sert hava: pilot simetrik frenle doldurmadıkça hücum kenarı kapalı kalır.
                        else if (difficulty >= 0.8f) tOpen = Mathf.Max(tOpen, _t + 0.5f);
                    }
                    float tDone = tOpen + 0.5f;
                    float p;
                    if (_t < 0.25f) p = Ease(_t / 0.25f);
                    else if (_t < tOpen) p = 1f;
                    else p = 1f - Ease((_t - tOpen) / 0.5f);
                    st.frontal = _level * p;
                    // Pilotun freni öne atılmayı keser; fren yoksa büyük kapanmada kanat pilotun önüne,
                    // hatta altına kadar dalar (yay aşmasıyla tam seviyede ~110°).
                    if (_brakesTaken)
                    {
                        // Pilot açılmayı kısa bir darbeyle hızlandırır, öne atılmayı frenle yakalar ve bırakır.
                        float stab = 0.35f * Mathf.Clamp01(Mathf.Sin(Mathf.PI * Mathf.Clamp01((_t - tOpen + 0.35f) / 0.35f)));
                        float catchT = (_t - tOpen - 0.10f) / 1.0f;
                        float grab = (0.35f + 0.25f * _level) * Mathf.Clamp01(Mathf.Sin(Mathf.PI * Mathf.Clamp01(catchT)) * 1.6f);
                        float b = Mathf.Max(stab, grab);
                        _wing.leftBrake = Mathf.Max(_savedLeft, b);
                        _wing.rightBrake = Mathf.Max(_savedRight, b);
                    }
                    float brake = Mathf.Clamp01(0.5f * (_wing.leftBrake + _wing.rightBrake) / 0.5f);
                    if (_t < tOpen) pitchT = -34f * _level * p * Mathf.Sqrt(_energy);
                    else if (_t < tOpen + 1.1f)
                    {
                        pitchT = (27f * _level + 46f * big) * (0.65f + 0.35f * _energy) * (1f - 0.75f * brake);
                        zeta += 0.35f * brake;
                    }
                    // Dalış evresi (yakalanmayan stol çıkışı): kanat pilotun önüne ve altına dalar, hatlar
                    // boşalır, hücum kenarı boydan boya kapanır; pilot bir an ağırlıksız, kanadın içine
                    // düşecekmiş gibi olur. Ardından kanat geriye savrulur ve olağan önden kapanma sürer.
                    if (_t < _diveT)
                    {
                        float dive = Mathf.Clamp01(_t / 0.25f);
                        pitchT = Mathf.Lerp(_pitch, 108f, dive);
                        // Hatlar kanat öne geçtikçe boşalır: hücum kenarı yunuslamayla orantılı kapanır.
                        st.frontal = Mathf.Max(st.frontal, Mathf.Clamp01((_pitch - 30f) / 35f));
                        st.pulse = Mathf.Sin(_t * 13f);
                        omega = 3.6f;
                        zeta = 0.45f;
                    }
                    // Fazla öne dalan kanadın hatları boşalır, hücum kenarı yeniden kapanır.
                    float over = Mathf.Clamp01((_pitch - 55f) / 30f);
                    if (over > 0f)
                    {
                        st.frontal = Mathf.Max(st.frontal, 0.6f * over);
                        st.pulse = over * Mathf.Sin(_t * 11f);
                    }
                    sinkT = 12f * _level * p * Mathf.Sqrt(_energy) + 7f * over;
                    if (_t < _diveT) sinkT = Mathf.Max(sinkT, 14f);     // serbest düşüşe yakın
                    // Zincirleme (kaskad): büyük bir önden kapanmanın ardından gelen öne atılma frenle
                    // yakalanmazsa kanat pilotun önüne dalar, bir yarısı kapanır ve o yöne dönmeye başlar.
                    // Bu kapanma kendiliğinden açılmaz: pilot karşı fren / ağırlıkla dönüşü durdurup
                    // kapanan tarafı pompalamalıdır.
                    if (pilotControlled && _t > tOpen + 0.25f && _pitch > 48f && brake < 0.3f)
                    {
                        _kind = Random.value < 0.5f ? ManeuverKind.AsymmetricLeft : ManeuverKind.AsymmetricRight;
                        _t = 0f;
                        _amt = 0f;
                        _earlyOpen = -1f;
                        _level = Random.Range(0.64f, 0.78f);
                        Cascades++;
                        break;
                    }
                    if (_t >= _diveT) omega = 3.2f;
                    if (_t > tDone + 0.5f && Settled()) Recover();
                    break;
                }
                case ManeuverKind.FullStall:
                {
                    // 1 s giriş (frenler tam), tutma, 0.5 s bırakma, öne atılma.
                    float hold = 1.5f + 3f * _level;
                    float tRel = 1.0f + hold;
                    float tDone = tRel + 0.9f;
                    float s;
                    if (_t < 1.0f)
                    {
                        float e = Ease(_t / 1.0f);
                        _wing.leftBrake = Mathf.Lerp(_savedLeft, 1f, e);
                        _wing.rightBrake = Mathf.Lerp(_savedRight, 1f, e);
                        _wing.speedBar = Mathf.Lerp(_savedBar, 0f, e);
                        s = Ease((_t - 0.45f) / 0.55f);
                        pitchT = -55f * _level * s;                                    // kanat arkaya düşer
                    }
                    else if (_t < tRel)
                    {
                        _wing.leftBrake = 1f;
                        _wing.rightBrake = 1f;
                        s = 1f;
                        pitchT = -14f * _level;                                        // pilot altına sallanır, dikey düşüş
                    }
                    else
                    {
                        float e = Ease((_t - tRel) / 0.5f);
                        // Kurtarma freni: pilot frenleri bırakır, kanat öne atılırken simetrik frenle yakalar ve
                        // yeniden bırakır. Yakalanan kanat pilotun üstünde kalır; yakalanmazsa önüne dalar.
                        float grab = 0f;
                        if (autoRecovery)
                        {
                            float catchT = (_t - tRel - 0.35f) / 1.1f;
                            grab = (0.40f + 0.25f * _level) * Mathf.Clamp01(Mathf.Sin(Mathf.PI * Mathf.Clamp01(catchT)) * 1.6f);
                        }
                        _wing.leftBrake = Mathf.Max(Mathf.Lerp(1f, _savedLeft, e), grab);
                        _wing.rightBrake = Mathf.Max(Mathf.Lerp(1f, _savedRight, e), grab);
                        s = 1f - Ease((_t - tRel) / 0.9f);
                        if (_t < tDone + 0.35f) pitchT = (autoRecovery ? 28f : 62f) * _level;   // öne atılma (frenle yakalanırsa küçük)
                    }
                    st.stall = _level * s;
                    st.pulse = Mathf.Sin(_t * 9f) * s;
                    rollT = 5f * s * Mathf.Sin(_t * 2.1f);
                    sinkT = 9.5f * _level * s;
                    omega = 3.0f;
                    zeta = 0.28f;
                    // Kurtarma freni bitmeden (bırakmadan ~1,5 s sonra) hareket kapatılmaz.
                    if (_t > tDone + (autoRecovery ? 0.65f : 0.35f) && Settled())
                    {
                        Recover();
                    }
                    break;
                }
            }

            if (_kind == ManeuverKind.None)
            {
                // Uçuş simülasyonundan gelen durum: pilotun kendi freniyle girdiği stol ve hız
                // değişiminden doğan yunuslama (fren çekince kanat geride kalır, bırakınca öne atılır).
                if (manualStall > 0.001f)
                {
                    st.stall = Mathf.Clamp01(manualStall);
                    st.pulse = Mathf.Sin(_t * 9f) * st.stall;
                    rollT = 5f * st.stall * Mathf.Sin(_t * 2.1f);
                    zeta = 0.28f;
                }
                if (manualCollapseLeft > 0.001f || manualCollapseRight > 0.001f)
                {
                    st.collapseLeft = Mathf.Clamp01(manualCollapseLeft);
                    st.collapseRight = Mathf.Clamp01(manualCollapseRight);
                    st.pulse = Mathf.Sin(_t * 8f);          // sönen kumaş akımda dalgalanır
                }
                pitchT += manualPitch;
                // Simetrik fren yunuslamayı sönümler: öne atılan kanat zamanında frenlenirse pilotun
                // üstünde durur, frenlenmezse önüne dalar.
                zeta += 0.9f * Mathf.Clamp01(0.5f * (_wing.leftBrake + _wing.rightBrake) / 0.4f);
            }

            // İnişten sonra kanat ayakta kalmaz: yükü ve hızı kalmayan kanopi söner ve rüzgârın ittiği yöne
            // (rüzgâr arkadansa öne, karşıdansa arkaya) devrilip yere / suya serilir. Yatış açısı kanadın
            // düşeceği yerdeki zemine göre seçilir (yokuşta havada kalmasın, zemine gömülmesin).
            if (_flight == null) _flight = GetComponent<FlightSim>();
            bool grounded = _flight != null && _flight.Landed && !_wing.mainReleased;
            if (grounded)
            {
                if (!_wasGrounded)
                {
                    _groundedT = 0f;
                    _groundSign = Vector3.Dot(AirModel.WindDir, transform.forward) >= 0f ? 1f : -1f;
                    Vector3 fwd = transform.forward; fwd.y = 0f;
                    fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
                    const float lineLen = 7.4f;
                    Vector3 spot = transform.position + fwd * (_groundSign * lineLen);
                    float drop = transform.position.y - SimEnvironment.SurfaceHeight(spot.x, spot.z);
                    _groundPitch = _groundSign * (90f + Mathf.Asin(Mathf.Clamp(drop / lineLen, -0.5f, 0.95f)) * Mathf.Rad2Deg - 2f);
                }
                _groundedT += dt;
                st.stall = 1f;
                st.frontal = Mathf.Max(st.frontal, 0.45f);
                // Kumaş yere serilirken dalgalanır, sonra durulur.
                st.pulse = 0.0012f + 0.5f * Mathf.Exp(-_groundedT / 2.2f) * Mathf.Sin(_t * 7f);
                pitchT = _groundPitch;
                rollT = 0f;
                yawT = 0f;
                omega = 1.5f;       // yavaş, ağır bir devrilme (~2-3 s)
                zeta = 1.0f;        // yere çarpınca geri sekmez
            }
            _wasGrounded = grounded;

            Spring(ref _pitch, ref _pitchV, pitchT, omega, zeta, dt);
            Spring(ref _roll, ref _rollV, rollT, omega, zeta + 0.1f, dt);
            Spring(ref _yaw, ref _yawV, yawT, omega * 0.8f, 0.6f, dt);
            _sink = Mathf.MoveTowards(_sink, sinkT, 9f * dt);
            _turnRate = Mathf.MoveTowards(_turnRate, turnT, 120f * dt);

            // Yere değen uç kıvrılır (hangi hareket sürerse sürsün).
            st.collapseLeft = Mathf.Max(st.collapseLeft, Mathf.Clamp01(groundCurlLeft));
            st.collapseRight = Mathf.Max(st.collapseRight, Mathf.Clamp01(groundCurlRight));
            // Biçim süreklidir: sönme hızlı, dolma yavaş. Çırpınma genliği de biçimle birlikte büyür/söner.
            _shLeft = Follow(_shLeft, st.collapseLeft, 4.5f, 1.5f, dt);
            _shRight = Follow(_shRight, st.collapseRight, 4.5f, 1.5f, dt);
            _shFrontal = Follow(_shFrontal, st.frontal, 5.0f, 1.9f, dt);
            _shStall = Follow(_shStall, st.stall, 2.6f, 1.3f, dt);
            float upsetNow = Mathf.Max(Mathf.Max(_shLeft, _shRight), Mathf.Max(_shFrontal, _shStall));
            // Hedefte çırpınma bitse bile kumaş dolana kadar dalgalanmayı sürdürür.
            float flutter = Mathf.Abs(st.pulse) > 0.001f ? st.pulse : Mathf.Sin(_t * 9f) * Mathf.Clamp01(upsetNow * 2f);
            _shPulse = Mathf.Lerp(_shPulse, flutter, 1f - Mathf.Exp(-dt / 0.05f));
            st.collapseLeft = _shLeft;
            st.collapseRight = _shRight;
            st.frontal = _shFrontal;
            st.stall = _shStall;
            st.pulse = _shPulse;

            st.attitude = Quaternion.Euler(_pitch, _yaw, _roll);
            _wing.canopyState = st;

            // Dünya hareketi: kapanan tarafa dönüş ve irtifa kaybı (yere 25 m kala durur).
            if (Mathf.Abs(_turnRate) > 0.01f) transform.Rotate(0f, _turnRate * dt, 0f, Space.World);
            if (_sink > 0.01f)
            {
                Vector3 pos = transform.position;
                float floor = SimEnvironment.SurfaceHeight(pos.x, pos.z) + floorAgl;
                pos.y = Mathf.Max(floor, pos.y - _sink * dt);
                transform.position = pos;
            }
        }

        bool Settled()
        {
            return Mathf.Abs(_pitch) < 1.2f && Mathf.Abs(_roll) < 1.2f && Mathf.Abs(_yaw) < 1.5f
                   && Mathf.Abs(_pitchV) < 4f && Mathf.Abs(_rollV) < 4f;
        }
    }
}
