using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Ekranın sağında küçük, kuzeyi yukarıda harita: gerçek uydu görüntüsü (SimEnvironment.FarTexture) üstünde
    /// paraşütün yeri ve yönü; altında enlem / boylam ve irtifa. Panelden "Harita" düğmesiyle açılır.
    /// Harita 12 x 12 km'lik alanı gösterir; paraşüt bu alanın dışına çıkarsa görünüm paraşütü ortalar.
    /// </summary>
    public class MiniMap : MonoBehaviour
    {
        public static bool Show = true;      // harita açılışta açık gelir (kullanıcı isteği)
        const float Size = 300f;
        // Harita merkezi (SimEnvironment ve Tools/dem_game.py ile aynı).
        const double Lat0 = 36.540, Lon0 = 29.150, MLat = 111132.0;

        Texture2D _arrow, _pixel;
        GUIStyle _text, _centre;

        Texture2D Pixel()
        {
            if (_pixel == null)
            {
                _pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _pixel.SetPixel(0, 0, Color.white);
                _pixel.Apply();
            }
            return _pixel;
        }

        /// <summary>Yukarı bakan ok (beyaz kenarlı kırmızı üçgen); yöne göre döndürülerek çizilir.</summary>
        Texture2D Arrow()
        {
            if (_arrow == null)
            {
                const int n = 32;
                _arrow = new Texture2D(n, n, TextureFormat.RGBA32, false);
                Color32[] pix = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        // Tepe yukarıda (y = n-1), taban y = 3'te; arkada küçük bir çentik.
                        float t = (n - 1 - y) / (float)(n - 4);
                        float halfW = 12f * t;
                        float dx = Mathf.Abs(x - (n - 1) * 0.5f);
                        bool inside = y >= 3 && dx <= halfW && !(y < 10 && dx < (10 - y) * 1.2f);
                        bool core = inside && dx <= halfW - 2.5f && y >= 6;
                        pix[y * n + x] = core ? new Color32(235, 40, 30, 255) : inside ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                    }
                _arrow.SetPixels32(pix);
                _arrow.Apply();
            }
            return _arrow;
        }

        void OnGUI()
        {
            if (!Show) return;
            ParagliderWing wing = ParagliderWing.Instance;
            if (wing == null) return;
            if (_text == null)
            {
                _text = new GUIStyle(GUI.skin.label);
                _text.fontSize = 12;
                _text.normal.textColor = Color.white;
                _centre = new GUIStyle(_text);
                _centre.alignment = TextAnchor.MiddleCenter;
            }
            // Ana arayüzle aynı ölçek (yüksek çözünürlükte büyür); konumlar ölçeklenmiş ekran genişliğine göredir.
            float scale = ParagliderShowcaseUI.GuiScale;
            Matrix4x4 baseMatrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUI.matrix = baseMatrix;
            float screenW = Screen.width / scale;
            Vector3 p = wing.transform.position;
            float half = SimEnvironment.TerrainSize * 0.5f;
            // Görünümün merkezi: paraşüt haritanın içindeyse harita merkezi, dışındaysa paraşüt.
            float cx = 0f, cz = 0f;
            if (Mathf.Abs(p.x) > half * 0.95f || Mathf.Abs(p.z) > half * 0.95f) { cx = p.x; cz = p.z; }

            Rect box = new Rect(screenW - Size - 12f, 226f, Size, Size + 42f);
            Rect map = new Rect(box.x, box.y, Size, Size);
            GUI.color = new Color(0f, 0f, 0f, 0.78f);
            GUI.DrawTexture(new Rect(box.x - 3f, box.y - 3f, box.width + 6f, box.height + 6f), Pixel());
            GUI.color = Color.white;

            Texture2D far = SimEnvironment.FarTexture;
            if (far != null)
            {
                float fh = SimEnvironment.FarHalf;
                Rect uv = new Rect((cx - half + fh) / (2f * fh), (cz - half + fh) / (2f * fh), half / fh, half / fh);
                GUI.DrawTextureWithTexCoords(map, far, uv);
            }
            else GUI.Label(map, L.English ? "Map image not downloaded yet" : "Harita görüntüsü henüz inmedi", _centre);

            // Paraşüt: konumda, burnu uçuş yönüne dönük ok. Kuzey yukarıda, doğu sağda.
            float mx = map.x + Mathf.Clamp01((p.x - cx + half) / (2f * half)) * Size;
            float my = map.y + (1f - Mathf.Clamp01((p.z - cz + half) / (2f * half))) * Size;
            // (GUIUtility.RotateAroundPivot ölçekli matriste kayar; dönüş elle birleştirilir.)
            Vector3 pivot = new Vector3(mx, my, 0f);
            GUI.matrix = baseMatrix * Matrix4x4.TRS(pivot, Quaternion.Euler(0f, 0f, wing.transform.eulerAngles.y), Vector3.one) * Matrix4x4.Translate(-pivot);
            GUI.DrawTexture(new Rect(mx - 10f, my - 10f, 20f, 20f), Arrow());
            GUI.matrix = baseMatrix;
            GUI.Label(new Rect(map.x + 4f, map.y + 2f, 30f, 18f), L.English ? "N" : "K", _text);

            double lat = Lat0 + p.z / MLat;
            double lon = Lon0 + p.x / (111320.0 * System.Math.Cos(Lat0 * System.Math.PI / 180.0));
            string ns = L.English ? "N" : "K", ew = L.English ? "E" : "D";
            string line1 = lat.ToString("F5") + "° " + ns + "    " + lon.ToString("F5") + "° " + ew;
            float agl = p.y - SimEnvironment.SurfaceHeight(p.x, p.z);
            string line2 = (L.English ? "Altitude " : "İrtifa ") + p.y.ToString("F0") + " m    "
                           + (L.English ? "above ground " : "yerden ") + agl.ToString("F0") + " m";
            GUI.Label(new Rect(map.x + 6f, map.yMax + 2f, Size - 12f, 18f), line1, _text);
            GUI.Label(new Rect(map.x + 6f, map.yMax + 20f, Size - 12f, 18f), line2, _text);
        }
    }
}
