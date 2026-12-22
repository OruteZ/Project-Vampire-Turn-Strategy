// battle-hud.md 5-1, 5-2: the candle-lit table seen through a hole shaped like a brush stroke. StageEnding.cs draws it into a RenderTexture that UI Toolkit shows,
// so the output is straight alpha. Places are screen px at 1920x1080, y down.
Shader "VampireSpawn/EndingTable"
{
    Properties
    {
        _Moon ("Moonlight", 2D) = "black" {}
        _Candle ("Candlelight", 2D) = "black" {}
    }
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _Moon, _Candle;
            float4 _Panel;  // xy: the whole screen in these px
            float4 _Window; // xy: half size of the hole, zw: shake
            float4 _Open;   // x: how far the stroke is drawn, y: 0 a stroke .. 1 the whole screen
            float4 _Flame;  // x: brightness, y: sway, z: height

            static const float2 Picture = float2(2560, 1440), Wick = float2(141, 96);

            float hash(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }

            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
            }

            // How far inside an angular flame standing on the wick; q is measured from the wick.
            float flame(float2 q, float h, float w)
            {
                float y = -q.y / h;
                q.x -= _Flame.y * y * y * h * .35;
                float side = y < .28 ? lerp(.42, 1, y / .28) : y < .62 ? lerp(1, .56, (y - .28) / .34) : lerp(.56, 0, (y - .62) / .38);
                return y < 0 || y > 1 ? -1 : side * w - abs(q.x);
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 px = float2(i.uv.x - .5, .5 - i.uv.y) * _Panel.xy + float2(960, 540);
                float zoom = _Open.y, rough = lerp(1, 2.4, zoom);
                float2 q = px - float2(960, 540) - _Window.zw;
                float u = q.x / _Window.x;
                q.y += u * 15;

                // Top and bottom: a slow swell with fine bristles on it.
                float body = _Window.y * lerp(.66, 1, pow(max(0, 1 - u * u), .45));
                float swell = (noise(float2(px.x * .009, q.y > 0 ? 3 : 9)) - .5) * 30 + (noise(float2(px.x * .045, q.y > 0 ? 5 : 7)) - .5) * 13;
                float edge = body + (swell + (noise(float2(px.x * .22, q.y > 0 ? 1 : 2)) - .5) * 7) * rough - abs(q.y);
                // Both ends: strands that stop at different lengths, and dry gaps along the grain.
                float strand = noise(float2(q.x > 0 ? 40 : 80, q.y * .075)) * .65 + noise(float2(q.x > 0 ? 11 : 23, q.y * .33)) * .35;
                float tip = _Window.x * (1 - .24 * strand) - abs(q.x);
                float front = lerp(-_Window.x, _Window.x * 1.2, _Open.x) - strand * _Window.x * .2 - q.x;
                float dry = noise(float2(px.x * .006, q.y * .21)) * .6 + noise(float2(px.x * .02, q.y * .55)) * .4;
                float gone = smoothstep(0, .05, dry - lerp(.86, .5, smoothstep(.55, .98, abs(u))));
                float d = min(edge, min(tip, front));
                float mask = smoothstep(0, 1.6, d) * (1 - gone * (1 - smoothstep(0, .35, zoom)));

                // Past the picture its outer strip runs back and forth, short enough to never repeat the candle.
                float2 at = px - float2(960, 540), over = max(0, abs(at) - Picture / 2), turn = float2(320, 160);
                at = sign(at) * (min(abs(at), Picture / 2) - (turn - abs(fmod(over, turn * 2) - turn)));
                float2 uv = float2(.5 + at.x / Picture.x, .5 - at.y / Picture.y);
                float3 c = tex2Dlod(_Moon, float4(uv, 0, 0)).rgb + tex2Dlod(_Candle, float4(uv, 0, 0)).rgb * _Flame.x;

                float2 f = px - Wick;
                float r = length(f + float2(0, 26 * _Flame.z));
                c += float3(1, .42, .12) * (exp(-r / 46) * .55 + exp(-r / 170) * .085) * _Flame.x;
                float3 fc = f.x - _Flame.y * 6 < 0 ? float3(1, .36, .06) : float3(1, .55, .13);
                fc = lerp(fc, float3(1, .90, .52), smoothstep(-.4, .4, flame(f - float2(1, -3), 44 * _Flame.z, 8.5 * _Flame.z)));
                c = lerp(c, fc * 1.05, smoothstep(-.6, .6, flame(f, 74 * _Flame.z, 15 * _Flame.z)));

                // The table lies below the board, so the hole's upper edge shades it. In display values, as is the noise that hides banding.
                float shade = lerp(.3, 1, smoothstep(-4, 40, q.y + body + swell * rough)) * lerp(.72, 1, smoothstep(0, 14, d));
                c = pow(max(c, 0), 1 / 2.2) + (hash(px) - .5) / 255;
                c = pow(max(c * lerp(shade, 1, smoothstep(.75, 1, zoom)), 0), 2.2);

                float rim = 1 - pow(1 - smoothstep(-13, 0, d) * .62, 2.2);
                float a = mask + rim * (1 - mask);
                return float4(c * mask / max(a, 1e-4), a);
            }
            ENDHLSL
        }
    }
}
