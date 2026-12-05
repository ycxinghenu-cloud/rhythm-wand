Shader "RhythmWand/CarvedWood"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 normalWS:TEXCOORD0; float3 positionWS:TEXCOORD1; float2 uv:TEXCOORD2; half4 color:COLOR; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS=TransformObjectToHClip(v.positionOS.xyz);
                o.positionWS=TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS=TransformObjectToWorldNormal(v.normalOS);
                o.uv=v.uv; o.color=v.color;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float3 n=normalize(i.normalWS), view=GetWorldSpaceNormalizeViewDir(i.positionWS);
                Light mainLight=GetMainLight();
                float a=i.uv.x*6.2831853, y=i.uv.y;
                // Fine longitudinal grain is periodic around the shaft: no texture seam.
                float wave=sin(a*11+sin(y*17+a*3)*1.25)+.4*sin(a*23-y*21);
                float pores=pow(saturate(sin(a*43+sin(y*32)*2)),16)*.07;
                float grain=.9+.10*wave-pores;
                float diffuse=saturate(dot(n,mainLight.direction));
                float sheen=pow(saturate(dot(n,normalize(view+mainLight.direction))),32)*.09;
                float rim=pow(1-saturate(dot(n,view)),3)*.10;
                // Soft fill keeps a small dark-wood model readable against the game background.
                float3 wood=i.color.rgb*grain*(.63+diffuse*.62*mainLight.color);
                return half4(wood+(sheen+rim)*float3(.60,.36,.15),1);
            }
            ENDHLSL
        }
    }
}
