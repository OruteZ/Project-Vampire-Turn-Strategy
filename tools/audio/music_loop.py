"""곡을 같은 길이의 마디 루프로 자르는 도구 (#185, docs/areas/audio.md).

py tools/audio/music_loop.py cut <in.wav|mp3> <analysis.json> --bpm 72 --bars 40 [--group N] [--start-bar K] --out <out.wav>
py tools/audio/music_loop.py synth --bpm 72 --bars 8 --out-dir <dir>
py tools/audio/music_loop.py --selftest
"""
import argparse, json, subprocess, sys, tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
import soundfile as sf

SR = 44100
MAX_STRETCH = 0.04
PHRASE = 8
PAD_S = 0.012
XFADE = 353  # 약 8 ms


def decode(path):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", str(path), "-ac", "2", "-ar", str(SR), "-f", "f32le", "pipe:1"],
                         capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.float32).reshape(-1, 2)


def stretch(x, tempo):
    out = subprocess.run(["ffmpeg", "-v", "error", "-f", "f32le", "-ar", str(SR), "-ac", "2", "-i", "pipe:0",
                          "-af", f"rubberband=tempo={tempo:.9f}", "-f", "f32le", "pipe:1"],
                         input=np.ascontiguousarray(x, np.float32).tobytes(), capture_output=True, check=True).stdout
    return np.frombuffer(out, np.float32).reshape(-1, 2)


def bars_from(analysis, group, src):
    beats = analysis.get("beats") or []
    if not beats:
        sys.exit(f"{src}: beats 가 비었다")
    n = group or int(analysis.get("time_signature") or 4)
    first = next((i for i, b in enumerate(beats) if b.get("bar_position") == 1), None)
    if first is None:
        sys.exit(f"{src}: bar_position==1 인 박이 없다")
    # ponytail: 첫 마디 박부터 n 박씩 묶는다. 분석이 중간에 박을 빠뜨리면 위상이 밀리지만 4% 검사가 잡는다
    t = [b["time_s"] for b in beats[first:]]
    return [t[i:i + n + 1] for i in range(0, len(t) - n, n)]


def pick_start(bars, count, target):
    best = None
    for k in range(0, len(bars) - count, PHRASE):
        r = [target / (b[-1] - b[0]) for b in bars[k:k + count + 1]]
        key = (max(abs(v - 1) for v in r) > MAX_STRETCH, float(np.std(r)))
        if best is None or key < best[0]:
            best = (key, k)
    if best is None:
        sys.exit(f"마디가 {len(bars)} 개뿐이라 {count}+1 마디를 못 자른다")
    return best[1]


def cut(src, analysis_path, bpm, count, group=None, start=None, out=None):
    analysis = json.loads(Path(analysis_path).read_text(encoding="utf-8"))
    bars = bars_from(analysis, group, analysis_path)
    target = 240 / bpm
    k = pick_start(bars, count, target) if start is None else start
    use = bars[k:k + count + 1]  # 마지막 한 마디는 루프 머리에 섞을 잔향용
    if len(use) < count + 1:
        sys.exit(f"start_bar={k} 에서 {count}+1 마디가 없다 (마디 {len(bars)} 개)")
    ratios = [target / (b[-1] - b[0]) for b in use]
    for i, r in enumerate(ratios):
        if abs(r - 1) > MAX_STRETCH:
            sys.exit(f"마디 {k + i} 늘임 비율 {r:.4f} 가 4% 를 넘는다 ({use[i][-1] - use[i][0]:.3f}s -> {target:.3f}s)")
    audio = decode(src)
    n_beat = len(use[0]) - 1
    # rubberband 는 긴 조각 안에서 박을 몇 ms 씩 흔들어서, 박 하나씩 늘여 박 머리를 격자에 묶는다
    pieces = [(b[j], b[j + 1]) for b in use for j in range(n_beat)]
    edges = np.round(np.arange(len(pieces) + 1) * target / n_beat * SR).astype(int)
    pad = int(PAD_S * SR)

    def render(i):
        s, e = pieces[i]
        a, b = int(round(s * SR)), int(round(e * SR))
        seg = audio[max(a - pad, 0):b + pad]
        if a - pad < 0:
            seg = np.vstack([np.zeros((pad - a, 2), np.float32), seg])
        if len(seg) < b - a + 2 * pad:
            seg = np.vstack([seg, np.zeros((b - a + 2 * pad - len(seg), 2), np.float32)])
        n = edges[i + 1] - edges[i]
        y = stretch(seg, (b - a) / n)
        lead = int(round(pad * n / (b - a)))
        # 겹침은 박 바로 앞에 둬서 박 머리는 한 조각에서만 나온다
        y = np.vstack([y, np.zeros((n + lead, 2), np.float32)])[lead - XFADE:lead + n].copy()
        f = np.linspace(0, 1, XFADE, dtype=np.float32)[:, None]
        y[:XFADE] *= f
        y[-XFADE:] *= f[::-1]
        return y

    with ThreadPoolExecutor() as ex:
        parts = list(ex.map(render, range(len(pieces))))
    buf = np.zeros((edges[-1] + XFADE, 2), np.float32)
    for i, y in enumerate(parts):
        buf[edges[i]:edges[i] + len(y)] += y
    buf = buf[XFADE:]  # buf[0] = 첫 마디 첫 박
    total = edges[count * n_beat]
    half = (edges[-1] - total) // 2
    loop = buf[:total].copy()
    w = np.linspace(0, np.pi / 2, half, dtype=np.float32)[:, None]
    loop[:half] = loop[:half] * np.sin(w) + buf[total:total + half] * np.cos(w)
    if out:
        sf.write(str(out), np.clip(loop, -1, 1), SR, subtype="PCM_16")
    print(f"bars={count} bpm={bpm:.2f} samples={total} stretch_min={min(ratios):.4f} stretch_max={max(ratios):.4f} start_bar={k}")
    return loop


