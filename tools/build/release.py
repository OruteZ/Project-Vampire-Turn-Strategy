"""빌드 → zip → 검사 → 옛 zip 휴지통. 어느 트리에서 돌려도 메인 트리의 Builds/ 에 만든다.
py tools/build/release.py              최신 origin/dev
py tools/build/release.py --pack <버전>  이미 빌드된 Builds/VampireSpawn 을 묶기만 (예: 0.1.0-20261229-df26aa51)
BUILD_REF=origin/<브랜치> 면 옛 zip 을 남긴다."""
import os, re, subprocess, sys, zipfile
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")


def git(*a, cwd=Path(__file__).parent):
    return subprocess.run(["git", "-C", str(cwd), *a], check=True, capture_output=True, encoding="utf-8").stdout.strip()


main = Path(git("rev-parse", "--path-format=absolute", "--git-common-dir")).parent
builds, app = main / "Builds", main / "Builds/VampireSpawn"
args = sys.argv[1:]
if args and (args[0] != "--pack" or len(args) != 2):
    sys.exit(__doc__)

if args:
    version = args[1].removeprefix("v")
else:
    # PATH 의 bash 는 WSL 것일 수 있다.
    bash = Path(git("--exec-path")).parents[2] / "bin/bash.exe"
    log = builds / "release.log"
    builds.mkdir(exist_ok=True)
    with open(log, "wb") as f:
        code = subprocess.run([str(bash), (main / "tools/build/build.sh").as_posix()], stdout=f, stderr=subprocess.STDOUT).returncode
    text = log.read_text(encoding="utf-8", errors="replace")
    for l in text.splitlines():
        if l.startswith("WARN"):
            print(l)
    built = re.search(r"^BUILT v(\S+)", text, re.M)
    if code or not built:
        sys.exit(f"빌드 실패 (종료 {code}), 옛 zip 은 그대로. 기록: {log}\n" + "\n".join(text.splitlines()[-25:]))
    version = built[1]

if not (app / "VampireSpawn.exe").is_file():
    sys.exit(f"빌드가 없다: {app}")
old = sorted((z for z in builds.glob("VampireSpawn-v*.zip")), key=lambda z: z.stat().st_mtime)
out, part = builds / f"VampireSpawn-v{version}.zip", builds / "release.zip.part"
count = 0
with zipfile.ZipFile(part, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
    for d, dirs, files in os.walk(app):
        dirs[:] = [x for x in dirs if "DoNotShip" not in x]
        for f in files:
            if not f.endswith(".provenance.json"):
                p = Path(d, f)
                z.write(p, p.relative_to(builds))
                count += 1
with zipfile.ZipFile(part) as z:
    if z.testzip() or len(z.namelist()) != count or "VampireSpawn/VampireSpawn.exe" not in z.namelist():
        sys.exit(f"zip 검사 실패, 옛 zip 은 그대로: {part}")
part.replace(out)
print(f"zip {out} ({out.stat().st_size / 2**20:.0f} MB, 파일 {count})")

old = [z for z in old if z != out]
if os.environ.get("BUILD_REF"):
    print("브랜치 빌드라 옛 zip 을 남긴다")
else:
    for z in old:
        subprocess.run(["powershell", "-NoProfile", "-Command", "Add-Type -AssemblyName Microsoft.VisualBasic; "
                        "[Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($env:OLD_ZIP, 'OnlyErrorDialogs', 'SendToRecycleBin')"],
                       check=True, env={**os.environ, "OLD_ZIP": str(z)})
        print(f"휴지통 {z.name}" if not z.exists() else f"못 치움 {z.name}")
if old:
    try:
        span = f"{old[-1].stem.split('-')[3]}..{version.split('-')[2]}"
        print(f"지난 빌드 뒤 게임 커밋 ({span}):")
        print("\n".join(l[:110] for l in git("log", "--format=%h %s", "-20", span, "--", ":/Assets/_Project").splitlines()))
    except (IndexError, subprocess.CalledProcessError):
        print("지난 빌드의 커밋을 못 찾음")
