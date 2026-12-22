"""Synty FBX(바이너리)를 읽어 위에서 본 그림으로 그리는 작은 렌더러 (make.py 가 쓴다)."""
import struct, zlib
import numpy as np


def fbx(path):
    b = open(path, 'rb').read(); ver = struct.unpack_from('<I', b, 23)[0]
    head, size = ('<QQQB', 25) if ver >= 7500 else ('<IIIB', 13)

    def props(o, n):
        r = []
        for _ in range(n):
            t = chr(b[o]); o += 1
            if t in 'YCIFDL':
                f = {'Y': '<h', 'C': '<?', 'I': '<i', 'F': '<f', 'D': '<d', 'L': '<q'}[t]; r.append(struct.unpack_from(f, b, o)[0]); o += struct.calcsize(f)
            elif t in 'SR':
                k = struct.unpack_from('<I', b, o)[0]; r.append(b[o + 4:o + 4 + k]); o += 4 + k
            else:
                k, enc, ln = struct.unpack_from('<III', b, o); raw = b[o + 12:o + 12 + ln]; o += 12 + ln
                r.append(np.frombuffer(zlib.decompress(raw) if enc else raw, {'f': '<f4', 'd': '<f8', 'l': '<i8', 'i': '<i4', 'b': 'u1'}[t], k))
        return r

    def node(o):
        end, n, pl, nl = struct.unpack_from(head, b, o)
        if not end: return None, o + size
        o += size; name = b[o:o + nl].decode(); o += nl
        p = props(o, n); o += pl; kids = []
        while o < end:
            k, o = node(o)
            if k: kids.append(k)
        return (name, p, kids), end
    o, top = 27, []
    while o < len(b) - 200:
        k, o = node(o)
        if not k: break
        top.append(k)
    return top


get = lambda n, name: next((k for k in n[2] if k[0] == name), None)


def rot(d):
    x, y, z = np.radians(d); cx, sx, cy, sy, cz, sz = np.cos(x), np.sin(x), np.cos(y), np.sin(y), np.cos(z), np.sin(z)
    return np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]]) @ np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]]) @ np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]])


def mesh(path):
    """삼각형 (n,3,3) 과 uv (n,3,2). 단위는 미터, y 가 위."""
    top = {k[0]: k for k in fbx(path)}
    scale = 1.
    for p in get(top['GlobalSettings'], 'Properties70')[2]:
        if p[1][0] == b'UnitScaleFactor': scale = p[1][4]
    objs, up = top['Objects'][2], {}
    for c in top['Connections'][2]: up.setdefault(c[1][1], []).append(c[1][2])
    models = {k[1][0]: k for k in objs if k[0] == 'Model'}

    def xform(i):
        m = np.eye(4)
        while i in models:
            q = {p[1][0]: np.array(p[1][4:7], float) for p in get(models[i], 'Properties70')[2] if p[1][0] in (b'Lcl Translation', b'Lcl Rotation', b'Lcl Scaling', b'PreRotation')}
            l = np.eye(4); l[:3, :3] = rot(q.get(b'PreRotation', np.zeros(3))) @ rot(q.get(b'Lcl Rotation', np.zeros(3))) @ np.diag(q.get(b'Lcl Scaling', np.ones(3))); l[:3, 3] = q.get(b'Lcl Translation', np.zeros(3))
            m = l @ m; i = next((j for j in up.get(i, []) if j in models), 0)
        return m
    T, U, names = [], [], []
    for g in objs:
        if g[0] != 'Geometry' or not get(g, 'Vertices'): continue
        mid = next((j for j in up.get(g[1][0], []) if j in models), 0); m = xform(mid)
        name = models[mid][1][1].split(b'\0')[0].decode() if mid else ''
        if 'LOD' in name and 'LOD0' not in name: continue
        v = get(g, 'Vertices')[1][0].reshape(-1, 3); v = (v @ m[:3, :3].T + m[:3, 3]) * scale / 100
        idx = get(g, 'PolygonVertexIndex')[1][0]; layer = get(g, 'LayerElementUV'); uv = get(layer, 'UV')[1][0].reshape(-1, 2); ui = get(layer, 'UVIndex'); ui = ui[1][0] if ui else np.arange(len(idx))
        s = 0
        for e in np.nonzero(idx < 0)[0]:
            poly = idx[s:e + 1].copy(); poly[-1] = ~poly[-1]; pu = ui[s:e + 1]
            for k in range(1, len(poly) - 1): T.append(v[[poly[0], poly[k], poly[k + 1]]]); U.append(uv[[pu[0], pu[k], pu[k + 1]]])
            s = e + 1
        names.append(name)
    return np.array(T, np.float32), np.array(U, np.float32), names


def draw(tri, view, W, H):
    """view(점들) -> (화면x, 화면y, 깊이: 클수록 가까움). 픽셀마다 삼각형 번호와 무게중심 좌표."""
    s = view(tri.reshape(-1, 3)).reshape(-1, 3, 3)
    z, who, bc = np.full((H, W), -1e9, np.float32), np.full((H, W), -1, np.int32), np.zeros((H, W, 3), np.float32)
    for i, (a, b, c) in enumerate(s):
        x0, x1 = max(0, int(min(a[0], b[0], c[0]))), min(W - 1, int(max(a[0], b[0], c[0])) + 1); y0, y1 = max(0, int(min(a[1], b[1], c[1]))), min(H - 1, int(max(a[1], b[1], c[1])) + 1)
        d = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
        if x1 < x0 or y1 < y0 or abs(d) < 1e-9: continue
        yy, xx = np.mgrid[y0:y1 + 1, x0:x1 + 1] + .5
        u = ((xx - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (yy - a[1])) / d; v = ((b[0] - a[0]) * (yy - a[1]) - (xx - a[0]) * (b[1] - a[1])) / d; w = 1 - u - v
        dep = w * a[2] + u * b[2] + v * c[2]; m = (u >= -1e-4) & (v >= -1e-4) & (w >= -1e-4) & (dep > z[y0:y1 + 1, x0:x1 + 1])
        z[y0:y1 + 1, x0:x1 + 1][m] = dep[m]; who[y0:y1 + 1, x0:x1 + 1][m] = i; bc[y0:y1 + 1, x0:x1 + 1][m] = np.stack([w, u, v], -1)[m]
    return z, who, bc


def shade(tri, uv, who, bc, tex):
    """픽셀마다 바탕색(선형), 면 방향, 자리."""
    n = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    k = np.maximum(who, 0); t = (uv[k] * bc[..., None]).sum(-2); h, w = tex.shape[:2]
    c = tex[np.clip(((1 - t[..., 1]) % 1 * h).astype(int), 0, h - 1), np.clip((t[..., 0] % 1 * w).astype(int), 0, w - 1)]
    return c * (who >= 0)[..., None], n[k], (tri[k] * bc[..., None]).sum(-2)
