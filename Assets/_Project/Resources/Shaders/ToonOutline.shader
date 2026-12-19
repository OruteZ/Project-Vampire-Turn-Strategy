Shader "Hidden/VampireSpawn/ToonOutline"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "ToonOutline"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
            #include "SeeThrough.hlsl"

            // Trial #205 values, picked by eye for the battle board. Creases stay faint: at full strength every
            // cobblestone and small unit turns into a dark smudge, so silhouettes carry the line.
            static const half3 LineColor = half3(0.06, 0.04, 0.06);
            static const half SilhouetteStrength = 0.75;
            static const half CreaseStrength = 0.3;
            static const float DepthEdge = 0.03; // depth step as a fraction of the nearer depth
            static const half NormalEdge = 1.0;  // |n0 - n1|, 60 degrees

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                float2 o = max(1.0, round(_ScreenParams.y / 1080.0)) / _ScreenParams.xy;
                // One-sided Roberts cross: a one-pixel line at 1080p.
                float2 uv0 = uv, uv1 = uv + o, uv2 = uv + float2(o.x, 0), uv3 = uv + float2(0, o.y);
                float r0 = SampleSceneDepth(uv0), r1 = SampleSceneDepth(uv1), r2 = SampleSceneDepth(uv2), r3 = SampleSceneDepth(uv3);
                float e0 = LinearEyeDepth(r0, _ZBufferParams), e1 = LinearEyeDepth(r1, _ZBufferParams);
                float e2 = LinearEyeDepth(r2, _ZBufferParams), e3 = LinearEyeDepth(r3, _ZBufferParams);
                float nearEye = min(min(e0, e1), min(e2, e3));
                half depthEdge = step(DepthEdge * nearEye, max(abs(e0 - e1), abs(e2 - e3)));

                half3 n0 = SampleSceneNormals(uv0), n1 = SampleSceneNormals(uv1), n2 = SampleSceneNormals(uv2), n3 = SampleSceneNormals(uv3);
                half normalEdge = step(NormalEdge, max(length(n0 - n1), length(n2 - n3)));

                // A see-through hole dithers the wall pixel by pixel; lines there would turn it into noise.
            #if UNITY_REVERSED_Z
                float nearRaw = max(max(r0, r1), max(r2, r3));
            #else
                float nearRaw = min(min(r0, r1), min(r2, r3));
            #endif
                half edge = max(depthEdge * SilhouetteStrength, normalEdge * CreaseStrength) * (1 - step(0.001, SeeThroughHoleAt(uv, nearRaw)));

                color.rgb = lerp(color.rgb, LineColor, edge);
                return color;
            }
            ENDHLSL
        }
    }
}
