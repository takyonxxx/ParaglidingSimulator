using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Açılış yazısı: Unity'nin kendi açılış ekranından hemen sonra, siyah zemin üzerinde geliştiricinin adı
    /// birkaç saniye görünür ve simülatörün üstünden yavaşça silinir. Yalnızca derlenmiş oyunda ve her
    /// açılışta bir kez çalışır.
    /// </summary>
    public class CreditSplash : MonoBehaviour
    {
        const float FadeIn = 0.5f, Hold = 2.2f, FadeOut = 1.0f;

        float _start = -1f;
        GUIStyle _title, _sub;
        Texture2D _black;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Show()
        {
            if (Application.isEditor) return;
            GameObject go = new GameObject("CreditSplash");
            DontDestroyOnLoad(go);
            go.AddComponent<CreditSplash>();
        }

        void OnGUI()
        {
            GUI.depth = -10000;         // panelin ve göstergelerin üstünde çizilir
            if (Event.current.type != EventType.Repaint) return;
            // Süre ilk çizimden sayılır: sahne kurulurken geçen zaman yazının süresinden yemez.
            if (_start < 0f) _start = Time.unscaledTime;
            float t = Time.unscaledTime - _start;
            if (t > FadeIn + Hold + FadeOut)
            {
                Destroy(gameObject);
                return;
            }
            if (_black == null)
            {
                _black = new Texture2D(1, 1);
                _black.SetPixel(0, 0, Color.white);
                _black.Apply();
                _title = new GUIStyle(GUI.skin.label);
                _title.alignment = TextAnchor.MiddleCenter;
                _title.fontStyle = FontStyle.Bold;
                _title.normal.textColor = Color.white;
                _sub = new GUIStyle(_title);
                _sub.fontStyle = FontStyle.Normal;
            }
            // Zemin: yazı görünürken tam siyah, sonunda simülatörün üstünden silinir.
            float cover = t < FadeIn + Hold ? 1f : 1f - (t - FadeIn - Hold) / FadeOut;
            float text = Mathf.Clamp01(t / FadeIn) * cover;
            GUI.depth = -10000;
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, cover);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _black);

            float k = Screen.height / 1080f;
            _title.fontSize = Mathf.RoundToInt(54f * k);
            _sub.fontSize = Mathf.RoundToInt(26f * k);
            GUI.color = new Color(1f, 1f, 1f, text);
            float cy = Screen.height * 0.5f;
            // Türkçe: ad üstte, "tarafından geliştirildi" altta. İngilizce: "Developed by" üstte, ad altta.
            bool en = L.English;
            GUI.Label(new Rect(0f, cy + (en ? -14f : -60f) * k, Screen.width, 70f * k), "Türkay Biliyor", _title);
            GUI.color = new Color(0.78f, 0.84f, 0.92f, text);
            GUI.Label(new Rect(0f, cy + (en ? -58f : 14f) * k, Screen.width, 40f * k),
                en ? "Developed by" : "tarafından geliştirildi", _sub);
            GUI.color = old;
        }

        void OnDestroy()
        {
            if (_black != null) Destroy(_black);
        }
    }
}
