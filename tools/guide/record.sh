#!/usr/bin/env bash
# Tutorial example clips (docs/dev/howto-clips.md): play each storyboard on the battle screen, encode, put passing clips in Resources/Howto, check the import.
# Usage: bash tools/guide/record.sh <out folder> <id> [id...]   e.g. record.sh "C:/.../_desk/192-2/clips" move end camera
# Per clip in <out>: <id>.txt (report), <id>.webm, <id>-sheet.png. Exit 1 when any clip FAILs; a failed clip never reaches Resources.
set -u
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
export VU_PROJECT="${VU_PROJECT:-$ROOT}"
V="$ROOT/.claude/skills/verify-unity/scripts/vu.sh"
[ $# -ge 2 ] || { echo "usage: record.sh <out folder> <id> [id...]"; exit 2; }
mkdir -p "$1"
OUT="$(cd "$1" && (pwd -W 2>/dev/null || pwd))"; shift
export VU_ART="$OUT"
HOWTO="$VU_PROJECT/Assets/_Project/Resources/Howto"
command -v ffmpeg >/dev/null && command -v ffprobe >/dev/null || { echo "FAIL ffmpeg/ffprobe not on PATH"; exit 1; }

ev() { unity --no-banner command --project-path "$VU_PROJECT" script eval --timeout 600 --code "$1" --json | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>{try{const j=JSON.parse(s);const r=j.data&&j.data.result!==undefined?j.data.result:j.result;process.stdout.write(String(r??JSON.stringify(j.errors||j)))}catch(e){process.stdout.write(s)}})'; }

bash "$V" play || exit 1
for id in "$@"; do
  for try in 1 2; do
    rm -f "$OUT/$id.txt" "$OUT/$id.rgb"
    ev "return await VampireSpawn.Editor.HowtoRecorder.Record(\"$id\", \"$OUT\");" > "$OUT/$id.eval.txt"
    [ -f "$OUT/$id.txt" ] || { cp "$OUT/$id.eval.txt" "$OUT/$id.txt"; echo "FAIL no report from the recorder" >> "$OUT/$id.txt"; }
    # 192-4, 192-5: the first clip of a play session stalls about 8.5 s on one frame; recorded again in the same session it is clean.
    [ "$(grep -c '^FAIL' "$OUT/$id.txt")" = 1 ] && grep -q '^FAIL a frame took' "$OUT/$id.txt" || break
    [ $try = 1 ] && cp "$OUT/$id.txt" "$OUT/$id.first-try.txt"
  done
done
bash "$V" stop >/dev/null

mkdir -p "$HOWTO"
passed=()
for id in "$@"; do
  r="$OUT/$id.txt"
  if [ -s "$OUT/$id.rgb" ]; then
    ROWS=$(grep -q '^rows top-first' "$r" && echo top-first || echo bottom-first) bash "$ROOT/tools/guide/encode.sh" "$OUT/$id.rgb" "$OUT/$id.webm" "$OUT/$id-sheet.png" >> "$r" 2>&1
    rm -f "$OUT/$id.rgb"
  else
    echo "FAIL no frames recorded" >> "$r"
  fi
  grep -q '^FAIL' "$r" && continue
  cp "$OUT/$id.webm" "$HOWTO/$id.webm"
  passed+=("$id")
done

if [ ${#passed[@]} -gt 0 ]; then
  list=$(printf '"%s",' "${passed[@]}")
  ev "UnityEditor.AssetDatabase.Refresh(UnityEditor.ImportAssetOptions.ForceSynchronousImport); var r = new System.Text.StringBuilder(); foreach (var id in new[] { ${list%,} }) { var path = \"Assets/_Project/Resources/Howto/\" + id + \".webm\"; await Wait.ForImport(path, 120000); var c = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Video.VideoClip>(path); r.Append(id).Append(c == null ? \" missing\" : \" import: \" + c.width + \"x\" + c.height + \" frames=\" + c.frameCount + \" fps=\" + c.frameRate + \" audio=\" + c.audioTrackCount).Append('\n'); } return r.ToString();" > "$OUT/import.txt"
  for id in "${passed[@]}"; do
    r="$OUT/$id.txt"
    line=$(grep "^$id " "$OUT/import.txt" | head -1)
    want=$(sed -n 's/^encode: .* expected=\([0-9]*\)$/\1/p' "$r")
    echo "${line#$id }" >> "$r"
    [ "${line#$id }" = "import: 864x486 frames=$want fps=30 audio=0" ] || { echo "FAIL the imported VideoClip is not 864x486, $want frames, 30 fps, silent (removed from Resources)" >> "$r"; rm -f "$HOWTO/$id.webm"; }
  done
fi

status=0
for id in "$@"; do
  if grep -q '^FAIL' "$OUT/$id.txt"; then status=1; echo "FAIL $id"; grep '^FAIL' "$OUT/$id.txt" | sed 's/^/  /'; else echo "PASS $id"; fi
done
exit $status
