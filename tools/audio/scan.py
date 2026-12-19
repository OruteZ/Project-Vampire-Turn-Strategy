"""사운드 팩 메타데이터 측정기 (칸 뜻·기준: docs/areas/audio.md).

py tools/audio/scan.py                   전부 재서 sounds.tsv, tags.tsv, 찾아보기 HTML
py tools/audio/scan.py --diagnose <wav>  한 파일의 좁은 봉우리(공진 의심)와 스펙트럼 SVG
py tools/audio/scan.py --selftest
"""
import csv, html, json, math, re, statistics, sys
from pathlib import Path

import numpy as np
import soundfile as sf
from scipy import signal

ROOT = Path(__file__).resolve().parents[2]
AUDIO = ROOT / "Assets/_Project/Audio"
SCAN_DIRS = [AUDIO / "Packs", AUDIO / "Edited"]
USE_FILES = [AUDIO / "SoundCatalog.asset", *sorted((ROOT / "Assets/_Project/Art/Units").glob("*.asset"))]
OUT_TSV = Path(__file__).with_name("sounds.tsv")
TAG_TSV = Path(__file__).with_name("tags.tsv")
TEMPLATE = Path(__file__).with_name("browse.template.html")
OUT_DIR = ROOT / "docs/_temp/sound-meta-176"

LEAD_WARN_MS = 10
CUT_WARN = 0.6
LOUD_WARN_DB = 6
SILENCE_DBFS = -60
ONSET_DB = 30
BANDS = [("sub", 20, 60), ("low", 60, 200), ("lowmid", 200, 500), ("mid", 500, 2000),
         ("himid", 2000, 5000), ("pres", 5000, 10000), ("air", 10000, 1e9)]

MATERIAL = {
    "금속": "metal metallic steel iron sword blade chain armor armour coin coins gun weapon weapons clang clank anvil",
    "살": "flesh gore squelch squelching splat punch body slap gut guts blood",
    "뼈": "bone bones skull skeleton",
    "나무": "wood wooden",
    "돌": "stone rock gravel brick",
    "플라스틱": "plastic",
    "유리": "glass ice crystal",
    "물": "water liquid splash drip bubble",
    "종이·천": "paper card cards cardboard cloth fabric book deck",
    "마법": "magic spell spells mana",
    "전자": "digital synth robotic computer sci scifi bit retro emf noise electric glitch",
    "악기": "harpsichord piano xylophone vibraphone sitar brass bass drums drum chime bell music musical",
    "테이프": "tape cassette rewind ffwd rwd playback recording",
}
ACTION = {
    "UI": "button buttons press click cancel ok select slider sliders popup warning hover menu toggle",
    "구매": "purchase coin coins buy cash",
    "타격": "punch hit impact thud smash crunch slam knock",
    "베기": "slice slash swipe sword cut",
    "폭발": "explosion explode boom blast",
    "걸음": "footstep footsteps step steps walk",
    "열고 닫기": "open close door",
    "부러짐": "snap break crack",
    "알림": "positive negative chime level complete defeated mystery sting victory success fail",
    "루프": "loop loops ambient ambience wind",
}
INTENSITY = {
    "강": "heavy big large hard thick boom explosion huge",
    "약": "light small soft thin tiny quick",
}


def words(table):
    return [(k, set(v.split())) for k, v in table.items()]


def guess(rel, table):
    # 파일 이름 낱말을 먼저 보고, 없으면 폴더 이름까지 ("Combat and Gore/bone_snap" 은 살이 아니라 뼈)
    for tokens in (tokens_of(rel.rsplit("/", 1)[-1]), tokens_of(rel)):
        if hits := [k for k, ws in words(table) if tokens & ws]:
            return "·".join(hits[:2])
    return ""


def tokens_of(rel):
    t = re.sub(r"([a-z])([A-Z])", r"\1 \2", rel)
    return set(re.findall(r"[a-z]+", t.lower()))


def biquad(kind, f0, gain, q, sr):
    a_ = 10 ** (gain / 40); w = 2 * math.pi * f0 / sr; al = math.sin(w) / (2 * q); c = math.cos(w)
    if kind == "shelf":
        s = 2 * math.sqrt(a_) * al
        b = [a_ * ((a_ + 1) + (a_ - 1) * c + s), -2 * a_ * ((a_ - 1) + (a_ + 1) * c), a_ * ((a_ + 1) + (a_ - 1) * c - s)]
        a = [(a_ + 1) - (a_ - 1) * c + s, 2 * ((a_ - 1) - (a_ + 1) * c), (a_ + 1) - (a_ - 1) * c - s]
    else:
        b = [(1 + c) / 2, -(1 + c), (1 + c) / 2]; a = [1 + al, -2 * c, 1 - al]
    return np.array(b) / a[0], np.array(a) / a[0]


