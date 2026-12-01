Shader "PVE/CombatVFX/ScreenEllipseVignette"
{
    Properties
    {
        [PerRendererData] _MainTex("UI Texture", 2D) = "white" {}
        [MainColor] _Tint("Edge Tint", Color) = (0.85, 0.87, 0.9, 0.18)
        _Ellipse("Ellipse Radius", Vector) = (0.48, 0.43, 0, 0)
        _Inner("Clear View", Range(0, 1.5)) = 0.72
        _Outer("Full Edge", Range(0.1, 2.0)) = 1.3
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+100"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "CanUseSpriteAtlas" = "True"
        }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float4 _Ellipse;
                half _Inner;
                half _Outer;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 centered = input.uv - 0.5;
                float2 radius = max(_Ellipse.xy, float2(0.001, 0.001));
                float ellipticalDistance = length(centered / radius);
                half vignette = smoothstep(_Inner, max(_Inner + 0.001h, _Outer), ellipticalDistance);
                half alpha = _Tint.a * input.color.a * vignette;
                return half4(_Tint.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
