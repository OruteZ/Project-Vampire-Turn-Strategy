// Blood stream on a quad stretched from the drained unit (uv.x 0) to the vampire (uv.x 1), docs/art/vfx.md 4.
Shader "VampireSpawn/DrainStream"
{
    Properties
    {
        _Fade ("Fade", Range(0, 1)) = 1
        _Length ("Length", Float) = 3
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
            #include "UnityCG.cginc"
            #include "VfxNoise.hlsl"
            float _Fade, _Length;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata i) { v2f o; o.pos = UnityObjectToClipPos(i.vertex); o.uv = i.uv; return o; }

            float4 frag(v2f i) : SV_Target
            {
                float x = i.uv.x, y = abs(i.uv.y - 0.5) * 2.0;
                float n = fbm2(float2(x * _Length * 2.5 - _Time.y * 6.0, i.uv.y * 3.0));
                // Thick where it leaves the body, thin where it reaches the vampire; the ends taper to nothing.
                float width = lerp(0.9, 0.35, x) * (0.55 + 0.6 * n) * smoothstep(0.0, 0.08, x) * smoothstep(1.0, 0.85, x);
                float alpha = smoothstep(width, width - 0.08, y);
                float heat = (1.0 - y / max(width, 0.001)) * 0.7 + n * 0.5;
                return float4(GammaToLinearSpace(BloodBands(heat)), alpha * _Fade);
            }
            ENDHLSL
        }
    }
}
