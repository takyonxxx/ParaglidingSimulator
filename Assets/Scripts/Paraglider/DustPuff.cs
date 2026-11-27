using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// Yere değme anında kalkan küçük toz bulutu: yerden dışa ve yukarı yayılan, büyüyüp solan birkaç
    /// yumuşak kütle. Bulutlarla aynı yumuşak kenarlı gölgelendiriciyi kullanır; gölgelendirici yoksa
    /// hiçbir şey çizilmez.
    /// </summary>
    public class DustPuff : MonoBehaviour
    {
        const int Count = 8;
        const float Life = 2.4f;

        static Mesh _sphere;
        Transform[] _puffs;
        Vector3[] _velocity;
        float[] _size;
        Material _mat;
        float _age, _intensity;
        bool _water;

        /// <summary>
        /// Suya çarpma: beyaz su kütleleri yukarı ve dışa fırlar, yerçekimiyle geri düşer; ardında yüzeyde
        /// yayılan köpük halkası kalır. point: su yüzeyindeki nokta; intensity: 0.3 (yumuşak) .. 1.5 (sert).
        /// </summary>
        public static void SpawnSplash(Vector3 point, float intensity)
        {
            Shader soft = Resources.Load<Shader>("Paraglider/SoftCloud");
            if (soft == null) soft = Shader.Find("ParaglidingSim/SoftCloud");
            if (soft == null || !soft.isSupported) return;
            GameObject go = new GameObject("WaterSplash");
            go.transform.position = point;
            DustPuff d = go.AddComponent<DustPuff>();
            d._intensity = Mathf.Clamp(intensity, 0.3f, 1.5f);
            d._water = true;
            d.Build(soft);
        }

        /// <summary>point: yerdeki nokta; intensity: 0.2 (yumuşak iniş) .. 1 (sert iniş).</summary>
        public static void Spawn(Vector3 point, float intensity)
        {
            Shader soft = Resources.Load<Shader>("Paraglider/SoftCloud");
            if (soft == null) soft = Shader.Find("ParaglidingSim/SoftCloud");
            if (soft == null || !soft.isSupported) return;
            GameObject go = new GameObject("DustPuff");
            go.transform.position = point;
            DustPuff d = go.AddComponent<DustPuff>();
            d._intensity = Mathf.Clamp(intensity, 0.15f, 1.5f);
            d.Build(soft);
        }

        static Mesh Sphere()
        {
            if (_sphere != null) return _sphere;
            const int lat = 6, lon = 10;
            Vector3[] v = new Vector3[(lat + 1) * lon];
            int[] t = new int[lat * lon * 6];
            for (int i = 0; i <= lat; i++)
            {
                float a = Mathf.PI * i / lat;
                for (int j = 0; j < lon; j++)
                {
                    float b = 2f * Mathf.PI * j / lon;
                    v[i * lon + j] = new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b));
                }
            }
            int k = 0;
            for (int i = 0; i < lat; i++)
            {
                for (int j = 0; j < lon; j++)
                {
                    int j1 = (j + 1) % lon;
                    int p0 = i * lon + j, p1 = i * lon + j1, q0 = p0 + lon, q1 = p1 + lon;
                    t[k++] = p0; t[k++] = p1; t[k++] = q1;
                    t[k++] = p0; t[k++] = q1; t[k++] = q0;
                }
            }
            _sphere = new Mesh();
            _sphere.name = "DustSphere";
            _sphere.vertices = v;
            _sphere.triangles = t;
            _sphere.RecalculateNormals();
            _sphere.RecalculateBounds();
            return _sphere;
        }

        void Build(Shader soft)
        {
            _mat = new Material(soft);
            if (_water)
            {
                // Köpük: beyaz, gölgesi açık mavi-yeşil.
                _mat.SetColor("_Color", new Color(0.97f, 0.99f, 1.00f, 1f));
                _mat.SetColor("_Shade", new Color(0.62f, 0.80f, 0.86f, 1f));
            }
            else
            {
                // Arazinin toprak rengine yakın açık kahverengi toz.
                _mat.SetColor("_Color", new Color(0.80f, 0.71f, 0.55f, 1f));
                _mat.SetColor("_Shade", new Color(0.56f, 0.48f, 0.37f, 1f));
            }
            _mat.SetFloat("_Softness", 1.6f);
            _mat.SetFloat("_Opacity", 0.6f);
            _mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 8;
            _puffs = new Transform[Count];
            _velocity = new Vector3[Count];
            _size = new float[Count];
            Mesh mesh = Sphere();
            for (int i = 0; i < Count; i++)
            {
                GameObject p = new GameObject("Puff");
                p.transform.SetParent(transform, false);
                p.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = p.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                float a = 2f * Mathf.PI * (i + Random.value * 0.6f) / Count;
                float speed = Random.Range(0.8f, 2.4f) * _intensity;
                _velocity[i] = new Vector3(Mathf.Cos(a) * speed, Random.Range(0.4f, 1.3f) * _intensity, Mathf.Sin(a) * speed);
                _size[i] = Random.Range(0.9f, 1.8f) * (0.5f + 0.7f * _intensity);
                if (_water)
                {
                    // Yarısı yukarı fırlayan su sütunu, yarısı yüzeyde dışa yayılan köpük halkası.
                    bool column = i % 2 == 0;
                    float up = column ? Random.Range(3.5f, 6.5f) : Random.Range(0.6f, 1.4f);
                    float outward = column ? Random.Range(0.4f, 1.2f) : Random.Range(2.2f, 3.6f);
                    _velocity[i] = new Vector3(Mathf.Cos(a) * outward, up, Mathf.Sin(a) * outward) * (0.6f + 0.6f * _intensity);
                    _size[i] = (column ? Random.Range(0.7f, 1.2f) : Random.Range(1.2f, 2.0f)) * (0.6f + 0.6f * _intensity);
                }
                p.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.3f, 0.15f, Mathf.Sin(a) * 0.3f);
                p.transform.localScale = Vector3.one * 0.2f;
                _puffs[i] = p.transform;
            }
        }

        void Update()
        {
            if (_puffs == null) return;
            float dt = Time.deltaTime;
            _age += dt;
            float k = Mathf.Clamp01(_age / Life);
            // Toz rüzgârla sürüklenir, yayıldıkça yavaşlar.
            Vector3 wind = AirModel.Sample(transform.position + Vector3.up * 2f).wind * 0.5f;
            for (int i = 0; i < _puffs.Length; i++)
            {
                if (_water)
                {
                    // Su havada asılı kalmaz: yerçekimiyle geri düşer, yüzeye değince yayılıp durur.
                    _velocity[i].y -= 9.81f * dt;
                    Vector3 lp = _puffs[i].localPosition + _velocity[i] * dt;
                    if (lp.y < 0.1f)
                    {
                        lp.y = 0.1f;
                        _velocity[i].y = 0f;
                        _velocity[i].x *= Mathf.Exp(-dt / 0.6f);
                        _velocity[i].z *= Mathf.Exp(-dt / 0.6f);
                    }
                    _puffs[i].localPosition = lp;
                    float ws = _size[i] * Mathf.Lerp(0.35f, 1f, 1f - (1f - k) * (1f - k));
                    // Yüzeye yayılan köpük yassıdır.
                    _puffs[i].localScale = new Vector3(ws, ws * (lp.y <= 0.11f ? 0.22f : 0.9f), ws);
                    continue;
                }
                _velocity[i] = Vector3.Lerp(_velocity[i], new Vector3(wind.x, 0.25f, wind.z), 1f - Mathf.Exp(-dt / 0.9f));
                _puffs[i].localPosition += _velocity[i] * dt;
                float s = _size[i] * Mathf.Lerp(0.25f, 1f, 1f - (1f - k) * (1f - k));
                _puffs[i].localScale = new Vector3(s, s * 0.75f, s);
            }
            _mat.SetFloat("_Opacity", (_water ? 0.85f : 0.6f) * Mathf.Clamp01(_intensity + 0.3f) * (1f - k) * (1f - k));
            if (_age >= Life) Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }
    }
}
