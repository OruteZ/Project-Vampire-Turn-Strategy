// Hexagonal ring that spreads over a ground quad as _Progress goes 0 to 1 (docs/art/vfx.md 3 #10·#11).
Shader "VampireSpawn/GroundRing"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Fade ("Fade", Range(0, 1)) = 1
        _Progress ("Progress", Range(0, 1)) = 0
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
            float4 _Color;
            float _Fade, _Progress;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata i) { v2f o; o.pos = UnityObjectToClipPos(i.vertex); o.uv = i.uv; return o; }

            float4 frag(v2f i) : SV_Target
            {
                float2 p = abs(i.uv * 2.0 - 1.0);
                float r = max(p.x * 0.866 + p.y * 0.5, p.y);
                float t = 1.0 - (1.0 - _Progress) * (1.0 - _Progress);
                float radius = lerp(0.3, 0.92, t);
                float ring = smoothstep(0.07, 0.03, abs(r - radius));
                float fill = smoothstep(radius, radius - 0.25, r) * 0.25;
                return float4(_Color.rgb, (ring + fill) * (1.0 - 0.5 * _Progress) * _Color.a * _Fade);
            }
            ENDHLSL
        }
    }
}
