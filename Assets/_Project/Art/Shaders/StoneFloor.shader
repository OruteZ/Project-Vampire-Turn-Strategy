Shader "VampireSpawn/StoneFloor"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("Stone (4 x 4)", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Normal] [NoScaleOffset] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Normal strength", Range(0,1)) = 0.7
        _Smoothness("Smoothness", Range(0,1)) = 0.2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex PavingVertex
            #pragma fragment PavingFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #define _NORMALMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            Varyings PavingVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                // Four two-unit stones per repeat, including cut edges and rotated slabs.
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                input.normalOS = TransformWorldToObjectNormal(float3(0, 1, 0));
                input.tangentOS = float4(TransformWorldToObjectDir(float3(1, 0, 0)), -GetOddNegativeScale());
                Varyings output = LitPassVertex(input);
                output.uv = positionWS.xz / 8.0;
                return output;
            }

            void PavingFragment(Varyings input, out half4 color : SV_Target0)
            {
                // Narrow the grout without moving the joints or stretching the stone centres.
                float2 joint = frac(input.uv * 4.0 + 0.5) - 0.5;
                input.uv += 0.18 * joint * (1.0 - smoothstep(0.0, 0.14, abs(joint)));
                LitPassFragment(input, color);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
