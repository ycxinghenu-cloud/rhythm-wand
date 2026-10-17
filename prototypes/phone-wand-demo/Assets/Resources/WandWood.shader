Shader "PhoneGyro/CarvedWood"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            struct appdata { float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;fixed4 color:COLOR; };
            struct v2f { float4 vertex:SV_POSITION;float3 normal:TEXCOORD0;float3 world:TEXCOORD1;float2 uv:TEXCOORD2;fixed4 color:COLOR; };
            v2f vert(appdata v)
            {
                v2f o;o.vertex=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.uv=v.uv;o.color=v.color;return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float3 n=normalize(i.normal),view=normalize(_WorldSpaceCameraPos-i.world);
                float3 light=normalize(_WorldSpaceLightPos0.xyz);
                // Periodic around the circumference; no visible texture seam.
                float a=i.uv.x*6.2831853,y=i.uv.y;
                float wave=sin(a*11+sin(y*5+a*3)*1.7)+.45*sin(a*23-y*9);
                float grain=.88+.12*wave;
                float pores=pow(saturate(sin(a*43+sin(y*12)*2)),18)*.075;
                float diffuse=saturate(dot(n,light));
                float sheen=pow(saturate(dot(n,normalize(view+light))),36)*.12;
                float rim=pow(1-saturate(dot(n,view)),2)*.12;
                float3 wood=i.color.rgb*(grain-pores)*(.72+diffuse*.58);
                return fixed4(wood+(sheen+rim)*float3(.75,.48,.24),1);
            }
            ENDCG
        }
    }
}
