// Yumuşak bulut kütlesi: her yuvarlak kütlenin kenarı bakış açısına göre saydamlaşır (kenarda sıfır,
// ortada dolu), böylece üst üste binen kütleler keskin kesitler yerine pamuk gibi yumuşak geçişler verir.
// Işık: güneşe bakan yüz parlak, alt ve gölge yüz mavimsi gri. Güneş yönü betikten (_PgSunDir) gelir.
Shader "ParaglidingSim/SoftCloud"
{
    Properties
    {
        _Color ("Aydınlık renk", Color) = (1, 1, 1, 1)
        _Shade ("Gölge renk", Color) = (0.60, 0.65, 0.74, 1)
        _Softness ("Kenar yumuşaklığı", Range(0.5, 6)) = 2.0
        _Opacity ("Yoğunluk", Range(0, 1)) = 0.9
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing        // VR: tek geçişte iki göz (stereo instancing / multiview)
            #include "UnityCG.cginc"

            fixed4 _Color;
            fixed4 _Shade;
            float _Softness;
            float _Opacity;
            float4 _PgSunDir;
            float4 _PgHaze;

            float hash21(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x),
                            lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), f.x), f.y);
            }

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 n : TEXCOORD0;
                float3 v : TEXCOORD1;
                float3 wp : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_base i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                float3 wp = mul(unity_ObjectToWorld, i.vertex).xyz;
                o.n = UnityObjectToWorldNormal(i.normal);
                o.v = _WorldSpaceCameraPos - wp;
                o.wp = wp;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float dist = length(i.v);
                float3 v = i.v / max(dist, 0.001);
                float ndv = saturate(dot(n, v));
                float edge = pow(ndv, _Softness);
                float3 sun = normalize(_PgSunDir.xyz + float3(0, 0.0001, 0));
                float lit = saturate(dot(n, sun) * 0.5 + 0.5);
                float up = saturate(n.y * 0.5 + 0.5);
                // Kütlenin içinde yumuşak ton farkları: yüzey tek renk bir plastik gibi durmasın.
                float puff = 0.6 * vnoise(i.wp.xz * 0.004 + i.wp.y * 0.003) + 0.4 * vnoise(i.wp.xz * 0.013 - i.wp.y * 0.006);
                fixed3 c = lerp(_Shade.rgb, _Color.rgb, saturate(lit * 0.70 + up * 0.40 + 0.16 * (puff - 0.5)));
                // Bulut tabanı: alta bakan yüzler bakış açısına göre değil, düzgün ve yumuşak bir örtü gibi
                // çizilir. Üst üste binen kürelerin kesik tabanları böylece köşeli lekeler yapmaz; taban koyu,
                // hafif dalgalı tek bir yüzey gibi görünür.
                float baseK = smoothstep(0.20, 0.70, -n.y);
                float a = lerp(edge, 0.50 + 0.30 * puff, baseK) * _Opacity;
                c = lerp(c, _Shade.rgb * (0.86 + 0.28 * puff), baseK);
                // Uzaktaki bulut ufuk pusuna karışır.
                float haze = 1.0 - exp(-dist / 22000.0);
                c = lerp(c, _PgHaze.rgb, saturate(haze * 0.7));
                return fixed4(c, a);
            }
            ENDCG
        }
    }
    FallBack Off
}
