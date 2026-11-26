using System.Collections.Generic;
using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Kare yedek paraşütün görüntüsü: turuncu-beyaz panelli kare kubbe, kenarlardan toplanma noktasına inen
    /// hatlar ve harnese bağlanan kolon. Kanat nesnesinin çocuğudur; orijini karabina noktasıdır.
    /// Açılma oranına göre önce yana doğru uzar (fırlatma), sonra pilotun üstüne gelip dolar.
    /// Boyutlar tipik bir yarış harnesi kare yedeğine göredir (kenar ≈ 6 m, alan ≈ 36 m²); kesin model değildir.
    /// </summary>
    public class ReserveChute : MonoBehaviour
    {
        public const float Side = 6.0f;
        public const float LineLength = 5.2f;
        public const float BridleLength = 1.3f;

        FlightSim _sim;
        Mesh _mesh;
        Material[] _mats;
        MeshRenderer _renderer;

        public static ReserveChute Create(FlightSim sim)
        {
            GameObject go = new GameObject("__Reserve");
            go.transform.SetParent(sim.transform, false);
            ReserveChute r = go.AddComponent<ReserveChute>();
            r._sim = sim;
            r.Build();
            return r;
        }

        static Material NewMat(Color c)
        {
            Material template = Resources.Load<Material>("Paraglider/WingCloth");
            Material m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            return m;
        }

        static void Tube(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, float r)
        {
            Vector3 d = (b - a).normalized;
            Vector3 x = Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right).normalized * r;
            Vector3 y = Vector3.Cross(d, x).normalized * r;
            int i0 = v.Count;
            v.Add(a + x); v.Add(a + y); v.Add(a - x); v.Add(a - y);
            v.Add(b + x); v.Add(b + y); v.Add(b - x); v.Add(b - y);
            for (int k = 0; k < 4; k++)
            {
                int k1 = (k + 1) % 4;
                t.Add(i0 + k); t.Add(i0 + 4 + k); t.Add(i0 + 4 + k1);
                t.Add(i0 + k); t.Add(i0 + 4 + k1); t.Add(i0 + k1);
            }
        }

        /// <summary>Kubbe yüzeyi: kare, ortası kabarık, köşeleri hatlarla aşağı çekilmiş, kenarları dalgalı.</summary>
        static Vector3 Dome(float u, float w)
        {
            float half = Side * 0.5f;
            float r = Mathf.Max(Mathf.Abs(u), Mathf.Abs(w));
            float y = 1.15f * (1f - r * r) - 0.55f * Mathf.Abs(u * w);
            // Kenarda hat bağlantıları arasında kumaş hafifçe kabarır.
            float edge = Mathf.Clamp01((r - 0.75f) / 0.25f);
            y += 0.10f * edge * Mathf.Cos((Mathf.Abs(u) > Mathf.Abs(w) ? w : u) * Mathf.PI * 3f);
            // Yan kenarlar yük altında biraz içe çekilir.
            float pinch = 1f - 0.06f * edge;
            return new Vector3(u * half * pinch, BridleLength + LineLength + y, w * half * pinch);
        }

        void Build()
        {
            const int n = 12;
            List<Vector3> verts = new List<Vector3>();
            List<int> orange = new List<int>(), white = new List<int>(), lines = new List<int>();
            for (int j = 0; j <= n; j++)
                for (int i = 0; i <= n; i++)
                    verts.Add(Dome(-1f + 2f * i / n, -1f + 2f * j / n));
            for (int j = 0; j < n; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                    // Dört büyük panel düzeni: çapraz paneller aynı renk.
                    List<int> dst = ((i * 4 / n) + (j * 4 / n)) % 2 == 0 ? orange : white;
                    dst.Add(a); dst.Add(c); dst.Add(b);
                    dst.Add(b); dst.Add(c); dst.Add(d);
                }
            }
            // Hatlar: her kenarda dört bağlantı (köşeler dahil) -> toplanma noktası; oradan harnese kolon.
            Vector3 confluence = new Vector3(0f, BridleLength, 0f);
            for (int s = 0; s < 4; s++)
            {
                for (int k = 0; k < 3; k++)
                {
                    float f = -1f + 2f * k / 3f;
                    Vector3 rim = s == 0 ? Dome(f, -1f) : s == 1 ? Dome(1f, f) : s == 2 ? Dome(-f, 1f) : Dome(-1f, -f);
                    Tube(verts, lines, confluence, rim, 0.012f);
                }
            }
            Tube(verts, lines, confluence, Dome(0f, 0f), 0.010f);          // tepe hattı
            Tube(verts, lines, new Vector3(0.20f, 0.15f, -0.10f), confluence, 0.022f);
            Tube(verts, lines, new Vector3(-0.20f, 0.15f, -0.10f), confluence, 0.022f);

            _mesh = new Mesh();
            _mesh.name = "ReserveSquare";
            _mesh.SetVertices(verts);
            _mesh.subMeshCount = 3;
            _mesh.SetTriangles(orange, 0);
            _mesh.SetTriangles(white, 1);
            _mesh.SetTriangles(lines, 2);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _mats = new[]
            {
                NewMat(new Color(0.96f, 0.38f, 0.08f)),
                NewMat(new Color(0.96f, 0.96f, 0.94f)),
                NewMat(new Color(0.85f, 0.83f, 0.78f)),
            };
            _renderer.sharedMaterials = _mats;
            _renderer.enabled = false;
        }

        void LateUpdate()
        {
            if (_sim == null || _renderer == null) return;
            bool show = _sim.ReserveDeployed;
            if (_renderer.enabled != show) _renderer.enabled = show;
            if (!show) return;
            float open = _sim.ReserveOpen;
            float throwK = Mathf.Clamp01(_sim.ReserveTime / 0.6f);
            // Fırlatma: paket yana ve geriye uzar; açıldıkça pilotun üstüne döner ve dolar.
            float lean = Mathf.Lerp(78f, 0f, Mathf.SmoothStep(0f, 1f, open));
            float sway = open > 0.98f ? 4f * Mathf.Sin(_sim.ReserveTime * 1.7f) * Mathf.Exp(-(_sim.ReserveTime - 2.2f) / 9f) : 0f;
            // Kanat nesnesi yatmışsa yedek yine düşeyde dursun: ebeveynin yatışını geri al.
            Quaternion upright = Quaternion.Inverse(transform.parent.rotation) * Quaternion.Euler(0f, transform.parent.eulerAngles.y, 0f);
            transform.localRotation = upright * Quaternion.Euler(-18f * (1f - open), 0f, -lean + sway);
            float length = Mathf.Lerp(0.15f, 1f, throwK);
            float spread = Mathf.Lerp(0.10f, 1f, Mathf.SmoothStep(0f, 1f, open));
            // Dolarken kubbe bir an fazla açılıp geri gelir (nefes alma).
            spread *= 1f + 0.10f * Mathf.Sin(Mathf.Clamp01((open - 0.8f) / 0.2f) * Mathf.PI);
            transform.localScale = new Vector3(spread, length, spread);
            transform.localPosition = new Vector3(0.25f, 0.1f, -0.15f);
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_mats != null) for (int i = 0; i < _mats.Length; i++) if (_mats[i] != null) Destroy(_mats[i]);
        }
    }
}
