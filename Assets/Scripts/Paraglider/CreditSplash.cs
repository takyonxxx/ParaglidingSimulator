using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Açılış yazısı: Unity'nin "Made with Unity" ekranının hemen ardından, aynı tarzda (koyu zemin, küçük
    /// aralıklı üst satır, büyük ad; yumuşak belirme, hafif büyüme, yumuşak silinme) geliştiricinin adı
    /// gösterilir.
    ///
    /// Beklemeden gelmesi için arazi ve hava kurulumu (birkaç saniye süren ağır iş) yazı belirdikten SONRA
    /// yapılır: yazı ekrandayken sahne arkada kurulur, kurulum bitince yazı silinir ve simülatör görünür.
    /// Yalnızca derlenmiş oyunda çalışır; editörde kurulum hemen yapılır.
    /// </summary>
    public class CreditSplash : MonoBehaviour
    {
        const float FadeIn = 0.32f, Hold = 0.12f, FadeOut = 0.75f;

        static System.Action _build;
        float _t;
        bool _built;
        GUIStyle _name, _top;
        Texture2D _pixel;

        /// <summary>Yazıyı başlatır; build, yazı belirdikten sonra bir kez çağrılır.</summary>
        public static void Begin(System.Action build)
        {
            _build = build;
            GameObject go = new GameObject("CreditSplash");
            DontDestroyOnLoad(go);
            go.AddComponent<CreditSplash>();
        }

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        void Update()
        {
            // Kurulum karesi çok uzun sürer: o karenin süresi yazının süresinden sayılmaz.
            _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (!_built && _t >= FadeIn + 0.04f)
            {
                _built = true;
                System.Action b = _build;
                _build = null;
                if (b != null) b();
            }
            if (_t > FadeIn + Hold + FadeOut) Destroy(gameObject);
        }

        void OnGUI()
        {
            GUI.depth = -10000;         // panelin ve göstergelerin üstünde çizilir
            if (Event.current.type != EventType.Repaint) return;
            if (_pixel == null)
            {
                _pixel = new Texture2D(1, 1);
                _pixel.SetPixel(0, 0, Color.white);
                _pixel.Apply();
                _name = new GUIStyle(GUI.skin.label);
                _name.alignment = TextAnchor.MiddleCenter;
                _name.fontStyle = FontStyle.Bold;
                _name.normal.textColor = Color.white;
                _name.wordWrap = false;
                _top = new GUIStyle(_name);
                _top.fontStyle = FontStyle.Normal;
            }
            float total = FadeIn + Hold + FadeOut;
            // Zemin sonuna kadar kapalı kalır, son bölümde simülatörün üstünden yumuşakça silinir.
            float cover = 1f - Smooth((_t - FadeIn - Hold) / FadeOut);
            float nameA = Smooth(_t / FadeIn) * cover;
            float topA = Smooth((_t - 0.08f) / FadeIn) * cover;          // üst satır bir an sonra gelir
            // Yazı belirdikten sonra büyümez, yerinde durur; kurulum biter bitmez yumuşakça oyuna geçilir.
            const float zoom = 1f;
            // Yazı büyük puntoyla çizilip küçültülür: ölçek değişirken harfler titremez, kenarları yumuşak kalır.
            const float over = 1.25f;
            float text = nameA;

            Color old = GUI.color;
            Matrix4x4 oldM = GUI.matrix;
            GUI.color = new Color(0.137f, 0.122f, 0.125f, cover);          // Unity açılış ekranının koyu zemini
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _pixel);

            float k = Screen.height / 1080f;
            Vector2 c = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            GUI.matrix = Matrix4x4.TRS(new Vector3(c.x, c.y, 0f), Quaternion.identity, new Vector3(zoom / over, zoom / over, 1f))
                         * Matrix4x4.TRS(new Vector3(-c.x, -c.y, 0f), Quaternion.identity, Vector3.one);
            float ks = k * over;
            _top.fontSize = Mathf.RoundToInt(24f * ks);
            _name.fontSize = Mathf.RoundToInt(58f * ks);
            // Dikdörtgenler merkez çevresinde büyütülmüş ölçüde verilir; matris hepsini birlikte küçültür.
            float w = Screen.width * over;
            GUI.color = new Color(0.80f, 0.80f, 0.80f, topA);
            GUI.Label(new Rect(c.x - 0.5f * w, c.y - 74f * ks, w, 40f * ks), "D E V E L O P E D   B Y", _top);
            GUI.color = new Color(1f, 1f, 1f, text);
            GUI.Label(new Rect(c.x - 0.5f * w, c.y - 30f * ks, w, 80f * ks), "Türkay Biliyor", _name);
            GUI.matrix = oldM;
            GUI.color = old;
        }

        void OnDestroy()
        {
            if (_pixel != null) Destroy(_pixel);
        }
    }
}
