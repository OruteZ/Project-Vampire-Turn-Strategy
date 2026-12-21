"""결과 창의 양피지 그림 (docs/ui/battle-hud.md 5-7). py -I tools/ui/gen_paper.py Assets/_Project/UI/Report
화면 크기의 2배로 뽑는다: 종이·닳음 1280x1600(640x800), 인장 380x400(190x200). 시드 고정이라 늘 같은 그림."""
import sys
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

W, H, M = 1280, 1600, 52
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
GAMMA = np.array((1.0, 1.25, 1.75), np.float32)  # 어두워질수록 누런 갈색으로


def grid(rng, cx, cy):
    return np.asarray(Image.fromarray(rng.random((cy, cx)).astype(np.float32), 'F').resize((W, H), Image.BICUBIC))


def noise(rng, cells, octaves=3):
    out, amp, tot = np.zeros((H, W), np.float32), 1.0, 0.0
    for o in range(octaves):
        c = int(cells * 2 ** o)
        out += amp * grid(rng, max(2, c), max(2, int(c * H / W))); tot += amp; amp *= 0.5
    return out / tot


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def tint(base, s):
    return base * np.clip(s, 0, 2)[..., None] ** GAMMA


DROPS = [(40, 40, 16), (64, 58, 7), (30, 70, 5), (78, 30, 4)]
INK2 = np.array((91, 72, 54), np.float32)


def lum(rgb):
    c = rgb / 255
    return np.where(c <= .03928, c / 12.92, ((c + .055) / 1.055) ** 2.4) @ np.array((.2126, .7152, .0722), np.float32)


def legible(rgb, contrast=3.2):
    """글 칸(x 88~552, y 86~490) 뒤의 그을음만 옅게: paper.ink2 와의 명도 대비가 3 아래로 내려가지 않게."""
    zone = np.zeros((H, W), np.float32)
    zone[160:1000, 164:1116] = 1
    zone = ndi.gaussian_filter(zone, 14)
    need = contrast * (lum(INK2) + .05) - .05
    here = np.maximum(ndi.gaussian_filter(lum(np.clip(rgb, 0, 255)), 5), .02)
    gain = np.clip(need / here, 1, 3) ** (1 / 2.2)
    return rgb * (1 + (gain - 1) * zone)[..., None]


def rough(img, rng, size=2.4):
    """가장자리를 1~2px 거칠게."""
    h, w = img.shape[:2]
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    d = [ndi.gaussian_filter(rng.random((h, w)).astype(np.float32) - .5, 1.6) for _ in range(2)]
    d = [v / v.std() * size / 2 for v in d]
    return np.stack([ndi.map_coordinates(img[..., i], [y + d[0], x + d[1]], order=1, mode='constant') for i in range(img.shape[2])], -1)


def path(d):
    """SVG 경로(M L C Z, 절대 좌표)를 점으로."""
    tok = d.replace(',', ' ').split()
    pts, i, op = [], 0, ''
    while i < len(tok):
        if tok[i][0] in 'MLCZ':
            op, tok[i] = tok[i][0], tok[i][1:]
            if not tok[i]: i += 1
            if op == 'Z': break
        n = 6 if op == 'C' else 2
        v = np.array([float(t) for t in tok[i:i + n]]).reshape(-1, 2); i += n
        if op == 'C':
            t = np.linspace(0, 1, 25)[1:, None]
            pts += list((1 - t) ** 3 * pts[-1] + 3 * (1 - t) ** 2 * t * v[0] + 3 * (1 - t) * t * t * v[1] + t ** 3 * v[2])
        else:
            pts.append(v[0])
    return np.array(pts)


BLOB = 'M75 8 C98 6 118 18 132 34 C146 52 144 74 140 94 C134 118 116 136 92 142 C68 148 42 140 26 124 C10 106 6 82 10 60 C14 36 34 14 58 9 Z'


