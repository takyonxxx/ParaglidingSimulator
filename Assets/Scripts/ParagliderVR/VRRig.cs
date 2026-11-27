using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
#if PG_XR_HANDS
using UnityEngine.XR.Hands;
#endif

namespace ParaglidingSim
{
    /// <summary>
    /// Meta Quest 2 / 3 (OpenXR) için pilot gözünden görünüm ve ellerle fren.
    ///  - Kamera pilotun göz noktasına oturur; baş hareketi (bakış, öne / yana eğilme) birebir uygulanır.
    ///  - Frenler ellerin yüksekliğinden okunur: eller göz hizasında = fren yok, ~55 cm aşağıda (kalça) = tam fren.
    ///    El takibi (XR Hands paketi kuruluysa) ya da Touch kumandalarının konumu kullanılır; kumanda izleniyorsa o
    ///    önceliklidir (daha kararlı). El görüş alanından çıkıp kaybolursa fren son değerinde kalır.
    ///  - Baş yana eğilince ağırlık o yana kayar.
    ///  - Menü (VRMenu): iki eli bir saniye birleştir (el takibi) ya da sol kumandada Y. Başlat / durdur: sağ
    ///    kumandada A ya da menüden. Görünümü ortala: sol kumandada X. Hızlandırıcı: sağ kumanda çubuğu ya da menü.
    /// Gözlük yokken hiçbir şey yapmaz. Oyunla yalnızca VRBridge üzerinden konuşur.
    /// </summary>
    public class VRRig : MonoBehaviour
    {
        const float BrakeTravelM = 0.55f;       // tam fren için elin göz hizasından aşağı inmesi gereken mesafe
        const float BrakeDeadM = 0.05f;
        const float BrakeZeroAboveM = 0.10f;    // sıfır fren: eller göz hizasının 5 cm üstünde ve yukarısı

        // _origin: pilot koltuğu çerçevesi (göz noktasında, gövdeyle aynı yönde); menü ve el işaretleri buna bağlıdır.
        // _track: gözlüğün izleme uzayı, _origin'in çocuğu. Kamera buna bağlıdır ve yerel duruşu gözlüğün HAM baş
        // duruşudur. Unity gözlük görüntüsünü kameranın yerel duruşundan değil, gözlüğün ham duruşunu kameranın
        // üst nesnesine uygulayarak çizer; bu yüzden "ortalama" kameranın yerel konumuna değil üst nesneye
        // konmalıdır. (İlk sürüm kameranın yerel konumunu düzeltiyordu: Unity bunu yok sayıyor, görüntü oda
        // içindeki ham konumdan, yani pilotun metrelerce dışından çiziliyordu.)
        Transform _origin, _track, _handL, _handR;
        float _farT;
        Camera _cam;
        bool _hasRef;
        Vector3 _headRef;
        float _yawRef;
        float _clapT;
        bool _clapLatched, _aPrev, _xPrev, _yPrev;
        float _lostL = 99f, _lostR = 99f;
        // El takibinde her elin eklemleri küçük kürelerle çizilir (el iskeleti): elin algılandığı ve nerede
        // olduğu görülsün. Kumandayla tek küre (uç) yeter.
        const int JointCount = 26;
        Transform[] _jointsL, _jointsR;
        Material _handMat;
#if PG_XR_HANDS
        static readonly List<XRHandSubsystem> HandSystems = new List<XRHandSubsystem>();
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            GameObject go = new GameObject("VRRig");
            DontDestroyOnLoad(go);
            go.AddComponent<VRRig>();
        }

        static readonly List<XRDisplaySubsystem> Displays = new List<XRDisplaySubsystem>();

        /// <summary>Çalışan bir XR görüntü alt sistemi (gözlük) var mı?</summary>
        static bool DeviceActive()
        {
            SubsystemManager.GetSubsystems(Displays);
            for (int i = 0; i < Displays.Count; i++)
                if (Displays[i] != null && Displays[i].running) return true;
            return false;
        }

        void OnEnable() { Application.onBeforeRender += BeforeRender; }
        void OnDisable() { Application.onBeforeRender -= BeforeRender; }

        static bool HeadPose(out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero;
            rot = Quaternion.identity;
            InputDevice eye = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (eye.isValid && eye.TryGetFeatureValue(CommonUsages.centerEyePosition, out pos)
                && eye.TryGetFeatureValue(CommonUsages.centerEyeRotation, out rot)) return true;
            InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            return head.isValid && head.TryGetFeatureValue(CommonUsages.devicePosition, out pos)
                   && head.TryGetFeatureValue(CommonUsages.deviceRotation, out rot);
        }

