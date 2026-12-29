#!/usr/bin/env bash
# Every screen at every aspect ratio: UiAudit report + screenshot into verify-artifacts/$VU_RUN/. Usage: VU_RUN=<id> [LOCALE=en] [ONLY=1-menu] bash tools/ui-audit/sweep.sh
set -u
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
export VU_PROJECT="${VU_PROJECT:-$ROOT}"
V="$ROOT/.claude/skills/verify-unity/scripts/vu.sh"
OUT="${VU_ART:-$ROOT/verify-artifacts/${VU_RUN:?set VU_RUN}}"
mkdir -p "$OUT"
REPORT="$OUT/audit.txt"
: > "$REPORT"

ev() { unity --no-banner command --project-path "$VU_PROJECT" script eval --code "$1" --json | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>{const j=JSON.parse(s);const r=j.data&&j.data.result!==undefined?j.data.result:j.result;process.stdout.write(String(r??JSON.stringify(j.errors||j)))})'; }

APP='var F=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance; var c=VampireSpawn.Game.Screens.App.Campaign; var all = new VampireSpawn.Core.Campaign(); foreach (var st in VampireSpawn.Core.Campaign.Stages) all.Finish(st, true, false); System.Func<VampireSpawn.Core.CampInput[], VampireSpawn.Core.CampNav> camp = xs => { var n = VampireSpawn.Core.CampNav.FromMenu(all, null); foreach (var x in xs) n = n.Step(all, x).next; return n; };'
BF='var F=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance; var bf=UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.BattleFlow>(); var T=typeof(VampireSpawn.Game.Screens.BattleFlow);'
PICK='VampireSpawn.Core.CampInput.Pick'
# A waiting reinforcement's card length: its trigger condition plus its note (#129). The sweep hovers the longest one.
WAVE='System.Func<VampireSpawn.Core.Stage, VampireSpawn.Core.Placement, int> W = (st, p) => { if (p.Wave == null) return -1; var t = st.Triggers == null ? null : System.Linq.Enumerable.FirstOrDefault(st.Triggers, x => x.Id == p.Wave); return (t == null ? "" : VampireSpawn.Game.Loc.Text(t.Condition) ?? "").Length + (VampireSpawn.Game.Loc.Text(VampireSpawn.Core.GameData.Minion(p.Kind).Note) ?? "").Length; };'
# Rule cards (docs/ui/rule-cards.md): 2z shows them longest line first on stage 1's deploy, and 3-deploy closes them without marking them seen.
CARDS='var LONGEST = System.Linq.Enumerable.OrderByDescending(System.Linq.Enumerable.SelectMany(System.Linq.Enumerable.Range(0, VampireSpawn.Core.Campaign.Stages.Length), VampireSpawn.Core.Campaign.NewRules), id => VampireSpawn.Game.Screens.BattleScreen.Card(id).Line.Length);'
# Tutorial (docs/ui/tutorial.md 9): no window opens by itself in the sweep (HowtoWindow.HasClip is off for the whole run); 8f shows the window whose longest numbered line
# is longest in the sweep's language (8f2: as the first of two pages, with the next button and the page count), 8g the longest guide line under the goal box, then on a deploy with all 14 unit types so the roster runs up to the line.
HOWTO='System.Func<VampireSpawn.Core.Moment, string, int> HL = (m, part) => VampireSpawn.Game.Screens.HowtoWindow.Text(m, part).Length; var LONGWIN = System.Linq.Enumerable.First(System.Linq.Enumerable.OrderByDescending(VampireSpawn.Core.Guide.All, m => System.Math.Max(HL(m, "1"), System.Math.Max(HL(m, "2"), HL(m, "3"))))).Id; var LONGNOW = System.Linq.Enumerable.First(System.Linq.Enumerable.OrderByDescending(VampireSpawn.Core.Guide.All, m => HL(m, "now"))).Id;'
# Save windows and the menu's continue row (battle-hud.md 6-5, main-menu.md 5-1, 14): every slot holds the stage with the longest "label · title" in the sweep's language,
# written to a scratch folder so the player's own saves stay untouched; the folder goes back before the sweep stops.
FOLDER='var SF = VampireSpawn.Game.SaveSlots.Folder = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "ui-audit-slots"); System.IO.Directory.CreateDirectory(SF);'
SLOTS="$FOLDER"' var LS =System.Linq.Enumerable.First(System.Linq.Enumerable.OrderByDescending(VampireSpawn.Core.GameData.Stages, st => (VampireSpawn.Game.Loc.Text(st.Label) + VampireSpawn.Game.Loc.Text(st.Title)).Length)); string[] STEPS = { "deploy", "reinforce", "player" }; for (var i = 0; i < VampireSpawn.Game.SaveSlots.Count; i++) VampireSpawn.Game.SaveSlots.Write(i, new VampireSpawn.Game.SlotFile { savedAt = System.DateTime.UtcNow.AddMinutes(-i).ToString("o"), step = STEPS[i % 3], turn = 12, battle = new VampireSpawn.Core.BattleSave { stage = LS.Id } });'
# Camp states are stepped on a fully cleared campaign so L2 opens on any stage (#48 keeps locked stages out of L2); the screen still draws the real save.
# A fully cleared campaign opens on the castle face (next stage = 20), so 2a steps once to the road face.
# The order sheet's tight stages (stage-select.md 3-2): 1 unlocks two units, 4 has the longest English foe names, 20 has four numbers and eight foe kinds.
# Each screen is its own scene (docs/dev/scene-split.md); a step loads it and the next eval finds its flow. Battle steps run in order after 3-deploy.
declare -A SCREENS=(
  [1-menu]="$SLOTS VampireSpawn.Game.Screens.App.GoMenu(); return 1;"
  [1b-menu-load]="$SLOTS UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.MenuFlow>().ShowLoad(true); return 1;"
  [1c-menu-reset]="var menu = UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.MenuFlow>(); menu.ShowLoad(false); menu.AskReset(true); return 1;"
  [1d-menu-settings]="UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.MenuFlow>().AskReset(false); return 1;"
  [2a-camp-l1]="$APP VampireSpawn.Game.Screens.App.GoCamp(camp(new[]{ VampireSpawn.Core.CampInput.Of(VampireSpawn.Core.CampKey.Face, 0f) })); return 1;"
  [2g-camp-l1-castle]="$APP VampireSpawn.Game.Screens.App.GoCamp(camp(new VampireSpawn.Core.CampInput[0])); return 1;"
  [2b-camp-l2-s1]="$APP VampireSpawn.Game.Screens.App.GoCamp(camp(new[]{ $PICK(0, 0f) })); return 1;"
  [2c-camp-l2-s4]="$APP VampireSpawn.Game.Screens.App.GoCamp(camp(new[]{ $PICK(3, 0f) })); return 1;"
  [2d-camp-l2-s10]="$APP VampireSpawn.Game.Screens.App.GoCamp(camp(new[]{ $PICK(9, 0f) })); return 1;"
  [2d2-camp-l2-s15]="$APP VampireSpawn.Game.Screens.App.GoCamp(camp(new[]{ $PICK(14, 0f) })); return 1;"
  [2d3-camp-l2-s20]="$APP VampireSpawn.Game.Screens.App.GoCamp(camp(new[]{ $PICK(19, 0f) })); return 1;"
  [2e-camp-l3]="$APP VampireSpawn.Game.Screens.App.GoCamp(camp(new[]{ $PICK(0, 0f), VampireSpawn.Core.CampInput.Of(VampireSpawn.Core.CampKey.Barracks, 0f) })); return 1;"
  [2e2-detail-kind]="UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.CampFlow>().ShowDetail(VampireSpawn.Core.GameData.Types[0].Key); return 1;"
  [2f-camp-l3-buy]="$APP var up = UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.CampFlow>(); if (up == null || up.Nav.BuyArmed == null) VampireSpawn.Game.Screens.App.GoCamp(camp(new[]{ $PICK(0, 0f), VampireSpawn.Core.CampInput.Of(VampireSpawn.Core.CampKey.Barracks, 0f), VampireSpawn.Core.CampInput.Buy(VampireSpawn.Core.GameData.Upgrades[0].Id, 0f) })); return 1;"
  [2h-camp-menu]="$SLOTS UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.CampFlow>().Menu.Show(); return 1;"
  [2h2-camp-menu-load]="$APP $SLOTS VampireSpawn.Game.SaveSlots.Write(1, all); UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.CampFlow>().Menu.Show(saves: VampireSpawn.Game.Screens.SlotWindow.Load); return 1;"
  [2h3-camp-menu-ask]="$APP var m = UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.CampFlow>().Menu; m.GetType().GetMethod(\"PressSlot\",F).Invoke(m,new object[]{1}); return 1;"
  [2z-cards]="$BF $CARDS var s0 = VampireSpawn.Core.Campaign.Stages[0]; if (bf == null || bf.input.Session.Battle.Stage.Id != s0.Id || bf.input.Session.Battle.Phase != VampireSpawn.Core.Phase.Deploy) { VampireSpawn.Game.Screens.App.GoBattle(s0, false); return 1; } bf.ShowCards(LONGEST); return 1;"
  [3-deploy]="$BF var s0 = VampireSpawn.Core.Campaign.Stages[0]; if (bf == null || bf.input.Session.Battle.Stage.Id != s0.Id) { VampireSpawn.Game.Screens.App.GoBattle(s0, false); return 1; } bf.ShowCards(new string[0]); return 1;"
  [4-turn]="$BF bf.input.Run(s=>s.UseSample()); bf.input.Run(s=>s.Start()); var u=System.Linq.Enumerable.First(bf.input.Session.Battle.Allies); bf.input.Run(s=>s.Click(u.Pos)); return 1;"
  [4b-detail-ally]="$BF bf.ShowDetail(bf.input.Session.SelectedUnit.Id); return 1;"
  [5-rules]="$BF ((VampireSpawn.Game.Screens.UnitDetail)T.GetField(\"detail\",F).GetValue(bf)).Close(); T.GetField(\"rulesOpen\",F).SetValue(bf,true); T.GetMethod(\"RenderBattle\",F).Invoke(bf,null); return 1;"
  [5b-menu]="$BF T.GetField(\"rulesOpen\",F).SetValue(bf,false); T.GetField(\"menuOpen\",F).SetValue(bf,true); T.GetMethod(\"RenderBattle\",F).Invoke(bf,null); return 1;"
  [5b-menu-ask]="$BF T.GetField(\"asking\",F).SetValue(bf,VampireSpawn.Game.Screens.Ask.Restart); T.GetMethod(\"RenderBattle\",F).Invoke(bf,null); return 1;"
  [5c-save]="$BF $SLOTS bf.ShowSlots(VampireSpawn.Game.Screens.SlotWindow.Save); return 1;"
  [5c-save-ask-overwrite]="$BF T.GetMethod(\"PressSlot\",F).Invoke(bf,new object[]{1}); return 1;"
  [5d-load]="$BF bf.ShowSlots(VampireSpawn.Game.Screens.SlotWindow.Load); return 1;"
  [5e-settings]="$BF bf.ShowSlots(VampireSpawn.Game.Screens.SlotWindow.Closed); T.GetField(\"settingsOpen\",F).SetValue(bf,true); T.GetMethod(\"RenderBattle\",F).Invoke(bf,null); return 1;"
  [6-log]="$BF T.GetMethod(\"CloseMenu\",F).Invoke(bf,null); T.GetField(\"logOpen\",F).SetValue(bf,true); T.GetMethod(\"RenderBattle\",F).Invoke(bf,null); return 1;"
  [8a-wave]="$WAVE var best = System.Linq.Enumerable.First(System.Linq.Enumerable.OrderByDescending(VampireSpawn.Core.Campaign.Stages, st => System.Linq.Enumerable.Max(System.Linq.Enumerable.Append(System.Linq.Enumerable.Select(st.Enemies, p => W(st, p)), -1)))); VampireSpawn.Game.Screens.App.GoBattle(best, false); return 1;"
  [8b-arrival]="$BF $WAVE bf.ShowCards(new string[0]); var b = bf.input.Session.Battle; if (b.Phase == VampireSpawn.Core.Phase.Deploy) { bf.input.Run(s=>s.UseSample()); bf.input.Run(s=>s.Start()); } var p = System.Linq.Enumerable.First(System.Linq.Enumerable.OrderByDescending(b.Pending, x => W(b.Stage, x))); return VampireSpawn.Editor.UiAudit.HexOnScreen(p.Col, p.Row);"
  [8c-enemy]="$BF var u = System.Linq.Enumerable.First(System.Linq.Enumerable.OrderByDescending(System.Linq.Enumerable.Where(bf.input.Session.Battle.Units, x => x.Side == VampireSpawn.Core.Side.Enemy), x => x.Pos.Row)); return VampireSpawn.Editor.UiAudit.HexOnScreen(u.Pos.Col, u.Pos.Row);"
  [8d-detail-enemy]="$BF var b = bf.input.Session.Battle; bf.ShowDetail((b.Vampire ?? System.Linq.Enumerable.First(b.Enemies)).Id); return 1;"
  [8e-tile]="$BF ((VampireSpawn.Game.Screens.UnitDetail)T.GetField(\"detail\",F).GetValue(bf)).Close(); var b = bf.input.Session.Battle; var L = System.Linq.Enumerable.Where(b.Board.Cells, c => b.UnitAt(c) == null && b.CorpseAt(c) == null && !System.Linq.Enumerable.Any(b.Pending, p => p.Col == c.Col && p.Row == c.Row) && !System.Linq.Enumerable.Any(b.Upcoming, r => System.Linq.Enumerable.Contains(r.Hexes, c))); var h = System.Linq.Enumerable.First(System.Linq.Enumerable.OrderByDescending(L, c => System.Linq.Enumerable.Sum(VampireSpawn.Game.Screens.BattleScreen.TileTerms(b, c), t => t.Name.Length + t.Desc.Length))); return VampireSpawn.Editor.UiAudit.HexOnScreen(h.Col, h.Row);"
  [8f-guide]="$BF $HOWTO bf.ShowHowto(new[] { LONGWIN }, null); return 1;"
  [8f2-guide-pages]="$BF $HOWTO bf.ShowHowto(new[] { LONGWIN, LONGNOW }, null); return 1;"
  [8g-guide-now]="$BF $HOWTO bf.ShowHowto(null, LONGNOW); return 1;"
  [8g-guide-now-deploy]="$BF $HOWTO var all = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(VampireSpawn.Core.GameData.Types, t => t.Key)); var b = bf == null ? null : bf.input.Session.Battle; if (b == null || b.Phase != VampireSpawn.Core.Phase.Deploy || b.Kinds.Length != all.Length) { VampireSpawn.Game.Screens.App.GoBattle(new VampireSpawn.Core.Battle(VampireSpawn.Core.Campaign.Stages[0], null, null, all), default(VampireSpawn.Core.Message)); return 1; } bf.ShowHowto(null, LONGNOW); return 1;"
  [7-over]="$BF T.GetField(\"logOpen\",F).SetValue(bf,false); T.GetMethod(\"Finish\",F).Invoke(bf,null); return 1;"
)
# Confirm windows (battle-hud.md 6-6) sit on what was up before them: 5b-menu-ask over the menu's list (Restart, the longest warning), 5c-save-ask-overwrite over the full save window;
# the step after each (5c-save, 5d-load) reopens its window, which drops the ask. Names extend the step before so any sort collation keeps the order.
# 8e hovers the free cell with the longest tile card (battle-hud.md 3-10) on the 8a stage.
# Hover cards exist only under the pointer: these steps return "move x y", the sweep moves the pointer there and checks the card appeared.
# A resize lands a frame or more late, so a hover can miss; these steps are safe to rerun and get 3 tries. A scene can take longer than a try, so 2f and 2z load theirs only once.
# The detail window steps (docs/ui/unit-detail.md) must show the window, or they checked the screen behind it.
declare -A EXPECT=([1b-menu-load]="Slots " [1c-menu-reset]="Ask " [1d-menu-settings]="Settings" [2f-camp-l3-buy]="Ask " [2h-camp-menu]="List" [2h2-camp-menu-load]="Slots " [2h3-camp-menu-ask]="Ask " [5-rules]="Rules" [5b-menu]="List" [5b-menu-ask]="Ask " [5c-save]="Slots " [5c-save-ask-overwrite]="Ask " [5d-load]="Slots " [5e-settings]="Settings" [2z-cards]="Card " [8b-arrival]="Arrival " [8c-enemy]="Panel " [2e2-detail-kind]="Detail " [4b-detail-ally]="Detail " [8d-detail-enemy]="Detail " [8e-tile]="Tile " [8f-guide]="Howto " [8f2-guide-pages]="Howto " [8g-guide-now]="Line " [8g-guide-now-deploy]="Line ")
SIZES="${SIZES:-1920x1080 1280x720 1920x1200 1440x1080 1280x1024 2560x1080}"

