using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using VampireSpawn.Core;

namespace StagePlay
{
    // look all | look <stage> [c,r ...] (docs/dev/stage-tools.md): a stage as written in the data, and what the rules say about its hexes. Distances by hand kept getting the odd columns wrong.
    static class Look
    {
        public static int Run(string[] a)
        {
            if (a.Length == 0) return Fail("look all | look <stage> [c,r ...]");
            if (a[0] == "all") { foreach (var x in GameData.Current.CampaignStages) Console.WriteLine(Line(x)); return 0; }
            var s = GameData.Stages.FirstOrDefault(x => x.Id == a[0] || x.Id == "s" + a[0]);
            if (s == null) return Fail($"no stage '{a[0]}': {string.Join(" ", GameData.Stages.Select(x => x.Id))}");
            var b = StageConsole.B = new Battle(s, null, new Placement[0]);
            var cells = new List<Hex>();
            foreach (var t in a.Skip(1))
            {
                var m = Regex.Match(t, @"^(\d+),(\d+)$");
                var h = m.Success ? new Hex(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : default;
                if (!m.Success || !b.Board.InBounds(h)) return Fail($"no hex '{t}' in {s.Id} ({b.Board.Cols}x{b.Board.Rows})");
                cells.Add(h);
            }
            if (cells.Count == 0) Whole(s); else Cells(b, cells);
            return 0;
        }

        static int Fail(string why) { Console.Error.WriteLine(why); return 1; }

        static string Kinds(IEnumerable<string> kinds) => string.Join(" ", kinds.GroupBy(k => k).Select(g => g.Key + (g.Count() > 1 ? "x" + g.Count() : "")));

        static string Pop(Stage s) => $"pop {s.Pop}{string.Concat(s.Reinforcements.Select(r => "+" + r.Pop))}";

        static string Hp(Stage s) => $"boss hp {s.Boss.Hp}{(s.Boss.Bars.Length > 1 ? "x" + s.Boss.Bars.Length : "")}";

        static string Line(Stage s)
        {
            var here = s.Enemies.Where(e => e.Arrive == 0 && e.Wave == null).ToList();
            return $"{s.Id}\t{s.Map[0].Length}x{s.Map.Length}\t{s.Goal}{(s.Hold > 0 ? s.Hold.ToString() : "")}\t{Pop(s)}\tsilver {s.Silver}\t{Hp(s)}\t{here.Count} foes: {Kinds(here.Select(e => e.Kind))}\t{s.Enemies.Length - here.Count} later";
        }

        static void Whole(Stage s)
        {
            Console.WriteLine($"{Pop(s)} silver {s.Silver} reward {s.Reward} demand {s.Demand} {Hp(s)}{(s.Boss.Perches.Length > 0 ? $" perches [{string.Join(" ", s.Boss.Perches)}]{(s.Boss.Stands ? " stands at the last" : "")}" : "")}{(s.Boss.Graves.Length > 0 ? $" graves [{string.Join(" ", s.Boss.Graves)}]" : "")}");
            Console.WriteLine("sample " + string.Join(" ", s.Sample.Select(p => $"{p.Kind}@{p.Col},{p.Row}")));
            var waves = new List<(string on, string who)>();
            foreach (var l in Program.Compact(StageConsole.State()).TrimEnd().Split('\n'))
            {
                var m = Regex.Match(l, @"^enemy wave (\S+) (\S+) (turn \d+|\S+)(.*)$");
                if (m.Success) { waves.Add((m.Groups[3].Value, m.Groups[1].Value + "@" + m.Groups[2].Value + m.Groups[4].Value.Replace(" Charge", ""))); continue; }
                foreach (var w in waves.GroupBy(w => w.on)) Console.WriteLine($"wave {w.Key}: {string.Join(" | ", w.Select(x => x.who))}");
                waves.Clear();
                Console.WriteLine(l);
            }
        }

        // Every pair is distance/walk: hexes apart, and the cost of walking there with nobody in the way (rough ground 2, - when shut off). Doors, fences and kegs are as the stage starts.
        static void Cells(Battle b, List<Hex> cells)
        {
            var s = b.Stage;
            var map = StageConsole.Map().Split('\n');
            char At(Hex h) => map[h.Row + 1][h.Col + 4];
            string Walk(Hex x, Hex y)
            {
                if (x == y) return "0";
                if (!b.Board.Walkable(x) || !b.Board.Walkable(y)) return "-";
                var path = b.Board.PathTo(x, y, Side.Ally, _ => Occupant.Empty);
                return path.Count == 1 && Hex.Distance(x, y) > 1 ? "-" : path.Sum(b.Board.Cost).ToString();
            }
            string Pair(Hex x, Hex y) => Hex.Distance(x, y) + "/" + Walk(x, y) + (b.Board.Sees(x, y) ? "" : "x");
            Console.WriteLine($"{s.Id}: distance/walk, x = no line of sight");
            foreach (var h in cells)
            {
                var on = new List<string> { b.Board.At(h).ToString() };
                if (b.InDeploy(h)) on.Add("deploy");
                if (b.Board.Lit(h)) on.Add("lit");
                if (s.Spots.Contains(h)) on.Add("spot");
                if (s.Boss.Perches.Contains(h)) on.Add("perch " + (Array.IndexOf(s.Boss.Perches, h) + 1));
                if (s.Boss.Graves.Contains(h)) on.Add("grave");
                on.AddRange(s.Triggers.Where(t => t.Hexes.Contains(h)).Select(t => "trigger " + t.Id));
                on.AddRange(s.Reinforcements.Where(r => r.Hexes.Contains(h)).Select(r => $"allies +{r.Pop} on {r.Trigger}"));
                on.AddRange(s.Doors.Where(d => d.Hexes.Contains(h)).Select(d => "door on " + d.Trigger));
                on.AddRange(s.Enemies.Where(e => (e.Arrive > 0 || e.Wave != null) && e.Col == h.Col && e.Row == h.Row).Select(e => $"wave {e.Kind} {e.Wave ?? "turn " + e.Arrive}"));
                Console.WriteLine($"{h} {string.Join(", ", on)}{(b.UnitAt(h) is Unit u ? $", E{u.Id} {u.Kind}" : "")}");
                Console.WriteLine("  next " + string.Join(" ", b.Board.Neighbors(h).Select(n => $"{n}{At(n)}")));
                Console.WriteLine("  foes " + string.Join(" ", b.Enemies.Where(e => e.Pos != h).OrderBy(e => Hex.Distance(e.Pos, h)).Take(6).Select(e => $"E{e.Id}:{e.Kind}@{e.Pos}:{Pair(h, e.Pos)}")));
                if (cells.Count > 1) Console.WriteLine("  to   " + string.Join(" ", cells.Where(o => o != h).Select(o => $"{o}:{Pair(h, o)}")));
            }
        }
    }
}
