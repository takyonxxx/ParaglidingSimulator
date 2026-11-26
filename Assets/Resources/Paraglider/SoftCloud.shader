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
            #include "UnityCG.cginc"

            fixed4 _Color;
            fixed4 _Shade;
            float _Softness;
            float _Opacity;
            float4 _PgSunDir;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 n : TEXCOORD0;
                float3 v : TEXCOORD1;
            };

            v2f vert(appdata_base i)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(i.vertex);
                float3 wp = mul(unity_ObjectToWorld, i.vertex).xyz;
                o.n = UnityObjectToWorldNormal(i.normal);
                o.v = _WorldSpaceCameraPos - wp;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 v = normalize(i.v);
                float ndv = saturate(dot(n, v));
                float a = pow(ndv, _Softness) * _Opacity;
                float3 sun = normalize(_PgSunDir.xyz + float3(0, 0.0001, 0));
                float lit = saturate(dot(n, sun) * 0.5 + 0.5);
                float up = saturate(n.y * 0.5 + 0.5);
                fixed3 c = lerp(_Shade.rgb, _Color.rgb, saturate(lit * 0.70 + up * 0.40));
                return fixed4(c, a);
            }
            ENDCG
        }
    }
    FallBack Off
}
