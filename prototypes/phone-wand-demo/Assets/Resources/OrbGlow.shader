Shader "PhoneGyro/OrbGlow"
{
    Properties { _Color ("Color", Color) = (0.3,1,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 vertex : SV_POSITION; float3 normal : TEXCOORD0; float3 view : TEXCOORD1; };
            v2f vert(appdata v)
            {
                v2f o; o.vertex=UnityObjectToClipPos(v.vertex);
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.view=WorldSpaceViewDir(v.vertex); return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float facing=saturate(abs(dot(normalize(i.normal),normalize(i.view))));
                return fixed4(lerp(_Color.rgb*.55,lerp(_Color.rgb,float3(1,1,1),.65),pow(facing,2)),1);
            }
            ENDCG
        }
    }
}
