using System.Collections.Generic;
using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Kare yedek paraşütün görüntüsü: yuvarlak köşeli kare kubbe (rengi seçilebilir, varsayılan sarı); dilim dilim kabaran kumaş, etekten
    /// toplanma noktasına inen hatlar ve harnese bağlanan kolon. Kanat nesnesinin çocuğudur; orijini karabina noktasıdır.
    /// Açılma oranına göre önce yana doğru uzar (fırlatma), sonra pilotun üstüne gelip dolar.
    /// Boyutlar tipik bir yarış harnesi kare yedeğine göredir (kenar ≈ 6 m, alan ≈ 36 m²); kesin model değildir.
    /// </summary>
    public class ReserveChute : MonoBehaviour
    {
        public const float Side = 6.0f;
        public const float LineLength = 5.2f;
        public const float BridleLength = 1.3f;

        FlightSim _sim;
        Mesh _mesh, _bridleMesh;
        Material[] _mats;
        MeshRenderer _renderer, _bridleRenderer;
        ParagliderWing _wing;
        string _lastColour;
        readonly List<Vector3> _bv = new List<Vector3>(32);
        readonly List<int> _bt = new List<int>(96);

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

        const int Gores = 20;

        /// <summary>
        /// Kubbe yüzeyi (kutupsal): r = 0 tepe, r = 1 etek; th = çevre açısı. Biçim, kare yedeklerin tipik
        /// görünüşüne göredir: üstten bakınca köşeleri yuvarlak kare; derin kubbe; hat bağlantıları arasında
        /// balon gibi kabaran dilimler (balkabağı görünümü); eteği içe ve aşağı kıvrılır; tepe, orta hatla
        /// aşağı çekilmiştir.
        /// </summary>
        static Vector3 Dome(float r, float th)
        {
            float half = Side * 0.5f;
            float c = Mathf.Abs(Mathf.Cos(th)), sn = Mathf.Abs(Mathf.Sin(th));
            // Yuvarlak köşeli kare (süper-elips, üs 4): kenar ortasında 1, köşede ~1.19.
            float outline = 1f / Mathf.Pow(c * c * c * c + sn * sn * sn * sn, 0.25f);
            // Dilim: bağlantı noktasında 0, iki bağlantının ortasında 1.
            float lobe = 0.5f - 0.5f * Mathf.Cos(Gores * th);
            float puff = lobe;
            float r2 = r * r;
            // Etek: son bölümde kumaş içe ve aşağı döner (mantar biçimi).
            float skirt = Mathf.Clamp01((r - 0.80f) / 0.20f);
            float rad = half * outline * (r * (1f - 0.10f * skirt * skirt) + 0.075f * puff * r2);
            float y = 2.05f * (1f - Mathf.Pow(r, 2.3f))                 // derin kubbe
                      + 0.30f * (puff - 0.35f) * r2                    // dilimler yukarı kabarır
                      - 0.55f * skirt * skirt                          // etek aşağı kıvrılır
                      - 0.45f * Mathf.Exp(-(r / 0.20f) * (r / 0.20f)); // tepe aşağı çekik
            return new Vector3(Mathf.Cos(th) * rad, BridleLength + LineLength + y, Mathf.Sin(th) * rad);
        }

        void Build()
        {
            const int rings = 16;
            int seg = Gores * 8;
            List<Vector3> verts = new List<Vector3>();
            List<int> cloth = new List<int>(), lines = new List<int>();
            for (int i = 0; i <= rings; i++)
            {
                float r = i / (float)rings;
                for (int j = 0; j < seg; j++)
                    verts.Add(Dome(Mathf.Max(r, 0.001f), 2f * Mathf.PI * j / seg));
            }
            for (int i = 0; i < rings; i++)
            {
                for (int j = 0; j < seg; j++)
                {
                    int j1 = (j + 1) % seg;
                    int a = i * seg + j, a1 = i * seg + j1, b = a + seg, b1 = a1 + seg;
                    cloth.Add(a); cloth.Add(b); cloth.Add(b1);
                    cloth.Add(a); cloth.Add(b1); cloth.Add(a1);
                }
            }
            // Hatlar: her dilim sınırından (etekteki bağlantı noktası) toplanma noktasına; ortada tepe hattı;
            // toplanma noktasından harnese iki kolon.
            Vector3 confluence = new Vector3(0f, BridleLength, 0f);
            // Hatlar dümdüz değildir: yük altında bile hava akımıyla dışa doğru hafifçe kavis yapar ve
            // kubbeye yaklaşırken açılır. Her hat kısa parçalardan oluşan yumuşak bir eğridir.
            for (int k = 0; k < Gores; k++)
            {
                Vector3 rim = Dome(1f, 2f * Mathf.PI * k / Gores);
                Vector3 radial = new Vector3(rim.x, 0f, rim.z).normalized;
                const int parts = 8;
                Vector3 prev = confluence;
                for (int q = 1; q <= parts; q++)
                {
                    float f = q / (float)parts;
                    // Kavis ortada en büyük; üst bölümde hat kubbe kenarına teğet yaklaşsın diye biraz daha açılır.
                    float bow = 0.22f * Mathf.Sin(Mathf.PI * f) + 0.10f * Mathf.Sin(Mathf.PI * f * f);
                    Vector3 pt = Vector3.Lerp(confluence, rim, f) + radial * bow;
                    Tube(verts, lines, prev, pt, 0.009f);
                    prev = pt;
                }
            }
            Tube(verts, lines, confluence, Dome(0.001f, 0f), 0.010f);
            // Kolon (toplanma noktasından harnese) ayrı çizilir: omuzlara bağlı kalması gerekir.

            _mesh = new Mesh();
            _mesh.name = "ReserveSquare";
            _mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            _mesh.SetVertices(verts);
            _mesh.subMeshCount = 2;
            _mesh.SetTriangles(cloth, 0);
            _mesh.SetTriangles(lines, 1);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _mats = new[]
            {
                NewMat(OzoneColours.GetReserve(OzoneColours.DefaultReserve).color),   // kumaş (renk panelden seçilir)
                NewMat(new Color(0.88f, 0.87f, 0.84f)),      // hatlar
            };
            _renderer.sharedMaterials = _mats;
            _renderer.enabled = false;

            // Kolon: toplanma noktasından tek kayış iner, pilotun başının üstünde ikiye ayrılıp iki omuz
            // askısına bağlanır. Kubbe sallansa da uçları omuzlarda kalsın diye her karede yeniden çizilir.
            GameObject bg = new GameObject("__ReserveBridle");
            bg.transform.SetParent(_sim.transform, false);
            _bridleMesh = new Mesh();
            _bridleMesh.name = "ReserveBridle";
            bg.AddComponent<MeshFilter>().sharedMesh = _bridleMesh;
            _bridleRenderer = bg.AddComponent<MeshRenderer>();
            _bridleRenderer.sharedMaterial = NewMat(new Color(0.16f, 0.16f, 0.18f));
            _bridleRenderer.enabled = false;
            _wing = _sim.GetComponent<ParagliderWing>();
        }

        void UpdateBridle()
        {
            if (_wing == null || _bridleMesh == null) return;
            Transform root = _sim.transform;
            Vector3 top = root.InverseTransformPoint(transform.TransformPoint(new Vector3(0f, BridleLength, 0f)));
            Vector3 left = _wing.ReserveAnchorLocal(-1), right = _wing.ReserveAnchorLocal(1);
            Vector3 mid = 0.5f * (left + right);
            // Ayrım noktası omuzların ~45 cm üstünde, toplanma noktasına doğru.
            Vector3 dir = top - mid;
            float len = dir.magnitude;
            Vector3 split = len > 0.5f ? mid + dir / len * Mathf.Min(0.45f, len * 0.6f) : top;
            _bv.Clear();
            _bt.Clear();
            Tube(_bv, _bt, split, top, 0.018f);
            Tube(_bv, _bt, left, split, 0.016f);
            Tube(_bv, _bt, right, split, 0.016f);
            _bridleMesh.Clear();
            _bridleMesh.SetVertices(_bv);
            _bridleMesh.SetTriangles(_bt, 0);
            _bridleMesh.RecalculateNormals();
            _bridleMesh.RecalculateBounds();
        }

        void LateUpdate()
        {
            if (_sim == null || _renderer == null) return;
            bool show = _sim.ReserveDeployed;
            if (_renderer.enabled != show) _renderer.enabled = show;
            if (_bridleRenderer != null && _bridleRenderer.enabled != show) _bridleRenderer.enabled = show;
            if (!show) return;
            // Kumaş rengi panelden seçilir.
            if (_wing != null && _wing.reserveColour != _lastColour)
            {
                _lastColour = _wing.reserveColour;
                Color c = OzoneColours.GetReserve(_lastColour).color;
                if (_mats[0].HasProperty("_BaseColor")) _mats[0].SetColor("_BaseColor", c);
                if (_mats[0].HasProperty("_Color")) _mats[0].SetColor("_Color", c);
            }
            float open = _sim.ReserveOpen;
            float throwK = Mathf.Clamp01(_sim.ReserveTime / 0.6f);
            // Fırlatma: paket yana ve geriye uzar; açıldıkça pilotun üstüne döner ve dolar.
            float lean = Mathf.Lerp(78f, 0f, Mathf.SmoothStep(0f, 1f, open));
            // Pilot bir yana sallanırken kubbe öbür yana eğilir (ikisi ortak ağırlık merkezi çevresinde döner).
            Vector2 swing = _sim.ReserveSwing * open;
            // Kanat nesnesi yatmışsa yedek yine düşeyde dursun: ebeveynin yatışını geri al.
            Quaternion upright = Quaternion.Inverse(transform.parent.rotation) * Quaternion.Euler(0f, transform.parent.eulerAngles.y, 0f);
            transform.localRotation = upright * Quaternion.Euler(-18f * (1f - open) + 0.55f * swing.y, 0f, -lean - 0.55f * swing.x);
            float length = Mathf.Lerp(0.15f, 1f, throwK);
            float spread = Mathf.Lerp(0.10f, 1f, Mathf.SmoothStep(0f, 1f, open));
            // Dolarken kubbe bir an fazla açılıp geri gelir (nefes alma).
            spread *= 1f + 0.10f * Mathf.Sin(Mathf.Clamp01((open - 0.8f) / 0.2f) * Mathf.PI);
            transform.localScale = new Vector3(spread, length, spread);
            // Kubbenin ekseni omuzların ortasından geçer.
            Vector3 anchor = _wing != null ? 0.5f * (_wing.ReserveAnchorLocal(-1) + _wing.ReserveAnchorLocal(1)) : Vector3.zero;
            transform.localPosition = anchor - (transform.localRotation * new Vector3(0f, BridleLength * length, 0f))
                                      + (transform.localRotation * Vector3.up) * Mathf.Min(BridleLength * length, 0.9f);
            UpdateBridle();
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_mats != null) for (int i = 0; i < _mats.Length; i++) if (_mats[i] != null) Destroy(_mats[i]);
        }
    }

    /// <summary>
    /// Pilotdan ayrılan ana kanat. Yük kalkınca kumaş biçimini koruyamaz: açıklık boyunca büzülür, buruşur ve
    /// düzensiz bir top halini alır. İlk anda, alçalan pilota göre hızla yukarı kaçar (yüksüz kanat bir an
    /// uçmaya devam eder), sonra rüzgârla sürüklenip yavaşça süzülerek alçalır.
    /// </summary>
    public class ReleasedCanopy : MonoBehaviour
    {
        [System.NonSerialized] public Mesh mesh;
        float _age;
        Vector3 _spin;
        Vector3[] _base, _work;
        Vector3 _centre;
        float _seed;
        const float CrumpleSeconds = 2.8f;

        void Start()
        {
            _spin = new Vector3(Random.Range(-35f, 35f), Random.Range(-50f, 50f), Random.Range(-40f, 40f));
            _seed = Random.Range(0f, 50f);
            if (mesh != null)
            {
                _base = mesh.vertices;
                _work = new Vector3[_base.Length];
                Vector3 sum = Vector3.zero;
                for (int i = 0; i < _base.Length; i++) sum += _base[i];
                _centre = _base.Length > 0 ? sum / _base.Length : Vector3.zero;
            }
        }

        void Crumple()
        {
            if (_base == null || _base.Length == 0) return;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_age / CrumpleSeconds));
            // Açıklık (x) en çok, veter ve kalınlık daha az büzülür; üstüne buruşukluk biner.
            float sx = Mathf.Lerp(1f, 0.22f, k), sy = Mathf.Lerp(1f, 0.55f, k), sz = Mathf.Lerp(1f, 0.45f, k);
            float amp = 0.9f * k, t = _age * 1.7f + _seed;
            for (int i = 0; i < _base.Length; i++)
            {
                Vector3 d = _base[i] - _centre;
                float nx = Mathf.PerlinNoise(d.x * 0.9f + _seed, d.z * 1.3f + t) - 0.5f;
                float ny = Mathf.PerlinNoise(d.z * 1.1f + _seed + 17f, d.x * 0.7f + t * 0.8f) - 0.5f;
                float nz = Mathf.PerlinNoise(d.x * 1.4f + 31f, d.y * 2.0f + _seed + t * 1.1f) - 0.5f;
                // Uçlar ortaya doğru katlanıp aşağı sarkar.
                float fold = k * 0.10f * d.x * d.x;
                _work[i] = _centre + new Vector3(d.x * sx + nx * amp * 2f, d.y * sy - fold * 0.25f + ny * amp * 2f, d.z * sz + nz * amp * 2f);
            }
            mesh.vertices = _work;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age < CrumpleSeconds + 0.2f) Crumple();
            AirSample air = AirModel.Sample(transform.position);
            // İlk saniyelerde yukarı kaçar; buruşup taşıma gücünü yitirdikçe yavaşça alçalmaya başlar.
            float rise = Mathf.Lerp(4.5f, -1.4f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_age / 5f)));
            Vector3 v = air.wind * 1.1f + Vector3.up * (air.lift + rise);
            float ground = SimEnvironment.Height(transform.position.x, transform.position.z) + 1.5f;
            if (transform.position.y > ground)
            {
                transform.position += v * dt;
                transform.Rotate(_spin * Mathf.Clamp01(_age / 1.5f) * dt, Space.Self);
            }
            if (_age > 90f) Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }
    }
}
