# Split move

On the player turn an ally spends its move in as many parts as it likes: a move of 3 can go 2 hexes, then 1 (docs/systems/turn.md 2, #163). After each part the unit stays selected and the move cells show only what is left. An attack, skill or wait ends its movement even with steps left. Each part is undone on its own with Z.

## Sub-features

- Part of the move spent: `MovedDist` grows, `Moved` stays false, fewer move cells.
- All spent: `Moved` true, no move cells, the action bar's move slot is dim; the unit can still act.
- Acted with steps left: `Moved` true.
- Path preview: hovering a move cell draws the way there (ui-style.md 8-2); `Session.MovePath(hex)` is the rule and returns null off a move cell. Hover with `$V click <x> <y> move`, then `$V shot`.

## How to get to it (user POV)

Start a battle with a scout (move 3), click it, click a hex two steps away, then a hex next to it.

## Driving it with vu.sh

Chapter 8 (stage index 7) with a scout placed at 5,8 (id 8). It walks to 5,6, then 6,6.

```bash
$V play
$V eval 'var S = System.Linq.Enumerable.ElementAt(VampireSpawn.Core.Campaign.Stages, 7); VampireSpawn.Game.Screens.App.GoBattle(S, false, new[]{ new VampireSpawn.Core.Placement("scout",5,8), new VampireSpawn.Core.Placement("pspear",6,8) }, true); return 1;'   # setup
$V eval 'return VampireSpawn.Editor.UiAudit.HexOnScreen(5,8);'   # "move x y", then 5,6 and 6,6
$V click <x> <y> down; sleep 0.3; $V click <x> <y> up               # select, then the same for each move hex
$V eval 'var s = UnityEngine.Object.FindFirstObjectByType<VampireSpawn.Game.Screens.BattleFlow>().input.Session; var u = s.Battle.Find(8); return u.Pos + " dist=" + u.MovedDist + " moved=" + u.Moved + " cells=" + (s.Battle.Reach(u).Count - 1);'
$V shot split-move
```

After 5,6: `dist=2 moved=False cells=5`. After 6,6: `dist=3 moved=True cells=0`.

## Gotchas

- `HexOnScreen` must be read again after each walk; wait about 2 s for the walk before the next click.
- The rule has EditMode tests: `$V test editor SplitMoveTests`.
