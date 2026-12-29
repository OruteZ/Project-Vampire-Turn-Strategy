#!/usr/bin/env bash
# 확인 담당 공용 도구 (.claude/skills/verify-desk/SKILL.md). 한 번에 여러 동작을 쉼표로 잇는다. 하나가 실패하면 거기서 멈춘다:
#   desk.sh 202-49 go 7 , hover 11 8 , shot s7-hover , key Escape , shot after
# 요청의 처음과 끝
#   begin              트리를 요청서의 commit 으로 맞추고, 에디터·컴파일을 보고, 저장·설정·진행을 떠 둔다 (background 로)
#   run <파일.cs>       그 폴더의 스크립트를 돌리고 결과를 찍는다
#   patch              바뀐 파일을 changes.patch 로 (에디터가 저절로 고치는 파일은 빼고 이름만 찍는다)
#   test               EditMode 전체: 통과 수와 실패한 이름·메시지
#   sweep [ONLY]       verify 트리의 스윕 ko·en: 단계 수와 문제 (background 로)
#   end                플레이를 멈추고 설정·진행을 되돌리고 견준다. 트리를 비운다. 에디터는 켜 둔다
#   close              에디터를 닫는다
# 게임 안
#   play [깬 장 수=19] [금화=500] [강화,강화]    플레이를 켠다. 저장은 임시 폴더, 튜토리얼과 새 병종·적 소개 카드 끔
#   camp | go <장> [ko|en] | loc <ko|en> | st   원정 지도 | 장 열기 | 언어 | 진행과 판 상태 한눈에
#   key <Key> | click <x> <y> | hover <x> <y> | park
#   hex <열> <행> | hexhover <열> <행> | look <열> <행>   칸 누르기 | 가리키기 | 카메라 옮기기
#   wait <초> | shot <이름> | sheet <이름> <그림...>        sheet 는 여러 그림을 한 장으로
#   eval '<C#>' | console                       return 이 있는 C# 한 토막 | 오류·경고 수
set -euo pipefail

ID="${1:?사용: desk.sh <id> <명령> [, <명령>...]}"; shift
M="$(dirname "$(git -C "$(dirname "${BASH_SOURCE[0]}")" rev-parse --path-format=absolute --git-common-dir)")"
V="$M/.claude/worktrees/verify"
D="$M/verify-artifacts/_desk/$ID"
[ -f "$D/request.md" ] || { echo "FAIL 요청서가 없다: $D/request.md" >&2; exit 1; }
# 작업 트리가 아니면 git -C 가 메인 트리를 잡아 reset --hard 가 사용자 변경을 지운다.
[ "$(git -C "$V" rev-parse --show-toplevel 2>/dev/null)" = "$V" ] || { echo "FAIL verify 작업 트리가 없다: $V" >&2; exit 1; }
VU="$M/.claude/skills/verify-unity/scripts/vu.sh"
S="$(cygpath -m "$APPDATA/../LocalLow/DefaultCompany/Project Vampire Spawn")"
# 에디터가 저절로 고치는 파일. 요청의 결과가 아니다.
AUTO=('Assets/AddressableAssetsData/link.xml' 'Assets/AddressableAssetsData/link.xml.meta' 'Assets/AddressableAssetsData/Windows/addressables_content_state.bin' 'Assets/_Project/UI/Bar/charge.svg.meta' 'Assets/_Project/UI/Bar/guard.svg.meta')
export VU_PROJECT="$V" VU_ART="$D" VU_WAIT="${VU_WAIT:-1800}"

