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

        Transform _origin, _handL, _handR;
        Camera _cam;
        bool _hasRef;
        Vector3 _headRef;
        float _yawRef;
        float _clapT;
        bool _clapLatched, _aPrev, _xPrev, _yPrev;
        float _lostL = 99f, _lostR = 99f;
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
                _handL = MakeHand("VRHandL");
                _handR = MakeHand("VRHandR");
            }
            if (_cam == null || _cam.transform.parent != _origin)
            {
                Camera cam = Camera.main;
                if (cam == null) return;
                _cam = cam;
                // Yörünge kamerası kapatılır: kamerayı artık baş yönetir.
                Behaviour orbit = cam.GetComponent("OrbitCamera") as Behaviour;
                if (orbit != null) orbit.enabled = false;
                cam.transform.SetParent(_origin, false);
                cam.nearClipPlane = 0.15f;
            }
        }

        Transform MakeHand(string name)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(_origin, false);
            go.transform.localScale = Vector3.one * 0.028f;
            // Parmak ucu işareti: menünün üstünde de görünsün diye menüyle aynı ışıksız gölgelendirici, daha geç sırada.
            Shader sh = Resources.Load<Shader>("Paraglider/VRPanel");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            Renderer r = go.GetComponent<Renderer>();
            if (sh != null && r != null)
            {
                Material m = new Material(sh);
                m.color = new Color(1f, 0.82f, 0.62f, 0.95f);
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

        void ApplyHead(Vector3 headPos, Quaternion headRot)
        {
            if (_origin == null || _cam == null || !VRBridge.HasSeat) return;
            _origin.SetPositionAndRotation(VRBridge.SeatPosition, VRBridge.SeatRotation);
            _cam.transform.localPosition = ToLocal(headPos);
            _cam.transform.localRotation = Quaternion.Euler(0f, -_yawRef, 0f) * headRot;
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

            bool x = Button(XRNode.LeftHand, CommonUsages.primaryButton);
            if (!_hasRef || (x && !_xPrev) || VRBridge.RecenterRequest) Recenter(headPos, headRot);
            VRBridge.RecenterRequest = false;
            _xPrev = x;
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
                if (okL) VRBridge.LeftBrake = Mathf.MoveTowards(VRBridge.LeftBrake, BrakeFromHand(headPos, hl), 5f * dt);
                if (okR) VRBridge.RightBrake = Mathf.MoveTowards(VRBridge.RightBrake, BrakeFromHand(headPos, hr), 5f * dt);
                // Eller hiç izlenmiyorsa (uzun süredir kayıp) frenleri oyunun öbür girdilerine bırak.
                VRBridge.BrakesValid = _lostL < 3f || _lostR < 3f;
            }
            // Parmak uçları (koltuk yerel uzayında): menü bunlarla dokunulur, küçük küreler de buradadır.
            VRBridge.Origin = _origin;
            VRBridge.TipLValid = okL;
            VRBridge.TipRValid = okR;
            if (okL) VRBridge.TipL = ToLocal(tl);
            if (okR) VRBridge.TipR = ToLocal(tr);
            if (_handL != null)
            {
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
            return Mathf.Clamp01((headPos.y - handPos.y - BrakeDeadM) / BrakeTravelM);
        }
    }
}
