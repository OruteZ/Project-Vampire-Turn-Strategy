"""Paints the full-moon texture for the battle moon gauge (docs/art/ui-style.md 7).
Usage: py tools/art/moon.py <out.png> [size]
Features are laid out on the sphere so they foreshorten toward the limb; maria sit roughly where the near side's do."""
import sys
import numpy as np
from PIL import Image

rng = np.random.default_rng(7)
out = sys.argv[1]
N = int(sys.argv[2]) if len(sys.argv) > 2 else 512
SS = 2  # supersample for a clean rim
M = N * SS

ys, xs = np.mgrid[0:M, 0:M]
u = (xs + 0.5) / M * 2 - 1
v = 1 - (ys + 0.5) / M * 2
r2 = u * u + v * v
inside = r2 <= 1
z = np.sqrt(np.clip(1 - r2, 0, 1))
P = np.stack([u, v, z], -1)  # point on the visible hemisphere, viewer on +z


def lattice_noise(p, freq, seed):
    g = np.random.default_rng(seed).random((freq + 2,) * 3)
    q = (p * 0.5 + 0.5) * freq
    i = np.floor(q).astype(int)
    f = q - i
    f = f * f * (3 - 2 * f)
    i = np.clip(i, 0, freq)

    def at(dx, dy, dz):
        return g[i[..., 0] + dx, i[..., 1] + dy, i[..., 2] + dz]

    x00 = at(0, 0, 0) * (1 - f[..., 0]) + at(1, 0, 0) * f[..., 0]
    x10 = at(0, 1, 0) * (1 - f[..., 0]) + at(1, 1, 0) * f[..., 0]
    x01 = at(0, 0, 1) * (1 - f[..., 0]) + at(1, 0, 1) * f[..., 0]
    x11 = at(0, 1, 1) * (1 - f[..., 0]) + at(1, 1, 1) * f[..., 0]
    y0 = x00 * (1 - f[..., 1]) + x10 * f[..., 1]
    y1 = x01 * (1 - f[..., 1]) + x11 * f[..., 1]
    return y0 * (1 - f[..., 2]) + y1 * f[..., 2]


def fbm(p, base, octaves, seed):
    s, a, t = 0.0, 1.0, 0.0
    for o in range(octaves):
        s = s + a * lattice_noise(p, base * 2 ** o, seed + o)
        t += a
        a *= 0.5
    return s / t


def on_sphere(x, y):
    return np.array([x, y, np.sqrt(max(0.0, 1 - x * x - y * y))])


def ang(c):
    return np.arccos(np.clip(P @ c, -1, 1))


# maria: (screen x, y, radius in radians) roughly following the near side
maria = [(-0.55, 0.05, 0.42), (-0.28, 0.45, 0.30), (0.15, 0.45, 0.19), (0.32, 0.18, 0.22), (0.72, 0.32, 0.13),
         (-0.18, -0.30, 0.20), (0.22, -0.12, 0.13), (0.48, -0.22, 0.11), (-0.62, -0.32, 0.16), (-0.05, 0.62, 0.16)]
warp = fbm(P, 4, 5, 11) - 0.5
mare = np.zeros((M, M))
for x, y, rad in maria:
    d = ang(on_sphere(x, y)) / rad + warp * 1.8
    mare = np.maximum(mare, np.clip((1.0 - d) / 0.45, 0, 1))
mare = np.clip(mare * (0.75 + 0.5 * fbm(P, 12, 3, 61)), 0, 1) ** 1.2

albedo = 0.78 + 0.14 * (fbm(P, 6, 5, 21) - 0.5) + 0.10 * (fbm(P, 48, 3, 31) - 0.5)
mare_tone = 0.40 + 0.10 * (fbm(P, 10, 4, 41) - 0.5)
albedo = albedo * (1 - mare) + mare_tone * mare

# craters: bright rim, slightly dark floor, power-law sizes
for k in range(420):
    rad = 0.006 + 0.07 * rng.random() ** 5
    c = rng.normal(size=3)
    c[2] = abs(c[2])
    c /= np.linalg.norm(c)
    d = ang(c) / rad
    rim = np.exp(-((d - 1.0) / 0.35) ** 2)
    floor = np.clip(1 - d, 0, 1) ** 0.5
    young = rng.random() < 0.3
    amp = 0.5 + rng.random()
    albedo = albedo + amp * (rim * (0.07 if young else 0.025) + floor * (0.03 if young else -0.012))

# young ray craters (Tycho, Copernicus, Kepler-like)
for x, y, rad, rays, strength in [(-0.10, -0.68, 0.035, 22, 0.20), (-0.22, 0.18, 0.03, 14, 0.12), (-0.55, 0.15, 0.02, 10, 0.08)]:
    c = on_sphere(x, y)
    d = ang(c)
    t = np.cross(np.array([0, 0, 1.0]), c)
    t = t / (np.linalg.norm(t) + 1e-9) if np.linalg.norm(t) > 1e-6 else np.array([1.0, 0, 0])
    b = np.cross(c, t)
    theta = np.arctan2(P @ b, P @ t)
    spokes = np.zeros((M, M))
    for _ in range(rays):
        a0 = rng.random() * 2 * np.pi
        w = 0.012 + 0.025 * rng.random()
        ln = 0.6 + 1.2 * rng.random()
        dth = np.angle(np.exp(1j * (theta - a0)))
        spokes = np.maximum(spokes, np.exp(-(dth / w) ** 2) * np.clip(1 - d / ln, 0, 1))
    halo = np.exp(-(d / (rad * 3)) ** 2)
    albedo = albedo + strength * (spokes * np.clip(fbm(P, 24, 3, 51) * 1.6 - 0.4, 0, 1) * 0.7 + halo * 0.6)
    albedo = albedo + 0.18 * np.exp(-((d / rad - 1) / 0.4) ** 2)

albedo = np.clip(albedo, 0, 1)
light = 0.78 + 0.22 * z ** 0.5  # mild limb darkening
lum = np.clip(albedo * light, 0, 1)
rgb = np.stack([lum * 1.00, lum * 0.98, lum * 0.93], -1)
alpha = np.clip((1 - np.sqrt(r2)) * M / 2 / 1.0 + 0.5, 0, 1)  # one-pixel antialiased rim at full res
rgb = rgb * inside[..., None]
img = np.dstack([rgb, alpha]) * 255
im = Image.fromarray(img.astype(np.uint8), "RGBA").resize((N, N), Image.LANCZOS)
im.save(out)
print(out, N)
