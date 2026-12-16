"""Bake the battle HUD's faceted full moon. Usage: py tools/art/moon.py <out.png> [size]"""
import math
import random
import sys

from PIL import Image, ImageDraw

size = int(sys.argv[2]) if len(sys.argv) > 2 else 512
diameter = size * 4
rng = random.Random(7)
moon = Image.new("RGBA", (diameter, diameter))
draw = ImageDraw.Draw(moon)


def face(points, value):
    tone = max(0, min(255, round(value)))
    draw.polygon([((x + 1) * diameter / 2, (y + 1) * diameter / 2) for x, y in points],
                 fill=(tone, round(tone * 0.99), round(tone * 0.96)))


# A staggered triangular mesh, shaded in flat planes. The HUD tints it ivory or blood red.
def surface(a, b, c):
    x = (a[0] + b[0] + c[0]) / 3
    y = (a[1] + b[1] + c[1]) / 3
    z = math.sqrt(max(0, 1 - x*x - y*y))
    face((a, b, c), 163 + 65*z - 13*x - 23*y + rng.uniform(-13, 13))


previous = []
for row in range(13):
    current = [(-1.4 + (col + 0.5 * (row % 2)) * 0.21 + rng.uniform(-0.046, 0.046),
                -1.14 + row * 0.19 + rng.uniform(-0.046, 0.046)) for col in range(14)]
    if previous:
        left, right = (previous, current) if row % 2 else (current, previous)
        for i in range(len(current) - 1):
            surface(left[i], right[i], left[i+1])
            surface(right[i], left[i+1], right[i+1])
    previous = current


# Project hexagonal rims onto the sphere, shortening the radial axis near the limb.
def crater(x, y, radius):
    z = math.sqrt(1 - x*x - y*y)

    def ring(scale):
        points = []
        for i in range(6):
            u, v = math.cos(i * math.pi / 3), math.sin(i * math.pi / 3)
            d = (x*u + y*v) / (1 + z)
            points.append((x + radius * scale * (u - x*d), y + radius * scale * (v - y*d)))
        return points

    rim, lip, floor = ring(1.12), ring(1), ring(0.68)
    for i, shade in enumerate((0, 1, 0.6, -0.6, -1, -0.4)):
        j = (i + 1) % 6
        face((rim[i], rim[j], lip[j], lip[i]), 211 - 36*shade)
        face((lip[i], lip[j], floor[j], floor[i]), 145 + 45*shade)
    face(floor, 132 + 14*z)


for mark in [(-0.48, -0.16, 0.285), (-0.21, -0.50, 0.16), (0.22, -0.39, 0.12),
             (0.49, -0.20, 0.18), (0.78, -0.40, 0.09), (-0.74, 0.22, 0.11),
             (-0.24, 0.22, 0.115), (0.28, 0.10, 0.085), (0.50, 0.37, 0.145),
             (-0.11, 0.66, 0.17), (-0.44, 0.62, 0.065), (0.13, -0.77, 0.065)]:
    crater(*mark)

# Match the circular mask used by BattleHud.PaintShade at every phase.
disc = Image.new("L", moon.size)
ImageDraw.Draw(disc).ellipse((0, 0, diameter - 1, diameter - 1), fill=255)
moon.putalpha(disc)
moon.resize((size, size), Image.Resampling.LANCZOS).save(sys.argv[1])
