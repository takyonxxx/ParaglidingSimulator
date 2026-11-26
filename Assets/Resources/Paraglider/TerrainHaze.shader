// Arazi ve yer nesneleri: doku x güneş ışığı, uzaklaştıkça ufuk pusunun rengine solar (hava perspektifi).
// Güneş yönü, ışık şiddeti ve pus rengi betikten gelir (_PgSunDir, _PgSunLight, _PgHaze).
Shader "ParaglidingSim/TerrainHaze"
{
    Properties
    {
        _MainTex ("Doku", 2D) = "white" {}
        _Color ("Renk", Color) = (1, 1, 1, 1)
        _HazeDistance ("Pus mesafesi (m)", Float) = 16000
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
                float3 light = float3(0.50, 0.54, 0.62) + float3(1.00, 0.96, 0.88) * (0.72 * ndl * _PgSunLight);
                float3 c = albedo * light;
                float dist = distance(_WorldSpaceCameraPos, i.wp);
                float haze = 1.0 - exp(-dist / max(_HazeDistance, 1.0));
                c = lerp(c, _PgHaze.rgb, saturate(haze * 0.80));
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
