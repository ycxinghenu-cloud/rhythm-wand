Shader "RhythmWand/GameplayVFX/ShieldFresnel"
{
    Properties
    {
        [MainColor] _BaseColor("Base Color", Color) = (0.68, 0.86, 1.0, 0.26)
        _FresnelPower("Fresnel Power", Range(0.5, 8.0)) = 3.0
        _PulseSpeed("Pulse Speed", Range(0.0, 10.0)) = 2.2
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "ShieldForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirectionWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _FresnelPower;
                half _PulseSpeed;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);
                output.positionHCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.viewDirectionWS = GetWorldSpaceViewDir(positionInputs.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 normalWS = normalize(input.normalWS);
                half3 viewWS = normalize(input.viewDirectionWS);
                half fresnel = pow(1.0h - saturate(dot(normalWS, viewWS)), _FresnelPower);
                half pulse = 0.86h + sin(_Time.y * _PulseSpeed + input.positionWS.y * 4.0h) * 0.14h;
                half alpha = _BaseColor.a * (0.18h + fresnel * 0.82h) * pulse;
                half3 color = _BaseColor.rgb * (0.75h + fresnel * 1.8h);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
