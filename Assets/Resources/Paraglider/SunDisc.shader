// Güneş: sarı, dolu bir disk ve çevresinde yumuşakça sönen sıcak bir hale. Kameraya dönük bir dörtgene
// çizilir; gökyüzünün üstüne, bulutların altına işlenir (bulutlar ve arazi güneşi örter).
Shader "ParaglidingSim/SunDisc"
{
    Properties
    {
        _Color ("Disk rengi", Color) = (1, 0.86, 0.40, 1)
        _Glow ("Hale rengi", Color) = (1, 0.80, 0.45, 1)
        _Power ("Parlaklık", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-50" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing        // VR: tek geçişte iki göz (stereo instancing / multiview)
            #include "UnityCG.cginc"

            fixed4 _Color;
            fixed4 _Glow;
            float _Power;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_base i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.uv = i.texcoord.xy * 2.0 - 1.0;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float r = length(i.uv);
                // Disk: dörtgenin yarıçapının %13'ü, kenarı yumuşak.
                float core = 1.0 - smoothstep(0.105, 0.135, r);
                // Hale: diske yakın parlak, dışa doğru hızla sönen iki katman.
                float halo = pow(saturate(1.0 - r), 3.0) * 0.55 + pow(saturate(1.0 - r / 0.36), 2.0) * 0.55;
                float3 c = _Color.rgb * core * _Power + _Glow.rgb * halo * (1.0 - core) * _Power;
                // Ön-çarpılmış karışım: disk gökyüzünün yerini alır, hale üstüne eklenir.
                return fixed4(c, core * saturate(_Power));
            }
            ENDCG
        }
    }
    FallBack Off
}