def windowed_mean(p, n):
    c = np.concatenate([[0.0], np.cumsum(p, dtype=np.float64)])
    return (c[n:] - c[:-n]) / n


def lufs(x, sr):
    # BS.1770 K 가중. 0.4초 창 중 최대(순간 라우드니스 최대). 짧은 효과음은 통합 라우드니스 게이트(0.4초)에 못 미친다
    for kind, f0, g, q in (("shelf", 1500.0, 4.0, 1 / math.sqrt(2)), ("hp", 38.0, 0, 0.5)):
        b, a = biquad(kind, f0, g, q, sr)
        x = signal.lfilter(b, a, x, axis=0)
    p = (x.astype(np.float64) ** 2).sum(axis=1)
    n = int(0.4 * sr)
    m = p.mean() if len(p) < n else windowed_mean(p, n).max()
    return -0.691 + 10 * math.log10(m + 1e-12)


def spectrum(m, sr):
    f, p = signal.welch(m, sr, nperseg=min(4096, len(m)))
    return f, p


def measure(x, sr, cutoff):
    mono = x.mean(axis=1)
    n = max(1, int(sr * 0.005))
    env = 10 * np.log10(windowed_mean(mono.astype(np.float64) ** 2, n) + 1e-18) if len(mono) > n else None
    if env is None or env.max() < SILENCE_DBFS:
        return None
    top = env.max()
    # 팩 파일 앞부분은 디지털 무음이 아니라 피크보다 40~50 dB 낮은 잡음이라, 피크-30 dB 에 닿기까지를 잰다
    lead = int(np.argmax(env >= top - ONSET_DB))
    attack = np.argmax(env[lead:] >= top - 6)
    ipk = int(env.argmax())
    tail = np.nonzero(env > top - 40)[0][-1] - ipk
    f, p = spectrum(mono, sr)
    tot = p[f >= 20].sum() + 1e-20
    bands = {k: p[(f >= lo) & (f < hi)].sum() / tot for k, lo, hi in BANDS}
    hi = bands["himid"] + bands["pres"] + bands["air"]
    body = bands["low"] + bands["lowmid"]
    ms = lambda i: round(i / sr * 1000, 1)
    tail_ms, attack_ms = ms(tail), ms(attack)
    role = "꼬리" if tail_ms > 600 else "어택" if attack_ms < 10 and hi > 0.5 else "바디" if body > 0.5 else "혼합"
    return {
        "lead_ms": ms(lead), "attack_ms": attack_ms, "tail_ms": tail_ms, "lufs": round(lufs(x, sr), 1),
        "centroid_hz": round(float((f * p).sum() / (p.sum() + 1e-20))),
        **{k: round(float(v), 3) for k, v in bands.items()},
        "above_cut": round(float(p[f >= cutoff].sum() / tot), 3), "role": role,
    }


def read_meta_guid(wav):
    m = re.search(r"guid: (\w+)", (wav.parent / (wav.name + ".meta")).read_text(encoding="utf-8", errors="ignore"))
    return m.group(1) if m else ""


def usage():
    used = {}
    cutoff = 4000.0
    for asset in USE_FILES:
        stack, pending = [], None
        for line in asset.read_text(encoding="utf-8", errors="ignore").splitlines():
            if m := re.match(r"\s*effectsCutoffHz: ([\d.]+)", line):
                cutoff = float(m.group(1))
            if pending and (m := re.match(r"\s*volume: ([\d.]+)", line)):
                used[pending[0]][-1] = (*used[pending[0]][-1][:1], float(m.group(1)), *used[pending[0]][-1][2:])
                pending = None
            m = re.match(r"^( *)(\w+):", line)
            if not m:
                continue
            ind, key = len(m.group(1)), m.group(2)
            stack = [s for s in stack if s[0] < ind] + [(ind, key)]
            if key == "clip" and (g := re.search(r"guid: (\w+)", line)):
                name = ".".join([asset.stem] + [k for _, k in stack[1:-1] if k != "sounds"])
                prop = ".".join(k for _, k in stack[1:-1]) + ".volume"
                used.setdefault(g.group(1), []).append((name, 1.0, asset.relative_to(ROOT).as_posix(), prop))
                pending = (g.group(1), name)
    return used, cutoff


