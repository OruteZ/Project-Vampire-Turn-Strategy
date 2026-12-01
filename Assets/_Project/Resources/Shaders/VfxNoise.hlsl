// Shared by the VFX shaders (docs/art/vfx.md). Noise from glsl-studies (Copyright (c) 2026 Gökay Aydoğan, MIT),
// hash21 is Hash without Sine (Copyright (c)2014 David Hoskins, MIT). Notices: tools/vfx/THIRD_PARTY_NOTICES.md
#ifndef VFX_NOISE_INCLUDED
#define VFX_NOISE_INCLUDED

// Blood palette in sRGB (vfx.md 1 색 약속), same values as tools/vfx/shaders/drain_vortex.glsl.
#define BLOOD_DARK float3(0.10, 0.01, 0.02)
#define BLOOD_DEEP float3(0.32, 0.02, 0.05)
#define BLOOD_MID  float3(0.62, 0.05, 0.09)
#define BLOOD_HI   float3(0.90, 0.22, 0.24)
#define BLOOD_RING float3(0.95, 0.35, 0.33)

float hash21(float2 p)
{
    float3 p3 = frac(p.xyx * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float vnoise2(float2 p)
{
    float2 i = floor(p), f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), u.x), lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), u.x), u.y);
}

float fbm2(float2 p)
{
    float v = 0.0, a = 0.55;
    for (int i = 0; i < 3; i++) { v += a * vnoise2(p); p = p * 2.07 + float2(13.1, 7.7); a *= 0.48; }
    return v;
}

// Flat colour bands rather than a smooth ramp, to sit with the low-poly look.
float3 BloodBands(float heat)
{
    float3 col = lerp(BLOOD_DARK, BLOOD_DEEP, smoothstep(0.24, 0.28, heat));
    col = lerp(col, BLOOD_MID, smoothstep(0.54, 0.58, heat));
    return lerp(col, BLOOD_HI, smoothstep(0.84, 0.89, heat));
}
#endif
