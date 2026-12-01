#version 300 es
precision highp float;
precision highp int;

// Blood vortex seen from above, transparent outside (docs/art/vfx.md 4).
// Derived from glsl-studies vfx_stylized/04_violet_void_blackhole_pull.glsl, evalVortexLayer only:
// floor, camera, crystals, ink lines and lightning removed, palette changed to blood.
// Copyright (c) 2026 Gökay Aydoğan, MIT License (https://github.com/gokayfem/glsl-studies/blob/main/LICENSE).
// hash21: Copyright (c)2014 David Hoskins, MIT License (Hash without Sine, https://www.shadertoy.com/view/4djSRW).

uniform vec2 uResolution;
uniform float uTime;
out vec4 fragColor;

const float TAU = 6.28318530718;
const vec3 COL_DARK = vec3(0.10, 0.01, 0.02);
const vec3 COL_DEEP = vec3(0.32, 0.02, 0.05);
const vec3 COL_MID  = vec3(0.62, 0.05, 0.09);
const vec3 COL_HI   = vec3(0.90, 0.22, 0.24);
const vec3 COL_RING = vec3(0.95, 0.35, 0.33);

float hash21(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

float vnoise2(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1, 0)), u.x), mix(hash21(i + vec2(0, 1)), hash21(i + vec2(1, 1)), u.x), u.y);
}

float fbm2(vec2 p) {
    float v = 0.0, a = 0.55;
    for (int i = 0; i < 3; i++) { v += a * vnoise2(p); p = p * 2.07 + vec2(13.1, 7.7); a *= 0.48; }
    return v;
}

vec4 vortex(vec2 q, float spin) {
    float rn = length(q) / 1.05;
    if (rn > 2.25 || rn < 0.32) return vec4(0.0);
    float a = atan(q.y, q.x), logR = log(max(rn, 0.05));
    float sw1 = a + 3.4 * logR + spin * 0.5;
    float arm1 = sin(sw1 * 4.0) * 0.5 + 0.5;
    float arm2 = sin((a + 5.2 * logR + spin) * 7.0 + 1.4) * 0.5 + 0.5;
    float nPer = fbm2(vec2(cos(a + logR * 2.2), sin(a + logR * 2.2)) * (1.8 + rn * 1.4) + vec2(cos(spin), sin(spin)) * 0.35);
    float edge = 1.42 + 0.34 * arm1 + 0.18 * arm2 + 0.22 * (nPer - 0.5) - rn;
    float alpha = smoothstep(-0.02, 0.025, edge) * smoothstep(0.32, 0.42, rn);
    float heat = exp(-max(0.0, rn - 0.42) * 3.1) * 1.15 + (0.52 * arm1 + 0.30 * arm2) * smoothstep(1.65, 0.48, rn) + 0.18 * (nPer - 0.5);
    vec3 col = mix(COL_DARK, COL_DEEP, smoothstep(0.24, 0.28, heat));
    col = mix(col, COL_MID, smoothstep(0.54, 0.58, heat));
    col = mix(col, COL_HI, smoothstep(0.84, 0.89, heat));
    float ring = exp(-pow((rn - 0.48) / 0.12, 2.0)) * (0.65 + 0.35 * sin(a * 6.0 + logR * 12.0 + spin));
    col = mix(col, COL_RING, clamp(ring, 0.0, 1.0));
    return vec4(col, alpha);
}

void main() {
    vec2 uv = gl_FragCoord.xy / uResolution * 2.0 - 1.0;
    fragColor = vortex(uv * 2.2, fract(uTime / 3.0) * TAU);
}
