"""믹싱 도구: 지금 쓰는 칸을 게임에서 들리는 대로(효과음 저역 통과 · 칸 볼륨) 재고 목표 크기에 맞출 볼륨을 낸다.
기준: docs/audio/sounds.md 7, 쓰는 법: docs/dev/sound.md "믹싱".

py tools/audio/mix.py [--out <폴더>]   믹서 페이지(<폴더>/index.html, 기본 docs/_temp/sound-201)와 들리는 대로 거른 사본
py tools/audio/mix.py --write          tools/audio/mix.tsv 에 제안 볼륨을 쓴다 (에디터 도구 모음 › 사운드 › "mix.tsv 볼륨 넣기" 가 읽는다)
py tools/audio/mix.py --selftest
"""
import csv, html, json, math, re, sys
from pathlib import Path

import numpy as np
import soundfile as sf
from scipy import signal

import scan

ROOT, AUDIO = scan.ROOT, scan.AUDIO
MIX_TSV = Path(__file__).with_name("mix.tsv")
TEMPLATE = Path(__file__).with_name("mix.template.html")
CATALOG_CS = ROOT / "Assets/_Project/Scripts/Game/Audio/SoundCatalog.cs"

# 목표 순간 라우드니스(0.4초 창 최대, LUFS), 들리는 대로. 칸 이름 마지막 낱말로 찾는다 (docs/audio/sounds.md 7 표와 같게)
TARGET = {
    "playerTurn": -20, "enemyTurn": -20, "reinforceTurn": -20, "reinforceCalled": -21, "fullMoon": -20, "bats": -20, "drain": -20, "victory": -20, "defeat": -20,
    "march": -21, "purchase": -22, "mend": -22, "bury": -22, "drainFailed": -22, "rise": -22, "moonWane": -22,
    "reportUnroll": -22, "reportBurn": -22, "reportBlood": -22,
    "click": -24, "denied": -24, "select": -26, "place": -26, "hover": -32,
    "impact": -21, "hurt": -23, "attack": -25, "death": -20, "step": -32,
    "menuMusic": -24, "campMusic": -24, "calm": -24, "tense": -24,
    "battleAmbience": -34, "campAmbience": -34, "brazier": -30,
}
MUSIC = {"menuMusic", "campMusic", "calm", "tense"}
AMBIENCE = {"battleAmbience", "campAmbience", "brazier"}
HARSH_WARN = 0.35   # 들리는 소리에서 2–5 kHz 몫. 귀가 가장 예민한 대역이고 4 kHz 저역 통과로는 거의 안 깎인다
PEAK_WARN_DB = -1.0
UNITY_LPF_Q = 1.0   # AudioLowPassFilter.lowpassResonanceQ 기본값


def lowpass(x, sr, f0, q=UNITY_LPF_Q):
    w = 2 * math.pi * f0 / sr; al = math.sin(w) / (2 * q); c = math.cos(w)
    b = np.array([(1 - c) / 2, 1 - c, (1 - c) / 2]); a = np.array([1 + al, -2 * c, 1 - al])
    return signal.lfilter(b / a[0], a / a[0], x, axis=0).astype(np.float32)


def fields():
    # 코드에 없는 칸(지운 필드)이 에셋에 남아 있어도 빼려고
    t = CATALOG_CS.read_text(encoding="utf-8")
    return {n for decl in re.findall(r"public (?:Cue|UnitSounds|BarMusic) ([\w, ]+?)(?: =[^;]*)?;", t) for n in re.split(r",\s*", decl)}


def clips():
    out = {}
    for meta in AUDIO.rglob("*.meta"):
        p = meta.with_suffix("")
        if p.suffix.lower() in (".wav", ".ogg", ".mp3") and (m := re.search(r"guid: (\w+)", meta.read_text(encoding="utf-8", errors="ignore"))):
            out[m.group(1)] = p
    return out