die() { echo "FAIL $*" >&2; exit 1; }
vu() { bash "$VU" "$@"; }
gv() { git -C "$V" "$@"; }
file() { # 스크립트의 return 값만 찍는다. 오류면 메시지를 보이고 실패한다.
  unity --no-banner command --project-path "$V" script eval --file "$1" --timeout "${2:-180}" --json 2>&1 | py -I -X utf8 -c '
import json, sys
t = sys.stdin.read()
try: j = json.loads(t)
except ValueError: sys.exit("FAIL " + t[-800:])
r = j.get("result", (j.get("data") or {}).get("result"))
e = j.get("errors") or j
if r is None: sys.exit("FAIL " + ((isinstance(e, dict) and e.get("errorDetails")) or json.dumps(e, ensure_ascii=False))[:1500])
print(r)'
}
code() { printf '%s\n' "$1" > "$D/_e.cs"; file "$D/_e.cs"; }
USING='using System.Linq; using UnityEngine; using VampireSpawn.Core; using VampireSpawn.Game; using VampireSpawn.Game.Screens;'

# 값마다 형을 가려 모든 설정을 다룬다. 이름을 적어 두면 새 설정이 빠진다. 에디터의 PlayerPrefs 는 레지스트리에 이름_h해시 로 있다.
PREFS='using System.Linq; using UnityEngine;
PlayerPrefs.Save();
string[] names;
using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Software\\Unity\\UnityEditor\\" + Application.companyName + "\\" + Application.productName))
  names = k.GetValueNames().Select(n => System.Text.RegularExpressions.Regex.Replace(n, "_h\\d+$", "")).Where(n => PlayerPrefs.HasKey(n)).Distinct().OrderBy(n => n, System.StringComparer.Ordinal).ToArray();
System.Func<string, string> B64 = s => System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s));
System.Func<string, string> Row = n => {
  if (PlayerPrefs.GetString(n, "\u0001") != "\u0001") return "s\t" + n + "\t" + B64(PlayerPrefs.GetString(n));
  if (!float.IsNaN(PlayerPrefs.GetFloat(n, float.NaN))) return "f\t" + n + "\t" + PlayerPrefs.GetFloat(n).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
  if (PlayerPrefs.GetInt(n, 1) == PlayerPrefs.GetInt(n, 2)) return "i\t" + n + "\t" + PlayerPrefs.GetInt(n);
  throw new System.Exception("설정의 형을 모른다: " + n);
};'

# 다른 프로젝트에도 .claude/worktrees/verify 가 있어 전체 경로로 견준다. Git Bash 의 grep -iF 는 비정상 종료한다.
launched() { local s; s="$(unity --no-banner status --format tsv --no-header 2>/dev/null | tr '\\' '/')" || true; [[ "${s,,}" == *"${V,,}"* ]]; }
progress() { code "$USING"' var c = App.Campaign; return "클리어 " + Campaign.Stages.Count(s => c.IsCleared(s)) + " 금화 " + c.Gold;'; }
at() { # 칸의 화면 자리 "x y"
  local r; r="$(code "return VampireSpawn.Editor.UiAudit.HexOnScreen($1, $2);")"
  [[ "$r" =~ ^move\ [0-9]+\ [0-9]+$ ]] || die "칸 $1,$2 이 화면에 없다: $r"
  echo "${r#move }"
}
num() { local n; for n in "$@"; do [[ "$n" =~ ^-?[0-9]+([.][0-9]+)?$ ]] || die "숫자가 아니다: $n"; done; }