def seal(lose):
    """리본과 밀랍 인장 (5-4). 190x200 좌표를 8배로 그려 2배로 줄인다."""
    K, rng = 8, np.random.default_rng(2070 + lose)
    wax, floor, ridge, rib, shade = [tuple(bytes.fromhex(c)) for c in (('4a1a20', '2a0d11', '6e2a33', '5e1a22', '3a0f14') if lose else ('8e1f2c', '741826', 'a83040', '7a1a26', '57101a'))]
    new = lambda: Image.new('RGBA', (190 * K, 200 * K))

    def fill(im, pts, color, a=1.0, at=(0, 0)):
        lay = new()
        ImageDraw.Draw(lay).polygon([((x + at[0]) * K, (y + at[1]) * K) for x, y in pts], fill=color + (round(255 * a),))
        im.alpha_composite(lay)

    def disc(im, x, y, q, color):
        ImageDraw.Draw(im).ellipse([(x - q + 20) * K, (y - q + 7) * K, (x + q + 20) * K, (y + q + 7) * K], fill=color + (255,))

    face, at = new(), (20, 7)
    fill(face, path(BLOB), (0, 0, 0), .35, (25, 14))
    fill(face, path(BLOB), wax, 1, at)
    disc(face, 75, 75, 52.5, ridge); disc(face, 75, 75, 47.5, wax); disc(face, 75, 75, 46, floor)
    for i in range(18):
        disc(face, 75 + 41 * np.cos(i * np.pi / 9), 75 + 41 * np.sin(i * np.pi / 9), 2.7, ridge)
    for d, c in [('M75 40 C84 52 90 60 86 70 C84 76 80 78 75 80 C70 78 66 76 64 70 C60 60 66 52 75 40 Z', ridge), ('M75 54 C79 60 80 66 77 72 L73 72 C70 66 71 60 75 54 Z', floor),
                 ('M63 80 L87 80 L87 87 L63 87 Z', ridge), ('M68 87 L82 87 L79 110 L71 110 Z', ridge)]:
        fill(face, path(d), c, 1, at)
    fill(face, path('M30 52 C40 30 60 20 80 20 C60 26 44 36 36 56 Z'), (255, 255, 255), .16, at)

    out = new()
    for d, c in ([('M72 96 L98 104 L74 184 L67 170 L60 188 L54 174 L44 182 Z', rib), ('M98 104 L122 96 L148 158 L139 153 L135 166 L127 154 L120 162 Z', shade)] if lose else
                 [('M86 92 L108 100 L62 192 L54 176 L40 190 Z', rib), ('M98 96 L108 100 L62 192 L58 184 Z', shade),
                  ('M82 100 L104 92 L156 186 L142 176 L132 194 Z', rib), ('M82 100 L92 96 L140 182 L132 194 Z', shade)]):
        fill(out, path(d), c)
    if not lose:
        out.alpha_composite(face)
    else:
        for crack, turn, move in [([(0, 0), (98, 0), (84, 62), (102, 96), (88, 200), (0, 200)], 7, (-11, 5)), ([(98, 0), (190, 0), (190, 200), (88, 200), (102, 96), (84, 62)], -6, (11, -2))]:
            mask = Image.new('L', out.size)
            ImageDraw.Draw(mask).polygon([(x * K, y * K) for x, y in crack], fill=255)
            half = Image.composite(face, new(), mask).rotate(turn, Image.BICUBIC, center=(95 * K, 82 * K), translate=(move[0] * K, move[1] * K))
            out.alpha_composite(half)
    a = np.asarray(out.resize((380, 400), Image.LANCZOS), np.float32).copy()
    a[..., :3] *= a[..., 3:] / 255
    a = rough(a, rng)
    a[..., :3] /= np.maximum(a[..., 3:], 1) / 255
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA')


