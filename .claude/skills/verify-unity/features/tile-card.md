# Tile info card

Hovering a cell that has something to explain (hold point, destination, closed door, trigger cell, trap, light, rough ground, wall, gap) shows a card beside the pointer (it trails the pointer and flips to stay on screen, #179; cells whose only row is light stay at the bottom right) with one row per thing: icon, coloured name, one-line rule (docs/ui/battle-hud.md 3-10, #156). Plain ground and the deploy zone show nothing. Another bottom-right card (enemy, corpse, waiting reinforcement, ally zone, mend target) wins; in deploy the hovered tile wins over the inspected unit.

## Sub-features

- Rows come from `BattleScreen.TileTerms(battle, hex)`, in the spec table's order.
- The card is the hover-layer element named `Tile <col>,<row>`.

## How to get to it (user POV)

In any battle, move the pointer over a wall, a bonfire or a marked cell.

## Driving it with vu.sh

Chapter 4 (stage index 3): wall 2/7, bonfire 4/3.

```bash
$V play
$V eval 'VampireSpawn.Game.Screens.App.GoBattle(System.Linq.Enumerable.ElementAt(VampireSpawn.Core.Campaign.Stages, 3), false, System.Linq.Enumerable.ElementAt(VampireSpawn.Core.Campaign.Stages, 3).Sample, true); return 1;'   # setup
$V eval 'return VampireSpawn.Editor.UiAudit.HexOnScreen(2,7);'   # "move x y"
$V click <x> <y> move
$V eval 'return VampireSpawn.Editor.UiAudit.Has("Tile ");'       # True
$V shot tile-wall
```

## Gotchas

- The rows have EditMode tests: `$V test editor TileTermsTests`.
- The sweep step `8e-tile` hovers the free cell with the longest card on the 8a stage.