def scan():
    used, cutoff = usage()
    rows = []
    wavs = sorted(p for d in SCAN_DIRS for p in d.rglob("*") if p.suffix.lower() == ".wav")
    for wav in wavs:
        rel = wav.relative_to(ROOT).as_posix()
        parts = wav.relative_to(AUDIO).parts
        info = sf.info(str(wav))
        row = {"path": rel, "guid": read_meta_guid(wav), "pack": parts[1] if parts[0] == "Packs" else parts[0],
               "folder": wav.parent.name, "dur_s": round(info.duration, 3), "sr": info.samplerate, "ch": info.channels}
        x, sr = sf.read(str(wav), always_2d=True, dtype="float32")
        meas = measure(x, sr, cutoff)
        row.update(meas or {})
        uses = used.get(row["guid"], [])
        row["used"] = ", ".join(u[0] for u in uses)
        row["used_vol"] = uses[0][1] if uses else ""
        row["eff_lufs"] = round(meas["lufs"] + 20 * math.log10(max(uses[0][1], 1e-4)), 1) if uses and meas else ""
        row["warn"] = [] if meas else ["빈 파일"]
        rows.append(row)

    live = [r for r in rows if "lufs" in r]
    cents = sorted(r["centroid_hz"] for r in live)
    t1, t2 = cents[len(cents) // 3], cents[2 * len(cents) // 3]
    by_folder = {}
    for r in live:
        by_folder.setdefault((r["pack"], r["folder"]), []).append(r["lufs"])
    for r in live:
        r["bright"] = "어두움" if r["centroid_hz"] < t1 else "보통" if r["centroid_hz"] < t2 else "밝음"
        if r["lead_ms"] > LEAD_WARN_MS:
            r["warn"].append("앞 무음")
        if r["above_cut"] > CUT_WARN:
            r["warn"].append("저역 통과")
        group = by_folder[(r["pack"], r["folder"])]
        if len(group) >= 5 and abs(r["lufs"] - statistics.median(group)) > LOUD_WARN_DB:
            r["warn"].append("크기")
    for r in rows:
        r["warn"] = " ".join(r["warn"])

    cols = ["path", "guid", "pack", "folder", "dur_s", "sr", "ch", "lead_ms", "attack_ms", "tail_ms", "lufs",
            "centroid_hz", *[b[0] for b in BANDS], "above_cut", "role", "bright", "used", "used_vol", "eff_lufs", "warn"]
    write_tsv(OUT_TSV, cols, rows)
    tags = update_tags(rows)
    write_browse(rows, tags, cutoff)
    print(f"{len(rows)}개, 경고 {sum(bool(r['warn']) for r in rows)}개, 저역 통과 기준 {cutoff:.0f} Hz")
    print(f"→ {OUT_TSV.relative_to(ROOT)}, {TAG_TSV.relative_to(ROOT)}, {(OUT_DIR / 'browse.html').relative_to(ROOT)}")


def write_tsv(path, cols, rows):
    with path.open("w", newline="", encoding="utf-8-sig") as fh:
        w = csv.DictWriter(fh, cols, delimiter="\t", extrasaction="ignore", lineterminator="\n")
        w.writeheader()
        w.writerows(rows)


def update_tags(rows):
    kept = {}
    if TAG_TSV.exists():
        with TAG_TSV.open(encoding="utf-8-sig") as fh:
            kept = {t["guid"]: t for t in csv.DictReader(fh, delimiter="\t") if t.get("by") == "사람"}
    tags = []
    for r in rows:
        if r["guid"] in kept:
            tags.append({**kept[r["guid"]], "path": r["path"]})
            continue
        rel = r["path"].split("Audio/", 1)[1]
        tags.append({"guid": r["guid"], "path": r["path"], "material": guess(rel, MATERIAL),
                     "action": guess(rel, ACTION), "intensity": guess(rel, INTENSITY), "by": "이름"})
    write_tsv(TAG_TSV, ["guid", "path", "material", "action", "intensity", "by"], tags)
    return {t["guid"]: t for t in tags}


def write_browse(rows, tags, cutoff):
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    keys = ["path", "pack", "used", "dur_s", "lead_ms", "attack_ms", "tail_ms", "lufs", "eff_lufs", "centroid_hz",
            "above_cut", *[b[0] for b in BANDS], "role", "bright", "warn"]
    tag_keys = ["material", "action", "intensity"]
    data = {"cols": keys + tag_keys,
            "rows": [[r.get(k, "") for k in keys] + [tags[r["guid"]][k] for k in tag_keys] for r in rows]}
    page = TEMPLATE.read_text(encoding="utf-8")
    page = page.replace("/*DATA*/null", json.dumps(data, ensure_ascii=False, separators=(",", ":"))).replace("{{CUT}}", f"{cutoff:.0f}")
    (OUT_DIR / "browse.html").write_text(page, encoding="utf-8")


def diagnose(path):
    wav = Path(path).resolve()
    x, sr = sf.read(str(wav), always_2d=True, dtype="float32")
    f, p = spectrum(x.mean(axis=1), sr)
    db = 10 * np.log10(p + 1e-20)
    cs = np.concatenate([[0.0], np.cumsum(db)])
    lo, hi = np.searchsorted(f, f / 2 ** (1 / 6)), np.searchsorted(f, f * 2 ** (1 / 6), "right")
    smooth = (cs[hi] - cs[lo]) / np.maximum(hi - lo, 1)
    # 짧은 파일은 Welch 평균 횟수가 적어 낱 빈이 ±10 dB 흔들린다. 3 빈 평균 위에서 1/3 옥타브 평균보다 솟은 곳만 본다
    db3 = np.convolve(db, np.ones(3) / 3, "same")
    peaks, _ = signal.find_peaks(db3 - smooth, height=8, distance=8)
    peaks = [i for i in peaks if 300 <= f[i] <= 12000 and db[i] > db.max() - 40]
    peaks = sorted(peaks, key=lambda i: -(db3 - smooth)[i])[:6]
    print(wav.name)
    for i in sorted(peaks, key=lambda i: f[i]):
        print(f"  {f[i]:7.0f} Hz  주변보다 {db3[i] - smooth[i]:4.1f} dB 솟음, 스펙트럼 최대보다 {db[i] - db.max():5.1f} dB")
    if not peaks:
        print("  좁은 봉우리 없음 (스펙트럼 최대 -40 dB 안, 300 Hz–12 kHz)")
    keep = (f >= 20) & (f <= sr / 2)
    fx = lambda v: 40 + 860 * (math.log10(v) - math.log10(20)) / (math.log10(20000) - math.log10(20))
    top = db[keep].max()
    fy = lambda v: 20 + 340 * min(1, (top - v) / 80)
    line = lambda ys: " ".join(f"{fx(a):.1f},{fy(b):.1f}" for a, b in zip(f[keep], ys[keep]))
    ticks = "".join(f'<line x1="{fx(t)}" x2="{fx(t)}" y1="20" y2="360" stroke="#333"/><text x="{fx(t)}" y="378" fill="#999" font-size="11" text-anchor="middle">{t if t < 1000 else str(t // 1000) + "k"}</text>'
                    for t in (50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000))
    cut = usage()[1]
    marks = f'<line x1="{fx(cut):.1f}" x2="{fx(cut):.1f}" y1="20" y2="360" stroke="#9fc79a" stroke-dasharray="4 4"/>' + "".join(f'<circle cx="{fx(f[i]):.1f}" cy="{fy(db[i]):.1f}" r="5" fill="none" stroke="#e3a84b" stroke-width="2"/>' for i in peaks)
    svg = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 920 390" style="background:#12131a;font-family:sans-serif">'
           f'<text x="40" y="14" fill="#ebe3d2" font-size="13">{html.escape(wav.name)} — 회색: 1/3 옥타브 평균, 노란 원: 좁은 봉우리, 초록 점선: 효과음 저역 통과</text>{ticks}'
           f'<polyline points="{line(smooth)}" fill="none" stroke="#7d7684" stroke-width="2"/>'
           f'<polyline points="{line(db)}" fill="none" stroke="#ebe3d2" stroke-width="1"/>{marks}</svg>')
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    out = OUT_DIR / f"diagnose-{wav.stem}.svg"
    out.write_text(svg, encoding="utf-8")
    print(f"→ {out}")