def slots():
    used, cutoff = scan.usage()
    known, files = fields(), clips()
    out = []
    for guid, uses in used.items():
        for name, vol, asset, prop in uses:
            parts = name.split(".")
            if parts[0] == "SoundCatalog" and parts[1] not in known:
                continue
            key = parts[-1]
            bus = "음악" if key in MUSIC else "환경음" if key in AMBIENCE else "효과음"
            out.append({"slot": name, "asset": asset, "prop": prop, "vol": vol, "key": key, "bus": bus,
                        "file": files.get(guid), "target": TARGET.get(key)})
    return sorted(out, key=lambda s: ("효과음 음악 환경음".split().index(s["bus"]), s["slot"])), cutoff


def heard(path, bus, cutoff):
    x, sr = sf.read(str(path), always_2d=True, dtype="float32")
    return (lowpass(x, sr, cutoff) if bus == "효과음" else x), sr


def measure(x, sr):
    m = scan.measure(x, sr, 4000.0) or {}
    peak = float(np.abs(x).max())
    return {"lufs": m.get("lufs", -99.0), "peak_db": round(20 * math.log10(peak + 1e-9), 1),
            "harsh": m.get("himid", 0.0), "lead_ms": m.get("lead_ms", 0.0)}


def propose(lufs, vol, target):
    if target is None or lufs <= -90:
        return vol, ""
    want = 10 ** ((target - lufs) / 20)
    if want > 1.0:
        return 1.0, f"목표보다 {target - lufs:.1f} dB 작음, 볼륨 1 로도 모자람 (Edited 에 키운 사본)"
    return round(want, 2), ""


def db(v):
    return 20 * math.log10(max(v, 1e-4))


def layers(rows, cutoff, sr_out=48000):
    # 맞을 때 층: 공격 0 · 파열음 80 · 맞음 40 ms (SoundCatalog.hitLayback). 모습마다 빈 칸은 기본 줄
    by = {r["slot"]: r for r in rows}
    looks = sorted({r["slot"].split(".")[0] for r in rows if r["slot"].split(".")[0] != "SoundCatalog"})
    delays = {"attack": 0, "impact": 80, "hurt": 40}
    out = []
    for look in ["SoundCatalog.unitDefault"] + looks:
        pick = {k: by.get(f"{look}.{k}") or by.get(f"SoundCatalog.unitDefault.{k}") for k in delays}
        if look != "SoundCatalog.unitDefault" and not any(by.get(f"{look}.{k}") for k in delays):
            continue
        mix = {}
        for col in ("vol", "new"):
            acc = np.zeros((sr_out * 2, 2), np.float32)
            for k, r in pick.items():
                if not r or r["file"] is None:
                    continue
                x, sr = heard(r["file"], "효과음", cutoff)
                if sr != sr_out:
                    x = signal.resample_poly(x, sr_out, sr, axis=0).astype(np.float32)
                x = (x if x.shape[1] == 2 else np.repeat(x, 2, axis=1)) * r[col]
                at = int(delays[k] * sr_out / 1000)
                n = min(len(x), len(acc) - at)
                acc[at:at + n] += x[:n]
            mix[col] = measure(acc, sr_out)
        out.append({"look": look.replace("SoundCatalog.", ""), "parts": {k: (r or {}).get("slot", "") for k, r in pick.items()},
                    "now": mix["vol"], "new": mix["new"]})
    return out


