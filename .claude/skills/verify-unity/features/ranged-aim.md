# Ranged aim arrow

With a ranged ally (range 2 or more) selected on the player turn, hovering an enemy draws a curved arrow from the ally to that enemy (docs/art/ui-style.md 8-6). If the shot cannot be taken from where the ally stands the arrow is dim with a red X, and a pill above the action bar says why (#156): a `#` wall on the line stops the arrow on that wall with the X there and no head ("벽이 사선을 막는다"); a sleeping vampire draws the whole arrow with the X at its middle ("관 속 · 아직 공격할 수 없다"); out of range draws the whole dim arrow with no X ("사거리 밖 · 거리 n / 사거리 m"). Melee allies, empty cells and allies show no arrow.

## Sub-features

- Clear shot: `enemy` arrow, no X, damage preview on the target.
- Blocked shot: dim arrow with X. Wall: `AimStopped` true, X on the wall. Asleep: X mid-curve. Out of range: dim arrow, `AimCrossed` false. The pill is the hover-layer Label with class `aim`.
- No arrow: melee ally selected, or execute/mend/trap mode, or the ally already acted.
- Range outline (#156): while a ranged ally is selected and can still act, the `AttackRange` object (a `RegionOutline`) traces every cell within its range, red and flowing like the bonfire outline. Its mesh has 0 vertices otherwise; `Session.RangeCells()` is the rule.

## How to get to it (user POV)

Start a battle, select an archer, move the pointer over an enemy.

## Driving it with vu.sh

Stage index 3 (chapter 4) with its sample formation covers every case at the first player turn: archer at 4/9 → skeleton 3/6 is clear, peasant archer at 1/8 → skeleton 3/6 is wall-blocked (wall 2/7), peasant archer → skeleton 3/4 is out of range (5 / 3), archer → the sleeping vampire is blocked, sword at 3/8 shows nothing.

```bash
$V play
$V eval 'VampireSpawn.Game.Screens.App.GoBattle(System.Linq.Enumerable.ElementAt(VampireSpawn.Core.Campaign.Stages, 3), false, System.Linq.Enumerable.ElementAt(VampireSpawn.Core.Campaign.Stages, 3).Sample, true)'   # setup
$V eval 'VampireSpawn.Editor.UiAudit.HexOnScreen(4,9)'        # "move x y" for a hex
$V click <x> <y> down; sleep 0.3; $V click <x> <y> up             # select the archer
$V click <x> <y> move                                              # hover the enemy
$V eval 'UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.BattleFlow>().input.overlay.AimShown + " " + UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.BattleFlow>().input.overlay.AimCrossed + " " + UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.BattleFlow>().input.overlay.AimStopped'
$V shot ranged-aim-clear
```

## Gotchas

- Board clicks read `isPressed` edges, so select with `down` … `up`, not a one-frame `click`.
- The arc bulges across the chord on screen, so it is rebuilt every frame in `OverlayView.LateUpdate`; a screenshot right after a camera turn already shows the new shape.
- The rule (`BattleSession.AimAt`) has EditMode tests: `$V test editor AimTests`.