def make(lose):
    rng = np.random.default_rng(207 + lose)
    n = lambda c, o=3: noise(rng, c, o)
    d = np.minimum.reduce([xx - M, W - M - xx, yy - M, H - M - yy])
    d += (n(3) - .5) * 56 + (n(14, 2) - .5) * 36 + (n(60, 2) - .5) * 18 + (n(240, 1) - .5) * 9

    # 오른쪽 위 모서리가 말려 올라감: 모서리 삼각형을 지우고, 접힌 선 안쪽에 뒷면 날개
    kx, ky = W - M, M
    sd = ((kx - xx) + (yy - ky)) / np.sqrt(2)
    td = ((kx - xx) - (yy - ky)) / np.sqrt(2)
    fold = 150 + (n(20, 1) - .5) * 12
    d = np.minimum(d, sd - fold)
    g = .6 * np.clip(fold - np.abs(td) - 14, 0, None) * (.85 + .3 * n(30, 1))
    u = (sd - fold) / np.maximum(g, 1)
    flap = np.clip((fold + g - sd + 1.2) / 2.4, 0, 1) * (sd > fold - 1) * (g > 2)

    burn = char = np.zeros((H, W), np.float32)
    if lose:
        bd = np.hypot(xx / W, (H - yy) / H * 1.15) + (n(6, 4) - .5) * .22 + (n(60, 2) - .5) * .05
        d = np.minimum(d, (bd - .34) * W)
        burn, char = 1 - smooth(.34, .46, bd), 1 - smooth(.34, .355, bd)

    alpha = np.clip((d + 1.2) / 2.4, 0, 1)
    s = np.ones((H, W), np.float32)
    s *= 1 + (n(3, 5) - .5) * .26
    blot = (smooth(.44, .86, n(6, 4)) * .42 + smooth(.5, .9, n(16, 2)) * .12)[..., None]
    s *= 1 + .07 * smooth(.6, .82, n(11))
    s *= 1 + (grid(rng, 24, 520) - .5) * .04
    h = ndi.gaussian_filter(rng.random((H, W)).astype(np.float32), 1.2)
    h = (h - h.mean()) / h.std()
    s *= 1 + (h - ndi.shift(h, (2, 2), order=1)) * .016 + h * .014

    inside = ndi.gaussian_filter(alpha, 90)
    r = np.clip((1 - inside) * 2, 0, 1)
    q = r * (1.3 if lose else 1.1) + (n(7, 4) - .5) * .9 + (n(40, 2) - .5) * .18
    e = smooth(.12, .95, q)[..., None]
    rimr = np.clip((1 - ndi.gaussian_filter(alpha, 20)) * 2, 0, 1)
    rim = smooth(.55, 1.0, rimr + (n(50, 2) - .5) * .35)[..., None]
    base = np.array((210, 178, 130) if lose else (230, 199, 148), np.float32)
    rgb = tint(base, s)
    rgb = rgb * (1 - blot) + np.array((158, 104, 56), np.float32) * blot
    rgb = rgb * (1 - e * .8) + np.array((140, 86, 42), np.float32) * e * .8
    rgb = rgb * (1 - rim * .8) + np.array((84, 46, 20), np.float32) * rim * .8
    if lose:
        b, c = burn[..., None], char[..., None]
        rgb = rgb * (1 - b * .8) + np.array((64, 38, 20), np.float32) * b * .8
        rgb = rgb * (1 - c) + np.array((20, 14, 11), np.float32) * c
        rgb *= 1 - (smooth(.55, .82, n(4, 4)) * .18)[..., None]
        rgb = rgb * .9 + rgb.mean(-1, keepdims=True) * .1

    if lose:
        rgb = legible(rgb)
        drops = Image.new('L', (W * 2, H * 2))
        for x, y, q in DROPS:
            ImageDraw.Draw(drops).ellipse([4 * (290 + x - q), 4 * (520 + y - q), 4 * (290 + x + q), 4 * (520 + y + q)], fill=255)
        k = rough(np.asarray(drops.resize((W, H), Image.LANCZOS), np.float32)[..., None], rng) / 255 * .7
        rgb = rgb * (1 - k) + np.array((142, 31, 44), np.float32) * k

    cast = np.exp(-np.clip(sd - fold - g, 0, None) / 18) * (sd > fold) * (g > 2) * alpha * .55
    rgb *= 1 - cast[..., None]
    us = np.clip(u, 0, 1)
    fs = (.78 + .2 * np.sin(np.pi * us * .85)) * (1 - .4 * smooth(.08, 0, us)) * s
    frgb = tint(base * .97, fs)
    fe = smooth(.3, 1.0, us + (n(30, 2) - .5) * .4)[..., None] * .8
    frgb = frgb * (1 - fe) + np.array((110, 64, 30), np.float32) * fe
    f = flap[..., None]
    rgb = rgb * (1 - f) + frgb * f
    alpha = np.maximum(alpha, flap)

    sh = ndi.shift(ndi.gaussian_filter(alpha, 12), (14, 6), order=1)
    a = alpha + sh * .6 * (1 - alpha)
    out = np.zeros((H, W, 4), np.float32)
    out[..., :3] = rgb * (alpha / np.maximum(a, 1e-4))[..., None]
    out[..., 3] = a * 255
    paper = Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), 'RGBA')

    wear = np.zeros((H, W, 4), np.float32)
    wear[..., :3] = base * .98
    specks = (n(280, 1) > .87) * (n(16, 2) > .55)
    wear[..., 3] = specks * .45 * 255 * alpha * (1 - flap)
    return paper, Image.fromarray(wear.astype(np.uint8), 'RGBA')


if __name__ == '__main__':
    o = sys.argv[1]
    for lose, k in [(0, 'win'), (1, 'lose')]:
        for name, im in zip(('paper', 'wear', 'seal'), (*make(lose), seal(lose))):
            im.save(f'{o}/{name}-{k}.png', optimize=True)
