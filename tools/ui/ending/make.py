"""결과 창 종료 연출의 종이 그림 (docs/ui/battle-hud.md 5-9). 유료 에셋이 있는 컴퓨터에서:
py tools/ui/ending/make.py Assets/Synty Assets/_Project/Resources/Ending [rod torn]
시드가 없는 고정 값이라 늘 같은 그림이다. UI 는 Linear 로 섞으므로 그림자(검은 반투명)의 알파는 눈에 보이는 진하기에 맞춰 올려 둔다(dark)."""
import glob, os, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
import synty

R, OUT = sys.argv[1:3]
WHAT = sys.argv[3:] or ['rod', 'torn']
X0, Y0, PW, PH, OS, SS = -190, -70, 1020, 1040, 1.5, 2      # 종이 왼쪽 위에서 (-190,-70) 부터 1020x1040 을 담는다
SIZE = (1532, 1560)                                         # 4의 배수여야 압축된다
PAPER = np.array([1.0, .875, .66])
dark = lambda a: 1 - (1 - a) ** 2.2


def light(alb, n, px, py):
    # StageEnding.cs 의 Hue 와 같은 식이어야 축과 종이 색이 맞는다
    d = np.stack([-166 - px, np.full_like(px, 330.), py - 26], -1); r = np.linalg.norm(d, axis=-1)
    warm = np.clip((n * d).sum(-1) / r, 0, 1) * np.clip(1.5 - r / 1500, .35, 1.2) * .335
    moon = np.clip(n @ (np.array([.46, .62, .52]) / .933), 0, 1)
    return alb * (np.array([.44, .43, .46]) + warm[..., None] * np.array([.78, .60, .40]) + moon[..., None] * np.array([.24, .28, .36]))


def paper(name, pack, model, skin, half, z_top, z_bot, k, pick, finish=lambda im: im):
    """두루마리를 보고서 크기로 늘여 그리고 그림자를 깐다. 나무 축은 굴러야 해서 StageEnding.cs 가 그린다"""
    zone, rod = .045, (12, 886)
    T, U, _ = synty.mesh(f'{R}/{pack}/Models/{model}.fbx'); t = np.asarray(Image.open(glob.glob(f'{R}/{pack}/Textures/**/{skin}.png', recursive=True)[0]).convert('RGB'), np.float32) / 255
    u = U.mean(1); th, tw = t.shape[:2]; c = t[((1 - u[:, 1]) % 1 * th).astype(int), (u[:, 0] % 1 * tw).astype(int)]
    T, U, col = pick(T, U, c); w, h = int(PW * OS * SS), int(PH * OS * SS)

    def view(p):
        x, z = p[:, 0], p[:, 2]; ax = np.abs(x); a, b, ya, yb = z_top - zone, z_bot + zone, rod[0] + zone * k, rod[1] - zone * k   # 축 둘레는 늘이지 않는다
        X = 320 + np.sign(x) * np.where(ax < half, ax / half * 306, 306 + (ax - half) * k)
        Y = np.where(z > a, rod[0] - (z - z_top) * k, np.where(z < b, rod[1] - (z - z_bot) * k, ya + (a - z) / (a - b) * (yb - ya)))
        return np.stack([(X - X0) * OS * SS, (Y - Y0) * OS * SS, p[:, 1]], -1)
    _, who, bc = synty.draw(T, view, w, h); _, n, _ = synty.shade(T, U, who, bc, t); yy, xx = np.mgrid[0:h, 0:w]
    rgb = light(col[np.maximum(who, 0)], n, xx / (OS * SS) + X0, yy / (OS * SS) + Y0)
    im = finish(Image.fromarray((np.clip(np.dstack([rgb, who >= 0]), 0, 1) * 255).astype(np.uint8), 'RGBA').resize(SIZE, Image.LANCZOS))
    s = Image.new('L', SIZE); s.paste(im.getchannel('A').filter(ImageFilter.GaussianBlur(13)), (15, 21))
    s = dark(np.asarray(s, np.float64) / 255 * .62); q = np.asarray(im, np.float64) / 255; p = q[..., 3]; a = p + s * (1 - p)
    lin = (q[..., :3] ** 2.2 * p[..., None] + (np.array([8, 9, 20]) / 255) ** 2.2 * (s * (1 - p))[..., None]) / np.maximum(a, 1e-4)[..., None]
    Image.fromarray((np.dstack([lin ** (1 / 2.2), a]) * 255 + .5).astype(np.uint8), 'RGBA').save(f'{OUT}/{name}.png', optimize=True)


def rod():
    def pick(T, U, c):
        g = c.max(1); keep = g > .5
        return T[keep], U[keep], (PAPER * (g / g[keep].max())[:, None])[keep]
    paper('rod', 'PolygonFantasyKingdom', 'SM_Item_Parchment_04', 'PolygonFantasyKingdom_01_A', .188, 0., -.40, 720, pick)


def torn():
    def pick(T, U, c):
        # 새겨진 글·문양·끈과 위의 말린 부분을 빼고 그만큼 종이를 올린다. 아래는 그 앞에서 타 없어진다
        z = T[..., 2]; keep = (c.max(1) >= .34) & ~((c[:, 1] > c[:, 0] + .03) & (c[:, 1] > .3)) & (z.min(1) > -.264) & (z.max(1) < .272)
        T = T[keep].copy(); T[..., 2] = np.where(T[..., 2] > .23, .275, T[..., 2])
        return T, U[keep], np.tile(PAPER, (len(T), 1))

    def finish(im):
        m = Image.new('RGBA', SIZE, (255, 255, 255, 0)); m.putalpha(im.getchannel('A')); m.resize((512, 520), Image.BOX).save(f'{OUT}/torn-mask.png', optimize=True)   # 종이 모양만: 불씨를 이 안에만 그린다
        return stain(im)
    paper('torn', 'PolygonDarkFortress', 'SM_Prop_Scroll_Open_01', 'PolygonDarkFortress_Texture_01_A', .193, .30, -.30, 800, pick, finish)


