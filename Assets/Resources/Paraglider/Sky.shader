// Gökyüzü: tepede mavi (_PgZenith), ufka doğru pus rengine (_PgHaze) açılır; ufukta ve ufkun altında tam olarak
// pus rengidir. Arazi ve deniz de uzakta aynı renge solduğu için ufuk çizgisinde ayrı renkte bir bant kalmaz.
// Renkler betikten gelir (Atmosphere.UpdateSun): gün batımında pus ısınır, kapalı havada ikisi de grileşir.
// Güneş diski ayrı çizilir (SunDisc); burada yalnızca güneş yönünde ufka yakın hafif bir aydınlanma vardır.
Shader "ParaglidingSim/Sky"
{
    Properties
    {
        _HorizonPower ("Ufuk kuşağı (büyük = dar)", Range(1, 8)) = 3
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing        // VR: tek geçişte iki göz (stereo instancing / multiview)
            #include "UnityCG.cginc"

            float _HorizonPower;
            float4 _PgHaze;
            float4 _PgZenith;
            float4 _PgSunDir;
            float _PgSunLight;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_base i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.dir = i.vertex.xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = saturate(d.y);
                // Ufukta 0, tepede 1: ufkun birkaç derece üstü pus renginde kalır, sonra maviye döner.
                float k = 1.0 - pow(1.0 - up, _HorizonPower);
                float3 c = lerp(_PgHaze.rgb, _PgZenith.rgb, k);
                // Güneş yönünde ufka yakın gök biraz daha aydınlıktır (pus güneş ışığını öne saçar).
                float3 sun = normalize(_PgSunDir.xyz + float3(0, 0.0001, 0));
                float toward = saturate(dot(normalize(float3(d.x, 0.0, d.z) + float3(0, 0.0001, 0)), normalize(float3(sun.x, 0.0, sun.z) + float3(0.0001, 0, 0))));
                c += _PgHaze.rgb * (0.06 * toward * toward * (1.0 - k) * step(0.0, d.y) * _PgSunLight);
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