c_begin() {
  local commit left f
  commit="$(sed -n 's/^commit: *\([0-9a-f]\{7,40\}\).*/\1/p' "$D/request.md" | head -1)"
  [ -n "$commit" ] || die "요청서에 commit 이 없다"
  [ ! -e "$D/prefs.tsv" ] || die "이미 begin 했다 (prefs.tsv 가 있다). 다시 하려면 먼저 end"
  touch "$D/claim"
  if launched; then vu stop >/dev/null 2>&1 || true; fi
  left="$(gv status --porcelain)"
  if [ -n "$left" ]; then echo "트리에 남아 있던 것 (되돌림):"; echo "$left"; gv add -A; gv reset --hard -q; fi
  gv fetch -q origin
  [ -n "$(gv branch -r --contains "$commit" 2>/dev/null)" ] || die "반려: 원격에 없는 커밋 $commit"
  gv checkout -q --detach "$commit"; gv checkout -q -- Packages
  launched || echo "에디터를 켠다 (자리가 없으면 $((VU_WAIT / 60))분까지 기다린다)"
  vu launch | tail -1
  code 'UnityEditor.AssetDatabase.Refresh(); return "refresh";' >/dev/null
  unity --no-banner command --project-path "$V" script recompile --timeout 300 --json >/dev/null || true
  vu doctor
  mkdir -p "$D/saves-before"
  for f in "$S"/*.json "$S"/ended.txt; do [ ! -e "$f" ] || cp "$f" "$D/saves-before/"; done
  ls "$S/playlogs" 2>/dev/null | sort > "$D/playlogs-before.txt"
  code "$PREFS"' return string.Join("\n", names.Select(Row));' > "$D/prefs.part"
  grep -q '	' "$D/prefs.part" || die "설정을 못 떴다"
  mv "$D/prefs.part" "$D/prefs.tsv"
  echo "BEGIN $(gv log -1 --format='%h %s' | cut -c1-80) | 설정 $(wc -l < "$D/prefs.tsv") | 저장 $(ls "$D/saves-before" | wc -l)"
}

c_end() {
  local f n=0
  [ -f "$D/prefs.tsv" ] || die "begin 한 적이 없다"
  vu stop >/dev/null; sleep 2
  # 견주어 같을 때만 끝낸다: 진행(캠페인)도 여기 들어 있다.
  code "$PREFS"'
var want = System.IO.File.ReadAllText("'"$D"'/prefs.tsv").Replace("\r", "").Split((char)10).Where(l => l.Length > 0).ToArray();
var keep = want.Select(l => l.Split((char)9)[1]).ToArray();
foreach (var n in names.Except(keep)) PlayerPrefs.DeleteKey(n);
foreach (var l in want) {
  var p = l.Split((char)9);
  if (p[0] == "s") PlayerPrefs.SetString(p[1], System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(p[2])));
  else if (p[0] == "f") PlayerPrefs.SetFloat(p[1], float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture));
  else PlayerPrefs.SetInt(p[1], int.Parse(p[2]));
}
PlayerPrefs.Save();
var bad = want.Where(l => Row(l.Split((char)9)[1]) != l).Select(l => l.Split((char)9)[1]).ToArray();
if (bad.Length > 0) throw new System.Exception("되돌리지 못한 설정: " + string.Join(", ", bad));
VampireSpawn.Game.SaveSlots.Folder = null;
var slots = System.IO.Path.Combine(Application.temporaryCachePath, "desk-slots");
if (System.IO.Directory.Exists(slots)) System.IO.Directory.Delete(slots, true);
UnityEditor.SceneManagement.EditorSceneManager.OpenScene(UnityEditor.EditorBuildSettings.scenes[0].path);
return "설정 " + want.Length + "개 되돌림";'
  mv "$D/prefs.tsv" "$D/prefs-restored.tsv"
  # 사용자가 그사이 빌드로 두었을 수 있어 저장은 알리기만 하고 덮어쓰지 않는다.
  for f in "$D"/saves-before/*; do [ -e "$f" ] || continue; cmp -s "$f" "$S/$(basename "$f")" || echo "저장이 달라졌다 (그대로 둠): $(basename "$f")"; done
  mkdir -p "$D/playlogs"
  while read -r f; do
    grep -q '"build":"editor"' "$S/playlogs/$f" && mv "$S/playlogs/$f" "$D/playlogs/" && n=$((n + 1)) || true
  done < <(ls "$S/playlogs" 2>/dev/null | sort | comm -13 "$D/playlogs-before.txt" -)
  gv add -A; gv reset --hard -q
  rm -f "$D/_e.cs"
  echo "END 확인 중 생긴 기록 ${n}개를 옮김 | 트리에 남은 변경 $(gv status --porcelain | wc -l)"
}

c_close() {
  launched && vu close
  # 닫힌 뒤에도 자리 파일이 남으면 다음 begin 이 10분을 기다린다.
  launched || rm -f "$(cygpath -u "$LOCALAPPDATA")/unity-editor-slots/$(echo "$V" | tr '[:upper:]' '[:lower:]' | sed 's/[^a-z0-9]/_/g')"
}

c_run() { [ -f "$D/$1" ] || die "없다: $D/$1"; file "$D/$1" 300; }

c_patch() {
  local a ex=()
  for a in "${AUTO[@]}"; do ex+=(":(exclude)$a"); done
  gv add -A
  gv diff --cached --binary -- . "${ex[@]}" > "$D/changes.patch"
  echo "patch 에 든 것:"; gv diff --cached --name-only -- . "${ex[@]}" | sed 's/^/  /'
  echo "뺀 것:"; gv diff --cached --name-only -- "${AUTO[@]}" | sed 's/^/  /'
  gv reset -q
  [ -s "$D/changes.patch" ] || rm "$D/changes.patch"
}

c_test() {
  vu test editor > "$D/test.log" 2>&1 || true
  py -I -X utf8 - "$D/test-editor.json" <<'E'
import json, sys
j = json.load(open(sys.argv[1], encoding="utf-8-sig")); j = j.get("data") or j
print(j["Summary"])
bad = [r for r in j["Results"] if r["Status"] not in ("Passed", "Skipped")]
for r in bad: print("FAIL", r["FullName"], "|", (r.get("Message") or "")[:400])
sys.exit(1 if bad else 0)
E
}

c_sweep() {
  local L log bad=0
  for L in ko en; do
    log="$D/sweep-$L.log"
    VU_ART="$D/sweep-$L" LOCALE="$L" ONLY="${1:-}" bash "$V/tools/ui-audit/sweep.sh" > "$log" 2>&1 || bad=1
    echo "sweep-$L: 단계 $(grep -c 'issues=' "$log" || true), 문제 있는 단계 $(grep 'issues=' "$log" | grep -vc 'issues=0' || true) | $(tail -1 "$log")"
    grep 'issues=' "$log" | grep -v 'issues=0' || true
  done
  return $bad
}

c_play() {
  local n="${1:-19}" gold="${2:-500}" ups="${3:-}"
  num "$n" "$gold"; [[ "$ups" =~ ^[A-Za-z0-9_,]*$ ]] || die "강화 id: $ups"
  [ -f "$D/prefs.tsv" ] || die "먼저 begin (설정과 진행을 떠 두어야 한다)"
  vu play; sleep 4
  code "$USING"'
SaveSlots.Folder = System.IO.Path.Combine(Application.temporaryCachePath, "desk-slots"); System.IO.Directory.CreateDirectory(SaveSlots.Folder);
GameSettings.Guide = false;
var ups = "'"$ups"'".Split((char)44).Where(u => u.Length > 0).ToArray();
var unknown = ups.Where(u => !GameData.Upgrades.Any(x => x.Id == u)).ToArray();
if (unknown.Length > 0) throw new System.Exception("모르는 강화: " + string.Join(", ", unknown));
System.Func<System.Collections.Generic.IEnumerable<string>, string> Map = ids => "{" + string.Join(",", ids.Select(i => "\"" + i + "\":true")) + "}";
var json = "{\"gold\":'"$gold"',\"cleared\":" + Map(Campaign.Stages.Take('"$n"').Select(s => s.Id)) + ",\"bonus\":{},\"ups\":" + Map(ups) + ",\"seen\":" + Map(Campaign.Stages.SelectMany((_, i) => Campaign.NewRules(i)).Distinct()) + "}";
typeof(App).GetProperty("Campaign").GetSetMethod(true).Invoke(null, new object[] { Campaign.Parse(json) });
return "play";' >/dev/null
  progress
}

c_loc() { [[ "${1:-}" =~ ^(ko|en)$ ]] || die "ko 나 en"; code 'using UnityEngine.Localization.Settings; LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale("'"$1"'"); return "'"$1"'";'; }
c_camp() { code "$USING"' App.GoCamp(CampNav.FromMenu(App.Campaign, null)); return "camp";'; sleep 6; }
c_go() {
  num "$1"; [ -z "${2:-}" ] || c_loc "$2" >/dev/null
  code "$USING"' App.GoBattle(Campaign.Stages['"$1"' - 1], false); return "'"$1"'장";'
  # 처음 카메라가 판을 훑고 멈추기까지 약 6초.
  sleep 8
}
c_st() {
  progress
  code "$USING"' var f = Object.FindFirstObjectByType<BattleFlow>();
if (f == null) return "씬 " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
var b = f.input.Session.Battle; var sel = f.input.Session.SelectedUnit;
return b.Stage.Id + " " + b.Phase + " 턴 " + b.Turn + " 고름 " + (sel == null ? "-" : sel.Id.ToString()) + "\n" + string.Join("\n", b.Units.Select(u => u.Side + " " + u.Id + " " + u.Kind + " @" + u.Pos.Col + "," + u.Pos.Row + " hp " + u.Hp + (u.Asleep ? " 잠" : "")));'
}

c_key() { vu key "$1" down >/dev/null; sleep 0.4; vu key "$1" up >/dev/null; sleep 0.8; }
c_hover() { num "$1" "$2"; vu click "$1" "$2" move >/dev/null; sleep 0.3; vu click "$1" "$2" move >/dev/null; sleep 0.8; }
c_click() { num "$1" "$2"; vu click "$1" "$2" move >/dev/null; sleep 0.3; vu click "$1" "$2" down >/dev/null; sleep 0.3; vu click "$1" "$2" up >/dev/null; sleep 1.2; }
c_park() { c_hover 1900 100; }
c_hex() { local p; num "$1" "$2"; p="$(at "$1" "$2")"; c_click $p; }
c_hexhover() { local p; num "$1" "$2"; p="$(at "$1" "$2")"; c_hover $p; }
c_look() { num "$1" "$2"; code "$USING"' Object.FindFirstObjectByType<BattleFlow>().input.battle.LookAt(new Hex('"$1, $2"')); return "look";' >/dev/null; sleep 1.5; }
c_wait() { num "$1"; sleep "$1"; }
c_shot() { [[ "$1" =~ ^[A-Za-z0-9_-]+$ ]] || die "그림 이름: $1"; vu shot "$1"; }
c_eval() { code "$1"; }
c_console() { vu console warn 200 >/dev/null; vu console error 50 | py -I -X utf8 -c 'import json,sys; j=json.load(sys.stdin); print((j.get("data") or j)["counts"])'; }
c_sheet() {
  local out="$1"; shift
  [[ "$out" =~ ^[A-Za-z0-9_-]+$ ]] || die "그림 이름: $out"
  (cd "$D" && py -I -X utf8 - "$out" "$@" <<'E'
import sys
from PIL import Image
out, names = sys.argv[1], sys.argv[2:]
ims = [Image.open(n + ".png").convert("RGB").resize((640, 360)) for n in names]
page = Image.new("RGB", (1280, 360 * ((len(ims) + 1) // 2)))
for i, im in enumerate(ims): page.paste(im, (i % 2 * 640, i // 2 * 360))
page.save(out + ".png")
E
  ) && echo "$D/$out.png"
}

KNOWN=' begin run patch test sweep end close play camp go loc st key click hover park hex hexhover look wait shot sheet eval console '
step() {
  [ $# -gt 0 ] || die "빈 명령"
  local c="$1"; shift
  "c_$c" "$@"
}

# 시작하기 전에 이름을 모두 본다: 중간에 오타로 멈추면 게임이 어중간한 자리에 남는다.
first=1
for a in "$@"; do
  if [ "$first" = 1 ]; then [[ "$KNOWN" == *" $a "* ]] || die "모르는 명령 '$a'"; fi
  [ "$a" = , ] && first=1 || first=0
done
[ $# -gt 0 ] || die "명령이 없다"
args=()
for a in "$@"; do
  if [ "$a" = , ]; then step "${args[@]}"; args=(); else args+=("$a"); fi
done
step "${args[@]}"