def stain(im):
    """종이 오른쪽 가장자리의 마른 핏자국 (5-5 2). 종이 모양대로 잘리고 종이색이 비친다"""
    X, Y, W, H, Z = 470, 82, 260, 220, 6                                         # 종이에서의 자리와 크기
    sin, cos, lerp = np.sin, np.cos, lambda a, b, k: a + (b - a) * k
    rnd = lambda i, s: (lambda v: v - np.floor(v))(sin(i * 127.1 + s * 311.7) * 43758.5453)
    red = lambda k: tuple(int(a + (b - a) * k) for a, b in ((78, 138), (12, 27), (17, 32)))
    polys = []
    for h, (x, y, Q, way, lean) in enumerate([(130, 104, 33, 2.4, .12), (84, 158, 7, 0, 0), (58, 76, 5, 0, 0)]):   # 가운데, 반지름, 튄 쪽, 쏠림
        big = Q > 25; side = lambda a: max(0., cos(a - way)) ** 2 * lean; at = lambda a, f, g=1.05: (x + cos(a) * Q * f * g, y + sin(a) * Q * f * g * .86)
        N = 24 if big else 9; rim = [(i / N * 6.283, .86 + .07 * sin(i / N * 12.566 + h * 2 + 1) + .10 * sin(i / N * 18.849 + h * 1.7) + .09 * sin(i / N * 43.981 + h) + .20 * (rnd(i, h + 50) - .5) + .34 * side(i / N * 6.283)) for i in range(N)]
        for i in range(int(np.ceil(Q * .42)) if big else 4):                     # 튀어 나간 방울
            a = way + (rnd(i, h + 56) - .5) * 2 * lerp(3.14, 1., rnd(i, h + 57) * lean); far = 1.25 + 1.1 * rnd(i, h + 58) + 2.6 * rnd(i, h + 59) ** 2 * side(a)
            bx, by = at(a, far, 1.); z = max(1.6, Q * (.018 + .05 * rnd(i, h + 61) ** 2) * (1.15 - far * .12)) + (0 if big else 1); n = i + h * 90
            q = [(cos(j / 7 * 6.283) * z * (1.1 + 1.1 * rnd(i, h + 62)) * (1.25 if j == 0 else 1), sin(j / 7 * 6.283) * z * (.85 + .3 * rnd(n, j + 60))) for j in range(7)]
            polys.append((red(.40 + .16 * rnd(n, 70)), [(bx + cos(a) * u - sin(a) * v, by + (sin(a) * u + cos(a) * v) * .88) for u, v in q]))
        F = round(8 + Q / 10) if big else 0
        for i in range(F):                                                       # 튄 줄기와 끝의 방울
            v = (i + .15 + .7 * rnd(i, h + 51)) / F * 2 - 1; a = way + np.sign(v) * abs(v) ** (1 + .45 * lean) * 3.14; L = 1.02 + .30 * rnd(i, h + 53) + (.45 + 1.5 * rnd(i, h + 54)) * side(a); w = .05 + .055 * rnd(i, h + 55)
            o = lambda f, q: (at(a, f)[0] - sin(a) * q * Q * 1.05, at(a, f)[1] + cos(a) * q * Q * 1.05 * .86)
            edge = [(.6, 2.4), (.95, .9), (lerp(1, L, .6), .3), (L - w * .5, .45), (L + w * .1, .62), (L + w * .8, .3)]
            polys.append((red(.42 + .08 * rnd(i, h + 63)), [o(f, -w * q) for f, q in edge] + [o(f, w * q) for f, q in edge[::-1]]))
        body, mid = [at(a, f) for a, f in rim], [at(a, f * (.72 + .06 * rnd(i, h + 64))) for i, (a, f) in enumerate(rim)]
        deep, O = [at(a + .1, f * (.36 + .14 * rnd(i, h + 65))) for i, (a, f) in enumerate(rim)], (x + Q * .05, y - Q * .03)
        for i in range(N):                                                       # 고인 곳: 가운데로 갈수록 진하다
            j = (i + 1) % N
            polys += [(red(.42 + .08 * rnd(i, h + 66)), [body[i], body[j], mid[j], mid[i]]), (red(.30 + .07 * rnd(i, h + 67)), [mid[i], mid[j], deep[j]]),
                      (red(.28 + .07 * rnd(i, h + 68)), [mid[i], deep[j], deep[i]]), (red(.14 + .06 * rnd(i, h + 69)), [deep[i], deep[j], O])]
    flat, mask = Image.new('RGB', (W * Z, H * Z), red(.42)), Image.new('L', (W * Z, H * Z))
    for c, q in polys:
        q = [(u * Z, v * Z) for u, v in q]
        ImageDraw.Draw(flat).polygon(q, fill=c, outline=c, width=round(.8 * Z)); ImageDraw.Draw(mask).polygon(q, fill=255, outline=255, width=round(.4 * Z))
    k = SIZE[0] / PW; size, at = (round(W * k), round(H * k)), (round((X - X0) * k), round((Y - Y0) * k))
    dry = Image.blend(flat.resize(size, Image.BOX), Image.new('RGB', size, (70, 30, 20)), .5)      # 마른 피는 갈색이 돈다
    out = im.convert('RGB'); out.paste(dry, at, mask.resize(size, Image.BOX).point(lambda v: v * .8)); out.putalpha(im.getchannel('A')); return out


for name in WHAT: globals()[name]()
