Shader "PVE/Boss Flame"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend SrcAlpha One
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float y = saturate(i.uv.y);
                float sway = sin(y * 11 - _Time.y * 9) * 0.10 * y;
                float x = abs(i.uv.x - 0.5 + sway);
                float width = 0.34 * pow(1 - y, 0.7) + 0.015;
                float edge = 1 - smoothstep(width * 0.45, width, x);
                float alpha = edge * smoothstep(0, 0.13, y) * (1 - smoothstep(0.70, 1, y));
                half3 color = lerp(half3(1,0.75,0.12), half3(1,0.07,0.005), y);
                return half4(color * i.color.rgb, alpha * i.color.a);
            }
            ENDHLSL
        }
    }
}
