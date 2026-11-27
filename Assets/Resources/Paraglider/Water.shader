// Göl ve baraj suyu: gökyüzünü yansıtan, rüzgârla kırışan yüzey. Sığ yerlerde (kıyı) dip rengi görünür,
// derinde koyu mavi-yeşile döner; güneşin yansıması parıldar. Bulut gölgesi ve ufuk pusu araziyle aynıdır.
// Derinlik tepe noktası renginin kırmızı kanalından gelir (0 = kıyı, 1 = derin).
Shader "ParaglidingSim/Water"
{
    Properties
    {
        _Deep ("Derin su", Color) = (0.04, 0.17, 0.25, 1)
        _Shallow ("Sığ su", Color) = (0.22, 0.42, 0.38, 1)
        _HazeDistance ("Pus mesafesi (m)", Float) = 24000
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Cull Off
            // Derinlik kaydırması (Offset) yoktur: sıyırma açısında uzak denizi dibin arkasına itiyor, dip denizin
            // içinden görünüyordu. Su altındaki arazi artık hiç çizilmediği için gerek de kalmadı.

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Deep;
            fixed4 _Shallow;
            float _HazeDistance;
            float4 _PgCloudOffset;
            float _PgCloudShadow;
            float _PgCloudCover;
            float4 _PgSunDir;
            float4 _PgHaze;
            float4 _PgZenith;
            float _PgSunLight;

            float hash21(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x),
                            lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), f.x), f.y);
            }
            // İki yönde akan iki ölçekli dalgacık.
            float wave(float2 p)
            {
                float t = _Time.y;
                return vnoise(p * 0.22 + float2(t * 0.35, t * 0.12)) + 0.5 * vnoise(p * 0.71 + float2(-t * 0.28, t * 0.47));
            }

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wp : TEXCOORD0;
                float depth : TEXCOORD1;
            };

            v2f vert(appdata i)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(i.vertex);
                o.wp = mul(unity_ObjectToWorld, i.vertex).xyz;
                o.depth = i.color.r;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float dist = distance(_WorldSpaceCameraPos, i.wp);
                // Uzakta dalgacıklar pikselden küçüktür: kırışıklık yumuşar (titreme olmaz).
                float amp = 0.55 * saturate(1.0 - dist / 2600.0) + 0.06;
                float2 p = i.wp.xz;
                float h0 = wave(p);
                float hx = wave(p + float2(0.7, 0.0));
                float hz = wave(p + float2(0.0, 0.7));
                float3 n = normalize(float3(-(hx - h0) * amp, 1.0, -(hz - h0) * amp));

                float3 v = normalize(_WorldSpaceCameraPos - i.wp);
                if (v.y < 0.0) v.y = -v.y;                       // su altından bakılırsa da aynı görünüm
                float3 sun = normalize(_PgSunDir.xyz + float3(0, 0.0001, 0));
                float3 r = reflect(-v, n);
                r.y = abs(r.y);

                // Gökyüzü yansıması: tepede koyu mavi, ufka doğru pus rengi.
                float3 zenith = _PgZenith.rgb;
                float3 sky = lerp(zenith, _PgHaze.rgb, pow(1.0 - saturate(r.y), 3.0));
                float fres = 0.04 + 0.96 * pow(1.0 - saturate(dot(n, v)), 5.0);

                float2 cp = (i.wp.xz + _PgCloudOffset.xz) * 0.00085;
                float cover = 0.62 * vnoise(cp) + 0.38 * vnoise(cp * 2.7 + 13.1);
                float shadow = smoothstep(0.50 - 0.34 * _PgCloudCover, 0.66 - 0.34 * _PgCloudCover, cover) * _PgCloudShadow;
                float lit = 0.45 + 0.55 * _PgSunLight * (1.0 - 0.6 * shadow);

                float3 body = lerp(_Shallow.rgb, _Deep.rgb, saturate(i.depth)) * lit;
                float3 c = lerp(body, sky * (0.80 + 0.20 * lit), saturate(fres));
                // Güneş parıltısı
                float glint = pow(saturate(dot(r, sun)), 180.0) * 2.2 * _PgSunLight * (1.0 - shadow);
                c += float3(1.0, 0.96, 0.86) * glint;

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