        /// <summary>
        /// Elin izleme uzayındaki konumu (fren için) ve parmak ucu (menü için). Önce el takibi (bilek ve işaret
        /// parmağı ucu), yoksa kumanda (konumu ve 6 cm önü).
        /// </summary>
        static bool HandPosition(bool left, out Vector3 pos, out Vector3 tip)
        {
            pos = Vector3.zero;
            tip = Vector3.zero;
#if PG_XR_HANDS
            SubsystemManager.GetSubsystems(HandSystems);
            for (int i = 0; i < HandSystems.Count; i++)
            {
                XRHandSubsystem hs = HandSystems[i];
                if (hs == null || !hs.running) continue;
                XRHand hand = left ? hs.leftHand : hs.rightHand;
                if (!hand.isTracked) continue;
                pos = hand.rootPose.position;
                tip = pos;
                Pose tipPose;
                if (hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out tipPose)) tip = tipPose.position;
                return true;
            }
#endif
            InputDevice dev = InputDevices.GetDeviceAtXRNode(left ? XRNode.LeftHand : XRNode.RightHand);
            bool tracked;
            if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.isTracked, out tracked) && tracked
                && dev.TryGetFeatureValue(CommonUsages.devicePosition, out pos))
            {
                Quaternion rot;
                tip = dev.TryGetFeatureValue(CommonUsages.deviceRotation, out rot) ? pos + rot * new Vector3(0f, 0f, 0.06f) : pos;
                return true;
            }
            return false;
        }

        /// <summary>Sıkıştırma: el takibinde başparmak ucu işaret parmağı ucuna değer; kumandada tetik.</summary>
        static bool Pinch(bool left)
        {
#if PG_XR_HANDS
            SubsystemManager.GetSubsystems(HandSystems);
            for (int i = 0; i < HandSystems.Count; i++)
            {
                XRHandSubsystem hs = HandSystems[i];
                if (hs == null || !hs.running) continue;
                XRHand hand = left ? hs.leftHand : hs.rightHand;
                if (!hand.isTracked) continue;
                Pose a, b;
                if (hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out a) && hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out b))
                    return (a.position - b.position).magnitude < 0.022f;
            }
