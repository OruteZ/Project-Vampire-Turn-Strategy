using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VampireSpawn.Core
{
    // #113: a text seat at the battle, so an agent can play a stage turn by turn the way a person would (docs/dev/stage-tools.md).
    // script eval: StageConsole.New("s6"), StageConsole.Do("m 12 3,4; a 12 30; end"), StageConsole.State(), StageConsole.Threat().
    public static class StageConsole
    {
        public static Battle B;

        public static string New(string stage, string formation = null)
        {
            var s = GameData.Stages.First(x => x.Id == stage);
            B = new Battle(s, null, formation == null ? null : Formation(formation));
            return State();
        }

        // "kind@c,r kind@c,r"
        public static Placement[] Formation(string s) => s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(p =>
        {
            var a = p.Split('@'); var h = ParseHex(a[1]);
            return new Placement(a[0], h.Col, h.Row);
        }).ToArray();

        static Hex ParseHex(string s) { var a = s.Split(','); return new Hex(int.Parse(a[0]), int.Parse(a[1])); }

        // m id c,r | a id target | x id target | b id corpse | h id target | w id | t id c,r | l id c,r (lamp) | g id c,r (mound) | u id c,r (use a prop) | s id other (swap) | v id target (silver) | p kind c,r | r id (recall) | go | end
        public static string Do(string commands)
        {
            var sb = new StringBuilder();
            foreach (var raw in commands.Split(';'))
            {
                var c = raw.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (c.Length == 0) continue;
                CommandResult r;
                switch (c[0])
                {
                    case "m": r = B.Move(int.Parse(c[1]), ParseHex(c[2])); break;
                    case "a": r = B.Attack(int.Parse(c[1]), int.Parse(c[2])); break;
                    case "x": r = B.Execute(int.Parse(c[1]), int.Parse(c[2])); break;
                    case "b": r = B.Bury(int.Parse(c[1]), int.Parse(c[2])); break;
                    case "h": r = B.Mend(int.Parse(c[1]), int.Parse(c[2])); break;
                    case "w": r = B.Wait(int.Parse(c[1])); break;
                    case "t": r = B.SetTrap(int.Parse(c[1]), ParseHex(c[2])); break;
                    case "s": r = B.Swap(int.Parse(c[1]), int.Parse(c[2])); break;
                    case "l": r = B.SetLamp(int.Parse(c[1]), ParseHex(c[2])); break;
                    case "g": r = B.HeapMound(int.Parse(c[1]), ParseHex(c[2])); break;
                    case "u": r = B.Use(int.Parse(c[1]), ParseHex(c[2])); break;
                    case "v": r = B.UseSilver(int.Parse(c[1]), int.Parse(c[2])); break;
                    case "p": r = B.Place(c[1], ParseHex(c[2])); break;
                    case "r": r = B.Recall(int.Parse(c[1])); break;
                    case "go": r = B.Start(); break;
                    case "end": r = B.EndTurn(); break;
                    default: sb.Append("? ").Append(raw).Append('\n'); continue;
                }
                sb.Append(raw.Trim()).Append(" -> ").Append(r.Ok ? "ok" : "NO " + r.Reason).Append('\n');
                if (!r.Ok) break;
                foreach (var e in r.Events)
                    if (e.Kind == BattleEventKind.Log) sb.Append("   ").Append(e.Text).Append('\n');
            }
            return sb.Append(Units()).ToString();
        }

        public static string State() => Head() + Map() + Units();

        static string Head()
        {
            var s = B.Stage;
            var sb = new StringBuilder();
            sb.Append($"{s.Id} {B.Board.Cols}x{B.Board.Rows} goal={s.Goal} hold={s.Hold} spots=[{string.Join(" ", s.Spots)}] bonus={s.Bonus.Type}:{s.Bonus.Value}\n");
            foreach (var t in s.Triggers) sb.Append($"trigger {t.Id} {t.Kind} {t.Value} [{string.Join(" ", t.Hexes)}] fired={B.Fired(t.Id)}\n");
            foreach (var d in s.Doors) sb.Append($"door [{string.Join(" ", d.Hexes)}] on {d.Trigger}\n");
            foreach (var r in B.Upcoming) sb.Append($"ally reinforcement +{r.Pop}pop{(r.Silver > 0 ? " +" + r.Silver + "silver" : "")} on {r.Trigger} at [{string.Join(" ", r.Hexes)}]\n");
            foreach (var p in B.Pending) sb.Append($"enemy wave {p.Kind} {p.Col},{p.Row} {(p.Wave ?? "turn " + B.NextArrival(p))}{(p.Every > 0 ? " every " + p.Every : "")} {p.Stance}{(p.Horn != null ? " horn:" + p.Horn : "")}\n");
            return sb.ToString();
        }

        public static string Map()
        {
            var sb = new StringBuilder("    ");
            for (var c = 0; c < B.Board.Cols; c++) sb.Append(c % 10);
            sb.Append('\n');
            for (var r = 0; r < B.Board.Rows; r++)
            {
                sb.Append(r.ToString().PadLeft(3)).Append(' ');
                for (var c = 0; c < B.Board.Cols; c++)
                {
                    var h = new Hex(c, r);
                    var u = B.UnitAt(h);
                    sb.Append(u != null ? Glyph(u) : B.CorpseAt(h) != null ? '%' : B.Board.At(h) switch
                    {
                        Terrain.Outside => ' ', Terrain.Rock => '#', Terrain.Gap => '_', Terrain.Tower => 'W', Terrain.Brazier => 'B', Terrain.Boulder => 'O', Terrain.Keg => 'P', Terrain.Fence => '=', Terrain.Rough => ',', Terrain.Torch => 'T', Terrain.Sun => '*', Terrain.Deploy => B.InDeploy(h) ? 'd' : '.',
                        _ => B.InDeploy(h) ? 'd' : B.Board.Lit(h) ? ':' : '.',
                    });
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        static char Glyph(Unit u) => u.Role switch
        {
            Role.Ally => char.ToLowerInvariant(u.Type[u.Type.StartsWith("p") && u.Type.Length > 1 ? 1 : 0]),
            Role.Escort => 'e', Role.Vampire => 'V', Role.Spawn => 'Z',
            _ => u.Kind == "skeletonArcher" ? 'A' : u.Kind == "skeletonHeavy" ? 'H' : 'S',
        };

        public static string Units()
        {
            var sb = new StringBuilder();
            var v = B.Vampire;
            sb.Append($"turn {B.Turn} phase {B.Phase}{(B.Reinforcing ? "(reinforce)" : "")} moon {B.Moon}/{Rules.MoonMax} eat={string.Join("+", B.Marks)}{(B.Demand > 0 ? " demand " + B.Demand : "")} watched={string.Join("+", B.Watched().Select(u => u.Id))} pop {B.Used(t => t.Pop)}/{B.PopCap}{(B.SilverCap > 0 ? B.Phase == Phase.Deploy ? $" silver {B.Used(t => t.Silver)}/{B.SilverCap}" : " silver left " + B.Silver : "")} killed {B.MinionsKilled} lost {B.Stats.Lost} risen {B.Stats.Risen} end={B.Ending}\n");
            if (v != null && B.Stage.Boss.Bars.Length > 0)
                sb.Append($"BOSS {v.Id} {B.Gimmick} bars left {B.BarsLeft}/{B.Stage.Boss.Bars.Length}{(v.Reeling ? " reeling" : "")}{(B.NextPerch is Hex next ? " next perch " + next : "")}" +
                    $"{string.Concat(B.Stage.Boss.Graves.Select(h => " grave " + h + (B.GraveShut(h) ? " shut" : " open")))}{(B.Struck(v) is Unit hit && hit != v ? " proxy " + hit.Id : "")}{(B.DancePartner is Unit far ? " dances with " + far.Id : "")}\n");
            if (B.Escort is Unit ram && ram.Auto)
            {
                var (to, left, blocked) = B.Course();
                sb.Append($"RAM {ram.Id} at {ram.Pos} next {(to is Hex step ? step.ToString() : "none")}{(blocked ? " BLOCKED" : "")} steps left {left}\n");
            }
            foreach (var u in B.Units.OrderBy(u => u.Side).ThenBy(u => u.Id))
                sb.Append($"{(u.Side == Side.Ally ? "ALLY " : "ENEMY")} {u.Id,3} {u.Kind,-14} {u.Pos,-6} hp {u.Hp}/{u.MaxHp} atk {u.Atk} def {u.Def} mov {u.Mov} rng {u.Rng}" +
                    $"{(u.Side == Side.Ally ? (u.Moved ? " moved" : "") + (u.Acted ? " acted" : "") + (u.Rung ? " rung" : "") + (B.Board.Lit(u.Pos) ? " lit" : "") : (u.Asleep ? " asleep" : "") + (u.Stance != Stance.Charge ? " " + u.Stance + (u.Stance == Stance.Guard ? u.Alert + (u.Group != null ? " " + u.Group : "") : "") : "") + (B.Perched(u) ? " perched" : "") + (u.JustArrived ? " arrived" : "") + (B.Signals(u) ? (u.Blowing ? " HORN-UP " : " horn ") + u.Horn : "") + (u.Facing is Hex f ? " faces " + f + " shield " + string.Join("/", Battle.Front(u)) : "") + (u.JustRisen ? " risen" : "") + (u.Chained ? " CHAINED" : u.Bound ? " was chained" : ""))}\n");
            foreach (var c in B.Corpses) sb.Append($"CORPSE {c.Id} {c.Type} {c.Pos} hp {c.MaxHp} atk {c.Atk}\n");
            return sb.ToString();
        }

        public static string Reach(int id)
        {
            var u = B.Find(id);
            if (u == null) return "no unit " + id;
            return string.Join(" ", B.Reach(u).Where(k => B.OccupantAt(k.Key) == Occupant.Empty || k.Key == u.Pos).OrderBy(k => k.Key.Row).ThenBy(k => k.Key.Col).Select(k => k.Key + ":" + k.Value));
        }

        // What an attentive player counts by hand: for every hex, how many awake enemies could hit it next enemy phase, and their summed attack.
        public static string Threat()
        {
            var hits = new Dictionary<Hex, (int n, int atk)>();
            foreach (var e in B.Enemies.Where(e => !e.Asleep && !e.Chained && e.Stance != Stance.Guard))
            {
                var from = e.Stance == Stance.Hold ? new[] { e.Pos } : B.Reach(e).Keys.Where(h => h == e.Pos || B.OccupantAt(h) == Occupant.Empty).ToArray();
                var seen = new HashSet<Hex>();
                foreach (var f in from)
                    foreach (var h in B.Board.Cells)
                        if (B.InRange(e, f, h) && B.Board.Walkable(h) && seen.Add(h))
                            hits[h] = hits.TryGetValue(h, out var x) ? (x.n + 1, x.atk + e.Atk) : (1, e.Atk);
            }
            var sb = new StringBuilder("threat (count of enemies that could hit each hex next phase; guards asleep not counted)\n    ");
            for (var c = 0; c < B.Board.Cols; c++) sb.Append(c % 10);
            sb.Append('\n');
            for (var r = 0; r < B.Board.Rows; r++)
            {
                sb.Append(r.ToString().PadLeft(3)).Append(' ');
                for (var c = 0; c < B.Board.Cols; c++)
                {
                    var h = new Hex(c, r);
                    sb.Append(!B.Board.InBounds(h) ? ' ' : !B.Board.Walkable(h) ? '#' : hits.TryGetValue(h, out var x) ? (char)('0' + Math.Min(9, x.n)) : '.');
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
