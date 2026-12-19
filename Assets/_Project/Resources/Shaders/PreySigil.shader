// The full-moon prey's brand on the ground (docs/art/ui-style.md 8-9 2): two rings, six inward fangs and six diamonds, in hex radii.
Shader "VampireSpawn/PreySigil"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.161, 0.122, 1)
        _Hot ("Hot", Color) = (0.922, 0.89, 0.824, 1)
        _Glow ("Glow", Range(0, 1)) = 1
        _Sear ("Sear", Range(0, 1)) = 1
        _Fade ("Fade", Range(0, 1)) = 1
    }
    SubShader
    {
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
            float4 _Color, _Hot;
            float _Glow, _Sear, _Fade;
            // The quad spans this many hex radii from its centre to an edge.
            static const float Span = 0.75;
            static const float Sector = 1.0471976;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata i) { v2f o; o.pos = UnityObjectToClipPos(i.vertex); o.uv = i.uv; return o; }

            float Band(float d, float r, float half, float aa) { return smoothstep(half + aa, half - aa, abs(d - r)); }

            float4 frag(v2f i) : SV_Target
            {
                float2 p = (i.uv * 2.0 - 1.0) * Span;
                float d = length(p);
                float aa = fwidth(d) * 0.75;
                float a = atan2(p.y, p.x);
                // Sear: the outer ring is drawn once round, then fangs and diamonds come in.
                float swept = step(frac(a / 6.2831853 + 1.0), _Sear);
                float rings = Band(d, 0.70, 0.0175, aa) * swept + Band(d, 0.52, 0.01, aa) * _Sear;

                float k = round(a / Sector);
                float f = a - k * Sector;
                float2 q = d * float2(cos(f), sin(f));
                float along = saturate((q.x - 0.54) / 0.16);
                float fang = step(0.54, q.x) * step(q.x, 0.70) * smoothstep(0.045 * along + aa, 0.045 * along - aa, abs(q.y));

                float g = a - (floor(a / Sector) + 0.5) * Sector;
                float2 m = d * float2(cos(g), sin(g)) - float2(0.61, 0.0);
                float diamond = smoothstep(0.025 + aa, 0.025 - aa, abs(m.x) + abs(m.y));

                float shape = saturate(rings + (fang + diamond) * _Sear);
                float3 rgb = lerp(_Hot.rgb, _Color.rgb, _Sear) * lerp(0.7, 1.0, _Glow);
                return float4(rgb, shape * _Color.a * _Fade);
            }
            ENDHLSL
        }
    }
}
