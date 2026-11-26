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
            // Arazinin toprak rengine yakın açık kahverengi toz.
            _mat.SetColor("_Color", new Color(0.80f, 0.71f, 0.55f, 1f));
            _mat.SetColor("_Shade", new Color(0.56f, 0.48f, 0.37f, 1f));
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
                _velocity[i] = Vector3.Lerp(_velocity[i], new Vector3(wind.x, 0.25f, wind.z), 1f - Mathf.Exp(-dt / 0.9f));
                _puffs[i].localPosition += _velocity[i] * dt;
                float s = _size[i] * Mathf.Lerp(0.25f, 1f, 1f - (1f - k) * (1f - k));
                _puffs[i].localScale = new Vector3(s, s * 0.75f, s);
            }
            _mat.SetFloat("_Opacity", 0.6f * Mathf.Clamp01(_intensity + 0.3f) * (1f - k) * (1f - k));
            if (_age >= Life) Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }
    }
}