#endif
            return Button(left ? XRNode.LeftHand : XRNode.RightHand, CommonUsages.triggerButton);
        }

        Transform[] MakeJoints(string name)
        {
            Transform[] list = new Transform[JointCount];
            if (_handMat == null)
            {
                Shader sh = Resources.Load<Shader>("Paraglider/VRPanel");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                _handMat = new Material(sh);
                _handMat.color = new Color(0.98f, 0.80f, 0.64f, 1f);
                // El her zaman görünsün: sanal kolun, eldivenin ya da menünün arkasında kalınca kayboluyordu.
                if (_handMat.HasProperty("_ZTest")) _handMat.SetFloat("_ZTest", 8f);
                _handMat.renderQueue = 3900;
            }
            for (int i = 0; i < JointCount; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = name + i;
                Collider col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
                go.transform.SetParent(_origin, false);
                // Bilek ve avuç iri, parmak eklemleri küçük.
                go.transform.localScale = Vector3.one * (i < 2 ? 0.040f : 0.021f);
                Renderer r = go.GetComponent<Renderer>();
                if (r != null) { r.sharedMaterial = _handMat; r.sortingOrder = 39; }
                go.SetActive(false);
                list[i] = go.transform;
            }
            return list;
        }

        /// <summary>El takibi varsa elin eklemlerini çizer; yoksa hepsini gizler. Çizdiyse true.</summary>
        bool DrawHand(bool left, Transform[] joints)
        {
            bool drawn = false;
#if PG_XR_HANDS
            SubsystemManager.GetSubsystems(HandSystems);
            for (int i = 0; i < HandSystems.Count && !drawn; i++)
            {
                XRHandSubsystem hs = HandSystems[i];
                if (hs == null || !hs.running) continue;
                XRHand hand = left ? hs.leftHand : hs.rightHand;
                if (!hand.isTracked) continue;
                for (int j = 0; j < JointCount; j++)
                {
                    Pose pose;
                    bool ok = hand.GetJoint(XRHandJointIDUtility.FromIndex(j)).TryGetPose(out pose);
                    if (joints[j].gameObject.activeSelf != ok) joints[j].gameObject.SetActive(ok);
                    if (ok) joints[j].localPosition = ToView(pose.position);
                }
                drawn = true;
            }
#endif
            if (!drawn)
                for (int j = 0; j < JointCount; j++)
                    if (joints[j].gameObject.activeSelf) joints[j].gameObject.SetActive(false);
            return drawn;
        }

        static bool Button(XRNode node, InputFeatureUsage<bool> usage)
        {
            InputDevice dev = InputDevices.GetDeviceAtXRNode(node);
            bool down;
            return dev.isValid && dev.TryGetFeatureValue(usage, out down) && down;
        }

        void EnsureRig()
        {
            if (_origin == null)
            {
                _origin = new GameObject("VROrigin").transform;
                _track = new GameObject("VRTrackingSpace").transform;
                _track.SetParent(_origin, false);
                _handL = MakeHand("VRHandL");
                _handR = MakeHand("VRHandR");
                _jointsL = MakeJoints("VRJointL");
                _jointsR = MakeJoints("VRJointR");
            }
            if (_cam == null || _cam.transform.parent != _track)
            {
                Camera cam = Camera.main;
                if (cam == null) return;
                _cam = cam;
                // Yörünge kamerası kapatılır: kamerayı artık baş yönetir.
                Behaviour orbit = cam.GetComponent("OrbitCamera") as Behaviour;
                if (orbit != null) orbit.enabled = false;
                cam.transform.SetParent(_track, false);
                cam.nearClipPlane = NearM;         // kendi gövden ve kolların kesilmeden görünsün
            }
        }

        Transform MakeHand(string name)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(_origin, false);
            go.transform.localScale = Vector3.one * 0.026f;
            // Parmak ucu işareti: menünün üstünde de görünsün diye menüyle aynı ışıksız gölgelendirici, daha geç sırada.
            Shader sh = Resources.Load<Shader>("Paraglider/VRPanel");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            Renderer r = go.GetComponent<Renderer>();
            if (sh != null && r != null)
            {
                Material m = new Material(sh);
                m.color = new Color(0.30f, 0.95f, 1f, 1f);          // dokunan uç: açık mavi, her zaman üstte
                if (m.HasProperty("_ZTest")) m.SetFloat("_ZTest", 8f);
                m.renderQueue = 3950;
                r.sharedMaterial = m;
                r.sortingOrder = 40;
            }
            go.SetActive(false);
            return go.transform;
        }

        void Recenter(Vector3 headPos, Quaternion headRot)
        {
            _headRef = headPos;
            _yawRef = headRot.eulerAngles.y;
            _hasRef = true;
        }

        /// <summary>İzleme uzayındaki bir noktayı / duruşu pilot koltuğuna göre yerel uzaya çevirir.</summary>
        Vector3 ToLocal(Vector3 trackingPos)
        {
            return Quaternion.Euler(0f, -_yawRef, 0f) * (trackingPos - _headRef);
        }

        const float NearM = 0.04f;
        Vector3 _headNow, _eyeLocal;

        /// <summary>
        /// Görüş, pilotun sanal başına kilitlenir: bakış yönü gözlükten birebir alınır, ama gözün YERİ gerçek
        /// başın odadaki yerinden değil sanal gövdeden gelir (göz noktası + boyun ekseni çevresinde dönüş).
        ///
        /// Neden: gerçek baş konumu kullanılınca, oturuşunu değiştirmek ya da aşağı bakmak için öne eğilmek gözü
        /// sanal gövdeden 20-30 cm uzaklaştırıyordu; omuzlar ve üst kollar görüşün arkasında kalıyor, kol dirsekte
        /// bitiyor gibi görünüyordu (editörde tam göz noktasından çekilen resimlerde gövde ve kollar eksiksiz).
        /// Baş, gövdeye sabit olunca kendi gövden her zaman olması gereken yerdedir. Bedeli: öne / yana eğilince
        /// görüntü kaymaz (yalnızca dönme ve boyun hareketi vardır).
        /// </summary>
        void ApplyHead(Vector3 headPos, Quaternion headRot)
        {
            if (_origin == null || _track == null || _cam == null || !VRBridge.HasSeat) return;
            // Koltuk çizim anındaki yerinden okunur (kanat bu karede hareket ettikten sonra).
            Vector3 seatPos = VRBridge.SeatPositionNow != null ? VRBridge.SeatPositionNow() : VRBridge.SeatPosition;
            Quaternion seatRot = VRBridge.SeatRotationNow != null ? VRBridge.SeatRotationNow() : VRBridge.SeatRotation;
            _origin.SetPositionAndRotation(seatPos, seatRot);
            if (_cam.nearClipPlane != NearM) _cam.nearClipPlane = NearM;
            // İzleme uzayı, YUMUŞATILMIŞ baş konumu göz noktasına gelecek şekilde durur (Update içinde hesaplanır,
            // kare içinde değişmez). Anlık baş konumunu kare kare sıfırlamak, okunan duruş ile gözlüğün çizimde
            // kullandığı duruş arasındaki küçük farkı yakındaki gövdede titreme olarak gösteriyordu.
            Quaternion q = Quaternion.Euler(0f, -_yawRef, 0f);
            _track.localRotation = q;
            _track.localPosition = _eyeLocal - q * _headNow;
            _cam.transform.localPosition = headPos;
            _cam.transform.localRotation = headRot;
            VRBridge.EyeLocal = ToView(headPos);
        }

        /// <summary>
        /// Baş konumunun ve boyun kaymasının yavaş bileşeni (0,35 s). Görüş bunlara kilitlidir: oturuşunu
        /// değiştirmek ya da eğilip öyle kalmak yarım saniyede sıfırlanır (göz sanal gövdede kalır), hızlı küçük baş
        /// hareketleri ise gözlükteki gibi birebir geçer (titreme olmaz).
        /// </summary>
        void SmoothHead(Vector3 headPos, Quaternion headRot, float dt, bool snap)
        {
            Vector3 eye = VRBridge.EyeOffset(Quaternion.Euler(0f, -_yawRef, 0f) * headRot);
            float k = snap ? 1f : 1f - Mathf.Exp(-dt / 0.35f);
            _headNow = Vector3.Lerp(_headNow, headPos, k);
            _eyeLocal = Vector3.Lerp(_eyeLocal, eye, k);
        }

        /// <summary>İzleme uzayındaki bir noktayı (el, parmak) görüşle tutarlı koltuk yerel uzayına çevirir.</summary>
        Vector3 ToView(Vector3 trackingPos)
        {
            return _eyeLocal + Quaternion.Euler(0f, -_yawRef, 0f) * (trackingPos - _headNow);
        }

        void BeforeRender()
        {
            // Çizimden hemen önce baş duruşu yeniden okunur (gecikme en aza iner).
            if (!VRBridge.Active || !_hasRef) return;
            Vector3 p;
            Quaternion r;
            if (HeadPose(out p, out r)) ApplyHead(p, r);
        }

        void Update()
        {
            bool active = DeviceActive();
            VRBridge.Active = active;
            if (!active)
            {
                VRBridge.BrakesValid = false;
                return;
            }
            EnsureRig();
            Vector3 headPos;
            Quaternion headRot;
            if (!HeadPose(out headPos, out headRot)) return;
            // İzleme henüz başlamadıysa konum tam sıfır gelir: bununla ortalama yapılmaz.
            if (headPos.sqrMagnitude < 1e-8f) return;

            bool x = Button(XRNode.LeftHand, CommonUsages.primaryButton);
            // Baş, pilotun göz noktasında kalmalıdır; yoksa kendi gövden, kolların ve kolonlar yanlış yerde görünür
            // (oturuşunu değiştirince, arkana yaslanınca ya da gözlüğü ortalamadan sonra düzeltince olur).
            //  - Uçuş başlamadan: baş konumu her yönde 1,5 saniyede göz noktasına çekilir (oturuşun ne olursa olsun
            //    birkaç saniyede yerine oturursun).
            //  - Uçarken: yalnızca öne-arkaya ve yukarı-aşağı kayma yavaşça (6 s) düzeltilir. Yana kayma
            //    düzeltilmez, çünkü yana eğilmek ağırlık kaydırmadır.
            //  - Baş göz noktasından 30 cm'den fazla uzaklaşırsa görünüm tümüyle yeniden ortalanır.
            if (_hasRef)
            {
                float dtc = Mathf.Min(Time.deltaTime, 0.05f);
                Vector3 off = ToLocal(headPos);
                float kAll = VRBridge.Flying ? 0f : 1f - Mathf.Exp(-dtc / 1.5f);
                float kSag = VRBridge.Flying ? 1f - Mathf.Exp(-dtc / 6f) : kAll;
                Vector3 fix = new Vector3(off.x * kAll, off.y * kSag, off.z * kSag);
                _headRef += Quaternion.Euler(0f, _yawRef, 0f) * fix;
            }
            bool far = _hasRef && ToLocal(headPos).magnitude > 0.30f;
            _farT = far ? _farT + Mathf.Min(Time.deltaTime, 0.05f) : 0f;
            bool autoRecenter = _farT > 0.8f;
            if (autoRecenter) _farT = 0f;
            bool recentre = !_hasRef || (x && !_xPrev) || VRBridge.RecenterRequest || autoRecenter;
            if (recentre) Recenter(headPos, headRot);
            VRBridge.RecenterRequest = false;
            _xPrev = x;
            SmoothHead(headPos, headRot, Mathf.Min(Time.deltaTime, 0.05f), recentre);
            ApplyHead(headPos, headRot);

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector3 hl, hr, tl, tr;
            bool okL = HandPosition(true, out hl, out tl), okR = HandPosition(false, out hr, out tr);
            _lostL = okL ? 0f : _lostL + dt;
            _lostR = okR ? 0f : _lostR + dt;
            bool menu = VRBridge.MenuOpen;
            if (menu)
            {
                // Menü açıkken eller düğmelere uzanır: fren sayılmaz, oyun frenleri dinlenme konumuna alır.
                VRBridge.LeftBrake = VRBridge.RightBrake = 0f;
                VRBridge.BrakesValid = false;
            }
            else
            {
                if (okL && !VRBridge.HandBusyL) VRBridge.LeftBrake = Mathf.MoveTowards(VRBridge.LeftBrake, BrakeFromHand(headPos, hl), 5f * dt);
                if (okR && !VRBridge.HandBusyR) VRBridge.RightBrake = Mathf.MoveTowards(VRBridge.RightBrake, BrakeFromHand(headPos, hr), 5f * dt);
                // Eller hiç izlenmiyorsa (uzun süredir kayıp) frenleri oyunun öbür girdilerine bırak.
                VRBridge.BrakesValid = _lostL < 3f || _lostR < 3f;
            }
            // Parmak uçları (koltuk yerel uzayında): menü bunlarla dokunulur, küçük küreler de buradadır.
            VRBridge.Origin = _origin;
            VRBridge.TipLValid = okL;
            VRBridge.TipRValid = okR;
            if (okL) VRBridge.TipL = ToView(tl);
            if (okR) VRBridge.TipR = ToView(tr);
            VRBridge.PinchL = okL && Pinch(true);
            VRBridge.PinchR = okR && Pinch(false);
            if (_handL != null)
            {
                // El takibinde iskelet çizilir (uç küresi gerekmez); kumandada yalnızca uç küresi.
                bool skL = _jointsL != null && DrawHand(true, _jointsL), skR = _jointsR != null && DrawHand(false, _jointsR);
                _handL.gameObject.SetActive(okL);
                _handR.gameObject.SetActive(okR);
                if (okL) _handL.localPosition = VRBridge.TipL;
                if (okR) _handR.localPosition = VRBridge.TipR;
            }

            // Ağırlık: başın yana kayması (3 cm ölü bölge, 15 cm'de tam).
            float lean = ToLocal(headPos).x;
            float mag = Mathf.Clamp01((Mathf.Abs(lean) - 0.03f) / 0.12f);
            VRBridge.WeightShift = Mathf.Sign(lean) * mag;

            // Hızlandırıcı: sağ kumanda çubuğu ileri / geri.
            Vector2 stick;
            InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            VRBridge.SpeedBarRate = right.isValid && right.TryGetFeatureValue(CommonUsages.primary2DAxis, out stick)
                                    && Mathf.Abs(stick.y) > 0.25f ? stick.y : 0f;

            // Başlat / durdur: sağ kumandada A. Menü: sol kumandada Y (ya da menü tuşu), ya da iki eli bir saniye birleştirmek.
            bool a = Button(XRNode.RightHand, CommonUsages.primaryButton);
            if (a && !_aPrev) VRBridge.ToggleRequest = true;
            _aPrev = a;
            bool y = Button(XRNode.LeftHand, CommonUsages.secondaryButton) || Button(XRNode.LeftHand, CommonUsages.menuButton);
            if (y && !_yPrev) VRBridge.MenuRequest = true;
            _yPrev = y;
            bool together = okL && okR && (hl - hr).magnitude < 0.10f;
            if (together)
            {
                _clapT += dt;
                if (_clapT > 1f && !_clapLatched)
                {
                    _clapLatched = true;
                    VRBridge.MenuRequest = true;
                }
            }
            else
            {
                _clapT = 0f;
                _clapLatched = false;
            }
        }

        static float BrakeFromHand(Vector3 headPos, Vector3 handPos)
        {
            return Mathf.Clamp01((headPos.y + BrakeZeroAboveM - handPos.y - BrakeDeadM) / BrakeTravelM);
        }
    }
}
