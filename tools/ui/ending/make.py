"""결과 창 종료 연출의 그림 (docs/ui/battle-hud.md 5-9). 유료 에셋이 있는 컴퓨터에서:
py tools/ui/ending/make.py Assets/Synty Assets/_Project/Resources/Ending [table scroll blood]
시드가 없는 고정 값이라 늘 같은 그림이다. UI 는 Linear 로 섞으므로 그림자(검은 반투명)의 알파는 눈에 보이는 진하기에 맞춰 올려 둔다(dark)."""
import glob, os, sys, tempfile
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
import synty

R, OUT = sys.argv[1:3]
WHAT = sys.argv[3:] or ['table', 'scroll', 'blood']
TMP = tempfile.gettempdir()
W, H = 2560, 1440                           # 화면 1920x1080 의 둘레로 320, 180 씩 더 넓다
OX, OY = (W - 1920) // 2, (H - 1080) // 2
png = lambda n: glob.glob(f'{R}/**/Textures/**/{n}.png', recursive=True)[0]
tex = lambda n: np.asarray(Image.open(png(n)).convert('RGB'), np.float32) / 255
smooth = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
dark = lambda a: 1 - (1 - a) ** 2.2


def table():
    """달빛 그림과 촛불 빛 그림을 따로 낸다. 합치기와 일렁임은 EndingTable.shader"""
    SS, K, LEAN = 2, 1196., .80             # K = 화면 px / m. 서 있는 것은 화면 위쪽으로 기울여 보인다
    T, U, _ = synty.mesh(f'{R}/PolygonDarkFortress/Models/SM_Prop_Table_01.fbx')
    p = T.reshape(-1, 3); T = T - [(p[:, 0].max() + p[:, 0].min()) / 2, p[:, 1].max(), (p[:, 2].max() + p[:, 2].min()) / 2]
    size = T.reshape(-1, 3).max(0) * 2      # 넓은 화면에서 테이블이 끝나지 않게 같은 테이블을 조금 겹쳐 둘레에 이어 붙인다
    spots = [(i, j) for j in (0, -1, 1) for i in (0, -1, 1)]
    T, U = np.concatenate([T + [i * (size[0] - .10), -.004 if i or j else 0, j * (size[2] - .05)] for i, j in spots]), np.concatenate([U] * len(spots))
    C, CU, _ = synty.mesh(f'{R}/PolygonDarkFantasy/Models/SM_Prop_Candle_02.fbx')
    CS, CX, CZ = .52, -.668, .270
    wick = C.reshape(-1, 3)[C.reshape(-1, 3)[:, 1].argmax()] * CS + [CX, 0, CZ]; C = C * CS + [CX, 0, CZ]
    flame = wick + [0, .035, 0]
    tri = np.concatenate([T, C]).astype(np.float32); uv = np.concatenate([U, CU]); nt = len(T)

    w, h = W * SS, H * SS
    view = lambda p: np.stack([p[:, 0] * K * SS + w / 2, h / 2 - (p[:, 2] + p[:, 1] * LEAN) * K * SS, p[:, 1] - p[:, 2] * .001], -1)
    z, who, bc = synty.draw(tri, view, w, h)
    a1, n, pos = synty.shade(tri, uv, who, bc, tex('PolygonDarkFortress_Texture_01_A') ** 2.2); a2, _, _ = synty.shade(tri, uv, who, bc, tex('PolygonDarkFantasy_01_A') ** 2.2)
    n, pos = n.astype(np.float32), pos.astype(np.float32); candle = who >= nt; alb = np.where(candle[..., None], a2, a1).astype(np.float32)

    # 달빛: 오른쪽 위에서 비스듬히, 격자창 모양으로 떨어진다
    moon = np.array([.46, .62, .52]); moon /= np.linalg.norm(moon)
    ax = np.cross([0, 1, 0], moon); ax /= np.linalg.norm(ax); ay = np.cross(moon, ax)
    sv = lambda p: np.stack([(p @ ax) * 700 + 1100, (p @ ay) * 700 + 1100, p @ moon], -1)
    sz, _, _ = synty.draw(tri, sv, 2200, 2200)
    q = sv(pos.reshape(-1, 3)); lit = (q[:, 2] > sz[np.clip(q[:, 1].astype(int), 0, 2199), np.clip(q[:, 0].astype(int), 0, 2199)] - .012).reshape(h, w); del q
    px, pz = pos[..., 0], pos[..., 2]
    gu, gv = -px * .80 - pz * .60, -px * .60 + pz * .80 + .20
    bar = lambda v, step, thick: smooth(thick, thick + .010, np.abs((v / step + .5) % 1 - .5) * step)
    half = .235
    tip = .30 - .30 * (np.abs(gv) / half) ** 1.7
    window = bar(gv, half, .011) * bar(gu + .02, .25, .010) * smooth(.010, 0, np.abs(gv) - half) * smooth(.010, 0, gu - tip)
    nl = np.clip(n @ moon, 0, 1)
    m = np.array([.050, .066, .135]) * (.75 + .25 * n[..., 1:2]) + np.array([.30, .50, 1.0]) * (nl * lit * (.07 + .36 * window))[..., None]

    # 촛불: 불꽃 자리의 점광. 받침 접시 아래는 그늘이고, 밀랍은 속에서 빛이 비친다
    v = flame - pos; r = np.linalg.norm(v, axis=-1); nl = np.clip((n * v).sum(-1) / r, 0, 1)
    under = np.where(candle, 1., .25 + .75 * smooth(.083 * 1.05, .083 * 1.75, np.hypot(px - CX, pz - CZ)))
    f = (.018 + nl * .9) * under / (r * r + .035) * .085
    f = np.where(candle, np.clip((n * v).sum(-1) / r * .5 + .55, 0, 1) * .55, f)
    f = np.where(candle & (a2[..., 0] > a2[..., 2] * 1.6), .5 + 1.5 * smooth(.05, .14, pos[..., 1]), f)
    c = np.array([1.0, .50, .17]) * f[..., None]

    fx, fy = (np.arange(w) / SS - OX) / 1920 - .5, (np.arange(h) / SS - OY) / 1080 - .5
    shown = ((who >= 0) & (pos[..., 1] > -.10)) * (1 - .45 * smooth(.45, 1.15, np.hypot(fx * 1.15, (fy * 1.1)[:, None])))

    def save(alb, light, name, gain):
        img = (alb * light * gain * shown[..., None]).reshape(H, SS, W, SS, 3).mean((1, 3))
        Image.fromarray((np.clip(img, 0, 1) ** (1 / 2.2) * 255 + .5).astype(np.uint8)).save(f'{OUT}/{name}.png', optimize=True); return img
    grey = (alb @ np.array([.2126, .7152, .0722]))[..., None]
    both = save(alb * .58 + grey * np.array([.80, .92, 1.22]) * .42, m, 'table-moon', 2.2) + save(alb, c, 'table-candle', 3.0)    # 밤눈: 달빛 아래에서는 색이 빠지고 푸르다
    Image.fromarray((np.clip(both, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)).crop((OX, OY, OX + 1920, OY + 1080)).save(f'{TMP}/ending-both.png')
    pane = window.reshape(H, SS, W, SS).mean((1, 3))[OY + 36:OY + 936, OX + 640:OX + 1280]
    Image.fromarray(((1 - pane) * 255).astype(np.uint8)).save(f'{TMP}/ending-pane.png')
    print('심지 화면 자리', (view(wick[None])[0] / SS)[:2] - [OX, OY])


def scroll():
    """두루마리를 보고서 크기로 늘여 그린다. 종이 왼쪽 위에서 (-190,-70) 부터 1020x1040 을 담고, 촛불이 약할 때(lo)와 셀 때(hi) 두 장이다"""
    X0, Y0, PW, PH, OS, SS = -190, -70, 1020, 1040, 1.5, 2
    PAPER = np.array([1.0, .875, .66]); pane0 = Image.open(f'{TMP}/ending-pane.png')

    def light(alb, n, px, py, fire):
        # StageEnding.cs 의 Hue 와 같은 식이어야 축과 종이 색이 맞는다
        d = np.stack([-499 - px, np.full_like(px, 330.), py - 26], -1); r = np.linalg.norm(d, axis=-1)
        warm = np.clip((n * d).sum(-1) / r, 0, 1) * np.clip(1.5 - r / 1500, .35, 1.2) * fire
        moon = np.clip(n @ (np.array([.46, .62, .52]) / .933), 0, 1)
        return alb * (np.array([.44, .43, .46]) + warm[..., None] * np.array([.78, .60, .40]) + moon[..., None] * np.array([.24, .28, .36]))

    def one(fbx, tx, half, rod, zone, z_top, z_bot, k, name, recolor):
        T, U, _ = synty.mesh(f'{R}/{fbx}.fbx'); t = tex(tx); u = U.mean(1); th, tw = t.shape[:2]
        c = t[((1 - u[:, 1]) % 1 * th).astype(int), (u[:, 0] % 1 * tw).astype(int)]; keep, col = recolor(c, T); T, U, col = T[keep], U[keep], col[keep]
        w, h = int(PW * OS * SS), int(PH * OS * SS)

        def view(p):
            x, z = p[:, 0], p[:, 2]; ax = np.abs(x); a, b, ya, yb = z_top - zone, z_bot + zone, rod[0] + zone * k, rod[1] - zone * k   # 축 둘레는 늘이지 않는다
            X = 320 + np.sign(x) * np.where(ax < half, ax / half * 306, 306 + (ax - half) * k)
            Y = np.where(z > a, rod[0] - (z - z_top) * k, np.where(z < b, rod[1] - (z - z_bot) * k, ya + (a - z) / (a - b) * (yb - ya)))
            return np.stack([(X - X0) * OS * SS, (Y - Y0) * OS * SS, p[:, 1]], -1)
        _, who, bc = synty.draw(T, view, w, h); _, n, _ = synty.shade(T, U, who, bc, t); yy, xx = np.mgrid[0:h, 0:w]
        pane = Image.new('L', (PW, PH), 0); pane.paste(pane0, (-X0, -Y0)); pane = np.asarray(pane.resize((w, h)), np.float32) / 255
        for f, v in (('lo', .3), ('hi', 1.15)):
            rgb = light(col[np.maximum(who, 0)], n, xx / (OS * SS) + X0, yy / (OS * SS) + Y0, v) * (1 - .07 * pane[..., None])
            im = Image.fromarray((np.clip(np.dstack([rgb, who >= 0]), 0, 1) * 255).astype(np.uint8), 'RGBA').resize((1532, 1560), Image.LANCZOS)  # 4의 배수여야 압축된다
            if name == 'torn' and f == 'lo':   # 종이 모양만: 불씨를 이 안에만 그린다
                m = Image.new('RGBA', im.size, (255, 255, 255, 0)); m.putalpha(im.getchannel('A')); m.resize((512, 520), Image.BOX).save(f'{OUT}/torn-mask.png', optimize=True)
            s = Image.new('L', im.size); s.paste(im.getchannel('A').filter(ImageFilter.GaussianBlur(13)), (15, 21))
            s = dark(np.asarray(s, np.float64) / 255 * .62); q = np.asarray(im, np.float64) / 255; p = q[..., 3]; a = p + s * (1 - p)
            lin = (q[..., :3] ** 2.2 * p[..., None] + (np.array([8, 9, 20]) / 255) ** 2.2 * (s * (1 - p))[..., None]) / np.maximum(a, 1e-4)[..., None]
            Image.fromarray((np.dstack([lin ** (1 / 2.2), a]) * 255 + .5).astype(np.uint8), 'RGBA').save(f'{OUT}/{name}-{f}.png', optimize=True)

    def plain(c, T):
        g = c.max(1); paper = g > .5
        return paper, PAPER * (g / g[paper].max())[:, None]             # 나무 축은 굴러야 해서 Ending.cs 가 그린다

    def torn(c, T):
        # 새겨진 글과 문양을 지우고 초록 끈은 핏빛으로. 아래쪽 축은 뺀다(그 앞에서 타 없어진다)
        green, black = (c[:, 1] > c[:, 0] + .03) & (c[:, 1] > .3), c.max(1) < .34; g = c.mean(1, keepdims=True)
        col = np.where(black[:, None], c, np.where(green[:, None], np.array([.56, .14, .18]) * g / .45, PAPER)); z = T[..., 2]
        return ~((black | green) & (z.mean(1) < 0)) & (z.min(1) > -.264), col
    one('PolygonFantasyKingdom/Models/SM_Item_Parchment_04', 'PolygonFantasyKingdom_01_A', .188, (12, 886), .045, 0., -.40, 720, 'rod', plain)
    one('PolygonDarkFortress/Models/SM_Prop_Scroll_Open_01', 'PolygonDarkFortress_Texture_01_A', .193, (12, 886), .045, .30, -.30, 800, 'torn', torn)


# 닿는 때, 화면 x, y, 크기, 튀는 쪽, 쏠림. 때와 자리는 Ending.cs 의 Blood 와 같아야 한다
HITS = [(0, 890, 650, 116, .38, 1), (.09, 1236, 790, 46, .6, .6), (.15, 676, 776, 34, 2.6, .5), (.58, 1096, 560, 13, 0, 0), (.92, 812, 872, 11, 0, 0), (1.06, 1330, 664, 9, 0, 0)]


def blood():
    """다 튄 모습의 피. 윤이 나지 않게 면끼리 차이를 작게 쓰고, 테이블의 결·틈·달빛을 곱해 나무에 스민 것처럼 보인다. 그림의 가운데가 닿은 자리다"""
    S, SS = 1.5, 3; Z = S * SS
    sin, cos, pi = np.sin, np.cos, 3.14
    rnd = lambda i, s: (lambda v: v - np.floor(v))(np.sin(i * 127.1 + s * 311.7) * 43758.5453)
    red = lambda k: tuple(int(a + (b - a) * k) for a, b in ((78, 138), (12, 27), (17, 32)))
    lerp = lambda a, b, k: a + (b - a) * k
    wood = Image.open(f'{TMP}/ending-both.png').convert('RGB'); g = np.asarray(wood, np.float32) / 255
    grey = (g @ np.array([.2126, .7152, .0722]))[..., None]; wood = Image.fromarray((np.clip((grey + (g - grey) * .35) * 3.3, 0, 1) * 255).astype(np.uint8))
    for h, (_, x, y, Q, way, lean) in enumerate(HITS):
        polys, big = [], Q > 25; side = lambda a: max(0., cos(a - way)) ** 2 * lean; at = lambda a, f, g=1.05: (x + cos(a) * Q * f * g, y + sin(a) * Q * f * g * .86)
        N = 24 if big else 9; rim = [(i / N * 6.283, .86 + .07 * sin(i / N * 12.566 + h * 2 + 1) + .10 * sin(i / N * 18.849 + h * 1.7) + .09 * sin(i / N * 43.981 + h) + .20 * (rnd(i, h + 50) - .5) + .34 * side(i / N * 6.283)) for i in range(N)]
        for i in range(int(np.ceil(Q * .42)) if big else 4):                    # 튀어 나간 방울
            a = way + (rnd(i, h + 56) - .5) * 2 * lerp(3.14, 1., rnd(i, h + 57) * lean); far = 1.25 + 1.1 * rnd(i, h + 58) + 2.6 * rnd(i, h + 59) ** 2 * side(a)
            bx, by = at(a, far, 1.); z = max(1.6, Q * (.018 + .05 * rnd(i, h + 61) ** 2) * (1.15 - far * .12)) + (0 if big else 1); n = i + h * 90
            if by >= 955: continue
            q = [(cos(j / 7 * 6.283) * z * (1.1 + 1.1 * rnd(i, h + 62)) * (1.25 if j == 0 else 1), sin(j / 7 * 6.283) * z * (.85 + .3 * rnd(n, j + 60))) for j in range(7)]
            polys.append((red(.40 + .16 * rnd(n, 70)), [(bx + cos(a) * u - sin(a) * v, by + (sin(a) * u + cos(a) * v) * .88) for u, v in q]))
        F = round(8 + Q / 10) if big else 0
        for i in range(F):                                                       # 튄 줄기와 끝의 방울
            v = (i + .15 + .7 * rnd(i, h + 51)) / F * 2 - 1; a = way + np.sign(v) * abs(v) ** (1 + .45 * lean) * pi; L = 1.02 + .30 * rnd(i, h + 53) + (.45 + 1.5 * rnd(i, h + 54)) * side(a); w = .05 + .055 * rnd(i, h + 55)
            o = lambda f, q: (at(a, f)[0] - sin(a) * q * Q * 1.05, at(a, f)[1] + cos(a) * q * Q * 1.05 * .86)
            half = [(.6, 2.4), (.95, .9), (lerp(1, L, .6), .3), (L - w * .5, .45), (L + w * .1, .62), (L + w * .8, .3)]
            polys.append((red(.42 + .08 * rnd(i, h + 63)), [o(f, -w * q) for f, q in half] + [o(f, w * q) for f, q in half[::-1]]))
        body, mid = [at(a, f) for a, f in rim], [at(a, f * (.72 + .06 * rnd(i, h + 64))) for i, (a, f) in enumerate(rim)]
        deep, O = [at(a + .1, f * (.36 + .14 * rnd(i, h + 65))) for i, (a, f) in enumerate(rim)], (x + Q * .05, y - Q * .03)
        for i in range(N):                                                       # 고인 곳: 가운데로 갈수록 진하다
            j = (i + 1) % N
            polys += [(red(.42 + .08 * rnd(i, h + 66)), [body[i], body[j], mid[j], mid[i]]), (red(.30 + .07 * rnd(i, h + 67)), [mid[i], mid[j], deep[j]]),
                      (red(.28 + .07 * rnd(i, h + 68)), [mid[i], deep[j], deep[i]]), (red(.14 + .06 * rnd(i, h + 69)), [deep[i], deep[j], O])]
        pts = np.array([p for _, q in polys for p in q]); hx, hy = (int(np.ceil((np.abs(pts - [x, y]).max(0)[k] + 3) / 4) * 4) for k in (0, 1)); size = (int(2 * hx * Z), int(2 * hy * Z))
        flat, mask = Image.new('RGB', size, red(.42)), Image.new('L', size)
        for col, q in polys:
            q = [((u - x + hx) * Z, (v - y + hy) * Z) for u, v in q]
            ImageDraw.Draw(flat).polygon(q, fill=col, outline=col, width=round(.8 * Z)); ImageDraw.Draw(mask).polygon(q, fill=255, outline=255, width=round(.4 * Z))
        out = (int(2 * hx * S), int(2 * hy * S)); flat = np.asarray(flat.resize(out, Image.BOX), np.float32); under = np.asarray(wood.crop((x - hx, y - hy, x + hx, y + hy)).resize(out, Image.BICUBIC), np.float32) / 255
        im = Image.fromarray((flat * under + .5).astype(np.uint8)); im.putalpha(mask.resize(out, Image.BOX)); im.save(f'{OUT}/blood-{h}.png', optimize=True)
        print(f'blood-{h}: 가운데 ({x}, {y}) 크기 {2 * hx}x{2 * hy}')


os.makedirs(OUT, exist_ok=True)
for name in WHAT: globals()[name]()