def selftest():
    sr = 48000
    t = np.arange(sr) / sr
    sine = np.sin(2 * np.pi * 997 * t).astype(np.float32)[:, None]
    assert abs(lufs(sine, sr) - -3.01) < 0.1, lufs(sine, sr)
    click = np.random.default_rng(1).normal(0, 0.003, (sr // 2, 1)).astype(np.float32)
    click[2400:2400 + 480, 0] += np.hanning(480) * np.exp(-np.arange(480) / 100)
    r = measure(click, sr, 4000)
    assert abs(r["lead_ms"] - 50) < 5, r["lead_ms"]  # 5 ms 창 해상도
    hiss = np.sin(2 * np.pi * 9000 * t).astype(np.float32)[:, None]
    assert measure(hiss, sr, 4000)["above_cut"] > 0.95
    assert measure(np.zeros((2, 2), np.float32), 44100, 4000) is None
    assert guess("Combat and Gore/bone_snap.wav", MATERIAL) == "뼈"
    assert guess("Packs/UI/SFX_UI_Click_Organic_Wooden_Select_1.wav", ACTION) == "UI"
    print("selftest ok")


if __name__ == "__main__":
    if len(sys.argv) > 2 and sys.argv[1] == "--diagnose":
        diagnose(sys.argv[2])
    elif sys.argv[1:] == ["--selftest"]:
        selftest()
    else:
        scan()