def run(out_dir, write):
    rows, cutoff = slots()
    hear_dir = out_dir / "heard"
    hear_dir.mkdir(parents=True, exist_ok=True)
    for r in rows:
        if r["file"] is None:
            r.update(lufs=-99.0, peak_db=-99.0, harsh=0.0, lead_ms=0.0, new=r["vol"], note="파일 없음")
            continue
        x, sr = heard(r["file"], r["bus"], cutoff)
        r.update(measure(x, sr))
        r["new"], r["note"] = propose(r["lufs"], r["vol"], r["target"])
        if r["bus"] == "효과음":
            # 브라우저는 file:// 소리를 WebAudio 로 거를 수 없어, 들리는 대로 거른 사본을 페이지 옆에 둔다
            r["src"] = f"heard/{r['slot']}.wav"
            sf.write(str(out_dir / r["src"]), x, sr, subtype="PCM_16")
        else:
            r["src"] = Path("../../../", r["file"].relative_to(ROOT)).as_posix()
        warn = []
        if r["harsh"] > HARSH_WARN: warn.append("쨍함")
        if r["peak_db"] + db(r["new"]) > PEAK_WARN_DB: warn.append("피크")
        if r["lead_ms"] > scan.LEAD_WARN_MS: warn.append("앞 무음")
        r["warn"] = " ".join(warn)
    hits = layers(rows, cutoff)
    for h in hits:
        h["warn"] = "피크" if h["new"]["peak_db"] > PEAK_WARN_DB else ""

    print(f"{'칸':42} {'지금':>5} {'들림':>6} {'목표':>5} {'제안':>5}  2-5k  피크  경고")
    for r in rows:
        tgt = "" if r["target"] is None else r["target"]
        print(f"{r['slot']:42} {r['vol']:5.2f} {r['lufs'] + db(r['vol']):6.1f} {tgt!s:>5} {r['new']:5.2f}  {r['harsh']:.2f} {r['peak_db'] + db(r['new']):5.1f}  {r['warn']} {r['note']}")
    for h in hits:
        print(f"맞을 때 층 {h['look']:30} 지금 {h['now']['lufs']:6.1f} LUFS 피크 {h['now']['peak_db']:5.1f} → 제안 {h['new']['lufs']:6.1f} 피크 {h['new']['peak_db']:5.1f} {h['warn']}")

    keys = ["slot", "bus", "vol", "new", "lufs", "target", "harsh", "peak_db", "lead_ms", "warn", "note", "src", "asset", "prop"]
    data = {"cutoff": cutoff, "hits": hits,
            "rows": [{k: r.get(k) for k in keys} | {"file": r["file"].relative_to(ROOT).as_posix() if r["file"] else ""} for r in rows]}
    page = TEMPLATE.read_text(encoding="utf-8").replace("/*DATA*/null", json.dumps(data, ensure_ascii=False, separators=(",", ":")))
    (out_dir / "index.html").write_text(page, encoding="utf-8")
    print(f"→ {out_dir / 'index.html'}")
    if write:
        write_tsv(rows)
        print(f"→ {MIX_TSV.relative_to(ROOT)}")


def write_tsv(rows):
    with MIX_TSV.open("w", newline="", encoding="utf-8") as fh:
        w = csv.writer(fh, delimiter="\t", lineterminator="\n")
        w.writerow(["asset", "property", "volume", "slot"])
        for r in rows:
            w.writerow([r["asset"], r["prop"], r["new"], r["slot"]])


def selftest():
    sr = 48000
    t = np.arange(sr) / sr
    tone = lambda f: np.sin(2 * np.pi * f * t).astype(np.float32)[:, None]
    assert abs(20 * math.log10(np.abs(lowpass(tone(500), sr, 4000)[sr // 2:]).max())) < 0.2
    assert 20 * math.log10(np.abs(lowpass(tone(16000), sr, 4000)[sr // 2:]).max()) < -20
    assert propose(-14.0, 0.8, -20.0) == (0.5, "")
    assert propose(-30.0, 0.8, -20.0)[0] == 1.0 and propose(-30.0, 0.8, -20.0)[1]
    assert {"click", "bats", "unitDefault", "battle"} <= fields() and "coffin" not in fields()
    print("selftest ok")


if __name__ == "__main__":
    if sys.argv[1:] == ["--selftest"]:
        selftest()
    else:
        out = Path(sys.argv[sys.argv.index("--out") + 1]) if "--out" in sys.argv else ROOT / "docs/_temp/sound-201"
        run(out.resolve(), "--write" in sys.argv)
