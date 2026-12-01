// Mesh particles of BattleFx: particle colour with a fixed fake light so each facet reads (low-poly, docs/art/vfx.md 1).
Shader "VampireSpawn/FxUnlit"
{
    SubShader
    {
        // After the grid overlay (Overlay.shader, Transparent+10) so hex fills do not wash the effect out.
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; };

            // Particle meshes are baked in world space, so the normal is already a world normal.
            v2f vert(appdata i)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(i.vertex);
                float light = dot(normalize(i.normal), normalize(float3(0.4, 1.0, -0.3))) * 0.5 + 0.5;
                o.color = float4(i.color.rgb * lerp(0.55, 1.15, light), i.color.a);
                return o;
            }

            float4 frag(v2f i) : SV_Target { return i.color; }
            ENDHLSL
        }
    }
}