def synth(bpm, count, out_dir):
    beat = 60 / bpm * SR
    n = int(round(count * 240 / bpm * SR))
    calm, tense = np.zeros(n, np.float32), np.zeros(n, np.float32)
    t = np.arange(int(0.4 * SR)) / SR
    pulse = (np.sin(2 * np.pi * 70 * t) * np.exp(-t / 0.12) * 0.6).astype(np.float32)
    tc = np.arange(int(0.02 * SR)) / SR
    click = (np.sin(2 * np.pi * 3000 * tc) * np.exp(-tc / 0.004)).astype(np.float32)
    for i in range(count * 4):
        p = int(round(i * beat))
        calm[p:p + len(pulse)] += pulse[:n - p]
    for i in range(count * 16):
        p = int(round(i * beat / 4))
        tense[p:p + len(click)] += click[:n - p] * (0.8 if i % 16 == 0 else 0.25)
    out_dir = Path(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    for name, x in (("calm", calm), ("tense", tense)):
        sf.write(str(out_dir / f"{name}.wav"), np.repeat(x[:, None], 2, 1), SR, subtype="PCM_16")
    print(f"calm.wav tense.wav samples={n}")


def fake_song(bpm, bars, first_s=0.0, wobble=0.015, sr=SR, channels=2, seed=0, ts=4):
    """박 위치를 아는 클릭 트랙 + 가짜 분석. 템포가 마디마다 ±wobble 흔들린다."""
    rng = np.random.default_rng(seed)
    beats, t = [], first_s
    for b in range(bars):
        spb = 60 / bpm * (1 + rng.uniform(-wobble, wobble))
        for j in range(ts):
            beats.append({"time_s": round(t, 5), "bar_position": j + 1})
            t += spb
    n = int((t + 1) * sr)
    x = (0.05 * np.sin(2 * np.pi * 110 * np.arange(n) / sr)).astype(np.float32)
    tc = np.arange(int(0.01 * sr)) / sr
    click = (np.sin(2 * np.pi * 2000 * tc) * np.exp(-tc / 0.002)).astype(np.float32)
    for b in beats:
        p = int(round(b["time_s"] * sr))
        x[p:p + len(click)] += click * (0.8 if b["bar_position"] == 1 else 0.5)
    return np.repeat(x[:, None], channels, 1), {"bpm": bpm, "time_signature": ts, "beats": beats}


def onsets(x, thr=0.25):
    m = np.abs(x).max(1)
    hits = np.flatnonzero((m[1:] > thr) & (m[:-1] <= thr)) + 1
    keep = [hits[0]] if len(hits) else []
    for h in hits[1:]:
        if h - keep[-1] > 0.1 * SR:
            keep.append(h)
    return np.array(keep)


def selftest():
    with tempfile.TemporaryDirectory() as d:
        d = Path(d)
        x, a = fake_song(70.5, 44, first_s=1.3)
        sf.write(str(d / "in.wav"), x, SR)
        (d / "in.json").write_text(json.dumps(a))
        out = d / "out.wav"
        cut(d / "in.wav", d / "in.json", 72, 40, out=out)
        y, sr = sf.read(str(out), dtype="float32")
        assert sr == SR and y.shape == (5880000, 2), (sr, y.shape)
        on = onsets(y) / SR
        grid = np.arange(160) * 60 / 72
        err = np.abs(on[:, None] - grid[None]).min(1)
        assert len(on) == 160 and err.max() < 0.001, (len(on), err.max())
        seam = np.abs(y[0] - y[-1]).max()
        jumps = np.abs(np.diff(y, axis=0)).max()
        assert seam <= jumps, (seam, jumps)
        x, a = fake_song(77, 44)
        sf.write(str(d / "fast.wav"), x, SR)
        (d / "fast.json").write_text(json.dumps(a))
        try:
            cut(d / "fast.wav", d / "fast.json", 72, 40, out=d / "fast_out.wav")
            assert False, "4% 초과가 통과했다"
        except SystemExit as e:
            assert "4%" in str(e) and not (d / "fast_out.wav").exists(), e
        synth(72, 8, d)
        assert sf.info(str(d / "calm.wav")).frames == sf.info(str(d / "tense.wav")).frames == 1176000
    print("selftest ok")


if __name__ == "__main__":
    if sys.argv[1:] == ["--selftest"]:
        selftest()
        sys.exit()
    p = argparse.ArgumentParser()
    sub = p.add_subparsers(dest="cmd", required=True)
    c = sub.add_parser("cut")
    c.add_argument("src"); c.add_argument("analysis")
    c.add_argument("--bpm", type=float, required=True); c.add_argument("--bars", type=int, default=40)
    c.add_argument("--group", type=int); c.add_argument("--start-bar", type=int)
    c.add_argument("--out", required=True)
    s = sub.add_parser("synth")
    s.add_argument("--bpm", type=float, required=True); s.add_argument("--bars", type=int, default=8)
    s.add_argument("--out-dir", required=True)
    o = p.parse_args()
    if o.cmd == "cut":
        cut(o.src, o.analysis, o.bpm, o.bars, o.group, o.start_bar, o.out)
    else:
        synth(o.bpm, o.bars, o.out_dir)
