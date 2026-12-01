// Blood vortex on a camera-facing quad (docs/art/vfx.md 4). _BAKED samples the flipbook baked from
// tools/vfx/shaders/drain_vortex.glsl, otherwise the same function runs live.
// Derived from glsl-studies vfx_stylized/04 (Copyright (c) 2026 Gökay Aydoğan, MIT) and
// Hash without Sine (Copyright (c)2014 David Hoskins, MIT). Notices: tools/vfx/THIRD_PARTY_NOTICES.md
Shader "VampireSpawn/DrainVortex"
{
    Properties
    {
        _MainTex ("Flipbook", 2D) = "white" {}
        _Fade ("Fade", Range(0, 1)) = 1
    }
    SubShader
    {
        // After the grid overlay (Overlay.shader, Transparent+10) so hex fills do not wash the effect out.
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _BAKED
            #include "UnityCG.cginc"
            #include "VfxNoise.hlsl"
            sampler2D _MainTex;
            float _Fade;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata i) { v2f o; o.pos = UnityObjectToClipPos(i.vertex); o.uv = i.uv; return o; }

            float4 vortex(float2 q, float spin)
            {
                float rn = length(q) / 1.05;
                if (rn > 2.25 || rn < 0.32) return 0;
                float a = atan2(q.y, q.x), logR = log(max(rn, 0.05));
                float arm1 = sin((a + 3.4 * logR + spin * 0.5) * 4.0) * 0.5 + 0.5;
                float arm2 = sin((a + 5.2 * logR + spin) * 7.0 + 1.4) * 0.5 + 0.5;
                float nPer = fbm2(float2(cos(a + logR * 2.2), sin(a + logR * 2.2)) * (1.8 + rn * 1.4) + float2(cos(spin), sin(spin)) * 0.35);
                float edge = 1.42 + 0.34 * arm1 + 0.18 * arm2 + 0.22 * (nPer - 0.5) - rn;
                float alpha = smoothstep(-0.02, 0.025, edge) * smoothstep(0.32, 0.42, rn);
                float heat = exp(-max(0.0, rn - 0.42) * 3.1) * 1.15 + (0.52 * arm1 + 0.30 * arm2) * smoothstep(1.65, 0.48, rn) + 0.18 * (nPer - 0.5);
                float3 col = BloodBands(heat);
                float ring = exp(-pow((rn - 0.48) / 0.12, 2.0)) * (0.65 + 0.35 * sin(a * 6.0 + logR * 12.0 + spin));
                col = lerp(col, BLOOD_RING, saturate(ring));
                return float4(col, alpha);
            }

            float4 frag(v2f i) : SV_Target
            {
                float phase = frac(_Time.y / 3.0);
            #if _BAKED
                float frame = floor(phase * 16.0);
                float2 cell = float2(fmod(frame, 4.0), 3.0 - floor(frame / 4.0));
                float4 c = tex2D(_MainTex, (cell + i.uv) / 4.0);
            #else
                float4 c = vortex((i.uv * 2.0 - 1.0) * 2.2, phase * 6.28318530718);
                c.rgb = GammaToLinearSpace(c.rgb);
            #endif
                return float4(c.rgb, c.a * _Fade);
            }
            ENDHLSL
        }
    }
}