bash "$V" play >/dev/null || exit 1
# The scratch folder is set before any step runs, so 7-over writes its battle's end (main-menu.md 5-1) there and not beside the player's saves.
# Movements (ui-style.md 12) are over in a frame, however long a scene took to load.
ev "$FOLDER UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale = UnityEngine.Localization.Settings.LocalizationSettings.AvailableLocales.GetLocale(\"${LOCALE:-ko}\"); VampireSpawn.Game.Screens.HowtoWindow.HasClip = _ => false; VampireSpawn.Game.Screens.Motion.Speed = 100f; return 1;" >/dev/null
sleep 1
for size in $SIZES; do
  w=${size%x*}; h=${size#*x}
  ev "return VampireSpawn.Editor.UiAudit.Resize($w,$h);" >/dev/null
  sleep 1
  for key in $(printf '%s\n' "${!SCREENS[@]}" | sort | grep -E "${ONLY:-.}"); do
    for try in 1 2 3; do
      read -r act x y <<<"$(ev "${SCREENS[$key]}")"
      [ "$act" = move ] && bash "$V" click "$x" "$y" move >/dev/null
      sleep 1
      [ -z "${EXPECT[$key]:-}" ] && break
      card=$(ev "return VampireSpawn.Editor.UiAudit.Has(\"${EXPECT[$key]}\") ? 1 : 0;")
      [ "$card" = 1 ] && break
    done
    # A step that hovers must show its card, or the sweep checked nothing.
    if [ -n "${EXPECT[$key]:-}" ] && [ "$card" != 1 ]; then
      printf '## %s %s\n%s issues=1\nno-card\t%s\thover did not open the card\n\n' "$key" "$size" "$size" "${EXPECT[$key]}" >> "$REPORT"; continue
    fi
    # A fresh battle opens with the start camera sweep (BattleCamera); the board is framed only after it settles (~6 s).
    case "$key" in 2z-cards|3-deploy|8a-wave|8g-guide-now-deploy|7-over) sleep 6;; esac
    { echo "## $key $size"; ev "return VampireSpawn.Editor.UiAudit.Report();"; echo; } >> "$REPORT"
    bash "$V" shot "$key-$size" "$w" "$h" >/dev/null
  done
done
ev "VampireSpawn.Game.SaveSlots.Folder = null; VampireSpawn.Game.Screens.Motion.Speed = 1f; return 1;" >/dev/null
bash "$V" stop >/dev/null
grep -c $'\t' "$REPORT" | xargs echo "total issue lines:"
grep '^## \|issues=' "$REPORT" | paste - - | awk '{print $2, $3, $5}'
[ "$(grep -c $'\t' "$REPORT")" -eq 0 ] || { echo "FAIL: layout issues in $REPORT"; exit 1; }
echo "PASS: no layout issues"
