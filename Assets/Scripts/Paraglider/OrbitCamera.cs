using UnityEngine;
using UnityEngine.InputSystem;

namespace ParaglidingSim
{
    /// <summary>
    /// Modeli incelemek için yörünge kamerası (Input System).
    /// Sol tuş sürükle = sahneyi kaydır, sağ tuş sürükle = döndür, tekerlek = yakınlaş.
    /// </summary>
    public class OrbitCamera : MonoBehaviour
    {
        [Tooltip("Doluysa kamera bu nesneyi izler; target ona göre ofsettir")]
        public Transform follow;
        public Vector3 target = new Vector3(0f, 4.2f, 0f);
        public float distance = 12.5f;
        public float yaw = 0f;
        public float pitch = 7f;
        public float minDistance = 2f;
        public float maxDistance = 80f;
        public float orbitSpeed = 0.25f;
        public float panSpeed = 0.0015f;

        [Tooltip("Açıkken kamera izlenen nesnenin baktığı yönle birlikte döner")]
        public bool followHeading = true;

        bool _leftPan;
        // Dokunmatik: arayüzün dışında başlayan dokunuşlar kamerayı yönetir (kimlik -> serbest mi).
        readonly System.Collections.Generic.Dictionary<int, bool> _touchFree = new System.Collections.Generic.Dictionary<int, bool>();
        readonly System.Collections.Generic.List<int> _touchGone = new System.Collections.Generic.List<int>();
        readonly System.Collections.Generic.HashSet<int> _touchSeen = new System.Collections.Generic.HashSet<int>();
        float _pinch;

        /// <summary>Telefon / tablet: boş alanda tek parmak sürükle = döndür, iki parmakla aç / kapa = yakınlaş.</summary>
        void TouchOrbit()
        {
            Touchscreen ts = Touchscreen.current;
            if (ts == null || !ParagliderShowcaseUI.TouchMode)
            {
                _touchFree.Clear();
                _pinch = 0f;
                return;
            }
            _touchSeen.Clear();
            int n = 0;
            Vector2 p0 = Vector2.zero, p1 = Vector2.zero, d0 = Vector2.zero;
            for (int i = 0; i < ts.touches.Count; i++)
            {
                UnityEngine.InputSystem.Controls.TouchControl t = ts.touches[i];
                UnityEngine.InputSystem.TouchPhase phase = t.phase.ReadValue();
                if (phase == UnityEngine.InputSystem.TouchPhase.None || phase == UnityEngine.InputSystem.TouchPhase.Ended
                    || phase == UnityEngine.InputSystem.TouchPhase.Canceled) continue;
                int id = t.touchId.ReadValue();
                Vector2 pos = t.position.ReadValue();
                _touchSeen.Add(id);
                bool free;
                if (!_touchFree.TryGetValue(id, out free))
                {
                    free = !ParagliderShowcaseUI.TouchCaptured(id) && !ParagliderShowcaseUI.OverUi(pos) && GUIUtility.hotControl == 0;
                    _touchFree[id] = free;
                }
                if (!free || ParagliderShowcaseUI.TouchCaptured(id)) continue;
                if (n == 0) { p0 = pos; d0 = t.delta.ReadValue(); }
                else if (n == 1) p1 = pos;
                n++;
            }
            _touchGone.Clear();
            foreach (System.Collections.Generic.KeyValuePair<int, bool> kv in _touchFree)
                if (!_touchSeen.Contains(kv.Key)) _touchGone.Add(kv.Key);
            for (int i = 0; i < _touchGone.Count; i++) _touchFree.Remove(_touchGone[i]);

            if (n == 1)
            {
                // Ekran çözünürlüğünden bağımsız: 1080 satırlık ekrandaki fare duyarlılığına denk.
                float k = orbitSpeed * 1080f / Mathf.Max(480f, Screen.height);
                yaw += d0.x * k;
                pitch = Mathf.Clamp(pitch - d0.y * k, -85f, 85f);
                _pinch = 0f;
            }
            else if (n >= 2)
            {
                float gap = Mathf.Max(20f, (p0 - p1).magnitude);
                if (_pinch > 0f) distance = Mathf.Clamp(distance * _pinch / gap, minDistance, maxDistance);
                _pinch = gap;
            }
            else _pinch = 0f;
        }
        float _heading, _headingV;

        void LateUpdate()
        {
            TouchOrbit();
            Mouse mouse = ParagliderShowcaseUI.TouchMode ? null : Mouse.current;
            if (mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                // Sol tuşla kaydırma yalnızca tıklama panelin dışında başladıysa etkin olur.
                if (mouse.leftButton.wasPressedThisFrame)
                    _leftPan = !ParagliderShowcaseUI.PointerOverPanel && GUIUtility.hotControl == 0;
                if (!mouse.leftButton.isPressed) _leftPan = false;
                if (mouse.rightButton.isPressed)
                {
                    yaw += delta.x * orbitSpeed;
                    pitch = Mathf.Clamp(pitch - delta.y * orbitSpeed, -85f, 85f);
                }
                else if (mouse.middleButton.isPressed || (mouse.leftButton.isPressed && _leftPan))
                {
                    float k = panSpeed * distance;
                    target -= transform.right * (delta.x * k);
                    target -= transform.up * (delta.y * k);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    distance = Mathf.Clamp(distance * (scroll > 0f ? 0.9f : 1.1f), minDistance, maxDistance);
                }
            }

            float targetHeading = (follow != null && followHeading) ? follow.eulerAngles.y : 0f;
            _heading = Mathf.SmoothDampAngle(_heading, targetHeading, ref _headingV, 0.35f);
            Quaternion rot = Quaternion.Euler(pitch, yaw + _heading, 0f);
            Vector3 pivot = follow != null
                ? follow.position + Quaternion.Euler(0f, _heading, 0f) * target
                : target;
            Vector3 back = -(rot * Vector3.forward);
            Vector3 camPos = pivot + back * distance;
            Quaternion camRot = rot;
            // Kamera asla arazinin altına girmez. Altında kalacaksa önce izlenen noktaya doğru yaklaşır
            // (yüzeyin üstünde kalan en uzak mesafe); o da yetmezse yüzeyin üstüne kaldırılır ve yeniden
            // izlenen noktaya çevrilir.
            const float clearance = 1.8f;
            if (camPos.y < SimEnvironment.SurfaceHeight(camPos.x, camPos.z) + clearance)
            {
                float lo = 0f, hi = distance;
                for (int i = 0; i < 10; i++)
                {
                    float mid = 0.5f * (lo + hi);
                    Vector3 p = pivot + back * mid;
                    if (p.y >= SimEnvironment.SurfaceHeight(p.x, p.z) + clearance) lo = mid; else hi = mid;
                }
                camPos = pivot + back * Mathf.Max(lo, Mathf.Min(distance, 3f));
                float floor = SimEnvironment.SurfaceHeight(camPos.x, camPos.z) + clearance;
                if (camPos.y < floor) camPos.y = floor;
                Vector3 look = pivot - camPos;
                if (look.sqrMagnitude > 0.01f) camRot = Quaternion.LookRotation(look, Vector3.up);
            }
            transform.position = camPos;
            transform.rotation = camRot;
        }
    }
}
