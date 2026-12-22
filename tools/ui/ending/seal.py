"""승리 보고서의 리본과 밀랍 인장 (docs/ui/battle-hud.md 5-6). py -I tools/ui/ending/seal.py Assets/_Project/UI/Report
화면 크기의 2배(380x400)로 뽑는다. 시드 고정이라 늘 같은 그림."""
import sys
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi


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


def seal():
    """190x200 좌표를 8배로 그려 2배로 줄인다."""
    K, rng = 8, np.random.default_rng(2070)
    wax, floor, ridge, rib, shade = [tuple(bytes.fromhex(c)) for c in ('8e1f2c', '741826', 'a83040', '7a1a26', '57101a')]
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
    for d, c in [('M86 92 L108 100 L62 192 L54 176 L40 190 Z', rib), ('M98 96 L108 100 L62 192 L58 184 Z', shade),
                 ('M82 100 L104 92 L156 186 L142 176 L132 194 Z', rib), ('M82 100 L92 96 L140 182 L132 194 Z', shade)]:
        fill(out, path(d), c)
    out.alpha_composite(face)
    a = np.asarray(out.resize((380, 400), Image.LANCZOS), np.float32).copy()
    a[..., :3] *= a[..., 3:] / 255
    a = rough(a, rng)
    a[..., :3] /= np.maximum(a[..., 3:], 1) / 255
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA')


seal().save(f'{sys.argv[1]}/seal-win.png', optimize=True)
