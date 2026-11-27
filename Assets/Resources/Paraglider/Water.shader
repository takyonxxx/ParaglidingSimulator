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
            // Dört ölçekli, farklı yönlere akan dalga yüksekliği: uzun ölü dalga (~30 m), rüzgâr dalgası (~9 m) ve yalnızca
            // yakında görünen kırışıklıklar (~2 m ve ~0,6 m). nearK uzaklaştıkça ince ölçekleri söndürür (titreme olmaz).
            float waves(float2 p, float t, float nearK)
            {
                float h = vnoise(p * 0.035 + float2(t * 0.06, t * 0.03));
                h += 0.55 * vnoise(p * 0.11 + float2(-t * 0.11, t * 0.08));
                h += 0.35 * nearK * vnoise(p * 0.45 + float2(t * 0.32, -t * 0.21));
                h += 0.18 * nearK * nearK * vnoise(p * 1.7 + float2(-t * 0.60, t * 0.50));
                return h;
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
                float2 p = i.wp.xz;
                float t = _Time.y;
                float nearK = saturate(1.0 - dist / 3500.0);
                float midK = saturate(1.0 - dist / 14000.0);
                float h0 = waves(p, t, nearK);
                float hx = waves(p + float2(0.6, 0.0), t, nearK);
                float hz = waves(p + float2(0.0, 0.6), t, nearK);
                float amp = 0.85 * midK + 0.06;
                float3 n = normalize(float3(-(hx - h0) * amp, 0.6, -(hz - h0) * amp));

                float3 v = normalize(_WorldSpaceCameraPos - i.wp);
                if (v.y < 0.0) v.y = -v.y;                       // su altından bakılırsa da aynı görünüm
                float3 sun = normalize(_PgSunDir.xyz + float3(0, 0.0001, 0));
                float3 r = reflect(-v, n);
                r.y = abs(r.y);

                // Gökyüzü yansıması: tepede mavi, ufka doğru pus rengi. Yukarıdan bakınca su kendi rengini gösterir,
                // sıyırma açısında gökyüzünü yansıtır (Fresnel).
                float3 sky = lerp(_PgZenith.rgb, _PgHaze.rgb, pow(1.0 - saturate(r.y), 3.0));
                float fres = 0.02 + 0.98 * pow(1.0 - saturate(dot(n, v)), 5.0);

                float2 cp = (i.wp.xz + _PgCloudOffset.xz) * 0.00085;
                float cover = 0.62 * vnoise(cp) + 0.38 * vnoise(cp * 2.7 + 13.1);
                float shadow = smoothstep(0.50 - 0.34 * _PgCloudCover, 0.66 - 0.34 * _PgCloudCover, cover) * _PgCloudShadow;
                // Bulut gölgesi suyu karadaki kadar karartmaz (su ışığı içine alır): hafif bir ton farkı kalır.
                float lit = 0.62 + 0.38 * _PgSunLight * (1.0 - 0.30 * shadow);

                // Suyun rengi derinliğe göre dört basamak: kumun göründüğü çok sığ kıyı, turkuaz sığlık, orta mavi,
                // derin kobalt. Geçişler yumuşaktır ama turkuazdan maviye dönüş belirgindir (Ölüdeniz'deki gibi).
                float d = saturate(i.depth);
                float3 sand = float3(0.80, 0.87, 0.74);
                float3 body = lerp(lerp(_Shallow.rgb, sand, 0.50), _Shallow.rgb, smoothstep(0.0, 0.10, d));
                body = lerp(body, float3(0.03, 0.40, 0.70), smoothstep(0.10, 0.45, d));
                body = lerp(body, _Deep.rgb, smoothstep(0.40, 1.0, d));
                // Sığlıkta dipteki ışık oyunu (yakından) ve geniş ölçekte hafif ton farkları.
                body *= 1.0 + 0.20 * (1.0 - d) * nearK * (vnoise(p * 0.25 + float2(t * 0.15, -t * 0.11)) - 0.5);
                body *= 0.94 + 0.12 * vnoise(p * 0.0015 + 4.7);
                float3 c = lerp(body * lit, sky * (0.80 + 0.20 * lit), saturate(fres * 0.9));

                // Güneş: geniş, yumuşak bir ışık yolu ve üstünde dalgacıkların tek tek parladığı keskin ışıltılar.
                float rs = saturate(dot(r, sun));
                float path = pow(rs, 60.0) * 0.30;
                float sparkle = pow(rs, 600.0) * 5.0 * (0.35 + 0.65 * nearK);
                c += float3(1.0, 0.97, 0.88) * (path + sparkle) * _PgSunLight * (1.0 - shadow);

                // Kıyı köpüğü: suyun en sığ yerinde gelip giden ince beyaz şerit.
                float wash = 0.5 + 0.5 * sin(t * 0.9 + vnoise(p * 0.05) * 6.2831);
                float foam = smoothstep(0.050 + 0.030 * wash, 0.0, d) * smoothstep(0.30, 0.70, vnoise(p * 0.40 + float2(t * 0.20, t * 0.13)));
                c = lerp(c, float3(0.96, 0.98, 0.98) * lit, foam * 0.75 * nearK);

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
