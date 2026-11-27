// Arazi ve yer nesneleri: doku x güneş ışığı, uzaklaştıkça ufuk pusunun rengine solar (hava perspektifi).
// Güneş yönü, ışık şiddeti ve pus rengi betikten gelir (_PgSunDir, _PgSunLight, _PgHaze).
Shader "ParaglidingSim/TerrainHaze"
{
    Properties
    {
        _MainTex ("Doku", 2D) = "white" {}
        _Color ("Renk", Color) = (1, 1, 1, 1)
        _HazeDistance ("Pus mesafesi (m)", Float) = 24000
        _Detail ("Yakın ayrıntı (0-1)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            float _HazeDistance;
            float _Detail;
            float4 _PgCloudOffset;
            float _PgCloudShadow;
            float _PgCloudCover;

            // Arazi dokusu yakından bulanık kalır (pikseli ~12 m); yakında bu gürültü ot ve toprak
            // dokusu izlenimi verir.
            float hash21(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x),
                            lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), f.x), f.y);
            }
            float4 _PgSunDir;
            float4 _PgHaze;
            float _PgSunLight;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 n : TEXCOORD1;
                float3 wp : TEXCOORD2;
            };

            v2f vert(appdata_base i)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(i.vertex);
                o.uv = TRANSFORM_TEX(i.texcoord, _MainTex);
                o.n = UnityObjectToWorldNormal(i.normal);
                o.wp = mul(unity_ObjectToWorld, i.vertex).xyz;
                return o;
            }

            fixed4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                float3 n = normalize(i.n) * (facing > 0 ? 1.0 : -1.0);
                float3 sun = normalize(_PgSunDir.xyz + float3(0, 0.0001, 0));
                float ndl = saturate(dot(n, sun));
                fixed3 albedo = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                // Gölgede kalan yüz gökyüzünden mavimsi ışık alır.
                // Bulut gölgeleri: rüzgârla kayan büyük, yumuşak kenarlı gölge lekeleri güneş ışığını keser.
                float2 cp = (i.wp.xz + _PgCloudOffset.xz) * 0.00085;
                float cover = 0.62 * vnoise(cp) + 0.38 * vnoise(cp * 2.7 + 13.1);
                float shadow = smoothstep(0.50 - 0.34 * _PgCloudCover, 0.66 - 0.34 * _PgCloudCover, cover) * _PgCloudShadow;
                float3 light = float3(0.50, 0.54, 0.62) + float3(1.00, 0.96, 0.88) * (0.72 * ndl * _PgSunLight * (1.0 - 0.62 * shadow));
                float dist = distance(_WorldSpaceCameraPos, i.wp);
                if (_Detail > 0.001)
                {
                    float d = 0.45 * vnoise(i.wp.xz * 0.11) + 0.33 * vnoise(i.wp.xz * 0.70) + 0.22 * vnoise(i.wp.xz * 3.3);
                    float nearK = saturate(1.0 - dist / 4200.0) * _Detail;
                    albedo *= lerp(1.0, 0.72 + 0.56 * d, nearK);
                    // İnce ayrıntı yalnızca çok yakında: ot lekeleri.
                    float fine = vnoise(i.wp.xz * 9.0);
                    albedo *= lerp(1.0, 0.88 + 0.24 * fine, saturate(1.0 - dist / 600.0) * _Detail);
                }
                float3 c = albedo * light;
                // Hava perspektifi: yakında hafif; 14 km'den sonra hızla artar ve 40 km'de tamamen pus rengine
                // (gökyüzünün ufuk rengine) varır. Böylece uzak kara / deniz ufukta ayrı renkte bir bant bırakmaz.
                float haze = 0.62 * (1.0 - exp(-dist / max(_HazeDistance, 1.0)));
                haze = lerp(haze, 1.0, smoothstep(14000.0, 40000.0, dist));
                c = lerp(c, _PgHaze.rgb, saturate(haze));
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
