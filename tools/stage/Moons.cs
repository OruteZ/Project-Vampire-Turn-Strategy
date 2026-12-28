using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VampireSpawn.Core;

namespace StagePlay
{
    // What became of every marked ally in saved games (docs/dev/stage-metrics.md 23): cut by our own hand, bitten, or gone another way.
    // Kept apart from the bot so an older commit's tool can be built with it: a play only replays on the rules it was played on.
    public static class Moons
    {
        // file, stage, end, turn, demand before marking, marks (kind:pop:hp/max+...), cut, other, bitten, pop marked, damage the other allies took in that enemy phase, change in the boss's hit points,
        // spawns risen in it, boss distance to the nearest ally when the phase began, blows spent cutting, cutters that had an awake foe in reach
        public static int Run(IEnumerable<string> files)
        {
            var known = new HashSet<string>(); // plays that branch off one another share their first moons
            foreach (var f in files)
            {
                var lines = File.ReadAllLines(f);
                var head = lines[0].Split('|');
                var stage = GameData.Stages.First(x => x.Id == head[0]);
                var b = new Battle(stage, head.Length > 2 && head[2].Length > 0 ? head[2].Split(',') : null, head.Length > 1 && head[1].Length > 0 ? StageConsole.Formation(head[1]) : null);
                StageConsole.B = b;
                var rows = new List<string>();
                List<(int id, string text, int pop)> marks = null;
                int cut = 0, blows = 0, busy = 0, turn = 0, demand = 0; var gone = new HashSet<int>(); var key = "";
                foreach (var c in lines.Skip(1).SelectMany(l => l.Split(';')).Select(x => x.Trim()).Where(x => x.Length > 0))
                {
                    var end = c == "end";
                    var w = c.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (marks == null && b.Phase == Phase.Player && b.Marks.Count > 0)
                    {
                        marks = b.Marks.Select(b.Find).Where(u => u != null).Select(u => (u.Id, $"{u.Kind}:{GameData.Type(u.Type).Pop}:{u.Hp}/{u.MaxHp}", GameData.Type(u.Type).Pop)).ToList();
                        (cut, blows, busy, turn, demand) = (0, 0, 0, b.Turn, b.Demand); gone.Clear();
                        key = head[0] + b.Snapshot(_ => "");
                    }
                    if (marks != null && w[0] == "x" && marks.Any(m => m.id == int.Parse(w[2])))
                    {
                        blows++;
                        var u = b.Find(int.Parse(w[1]));
                        if (u != null && b.Enemies.Any(e => !e.Asleep && b.InRange(u, u.Pos, e.Pos))) busy++;
                    }
                    var before = b.Fork();
                    StageConsole.Do(c);
                    if (marks == null) continue;
                    if (w[0] == "x") foreach (var m in marks) if (before.Find(m.id) != null && b.Find(m.id) == null && gone.Add(m.id)) cut++;
                    if (!end && b.Phase == Phase.Player) continue;
                    // All damage the other allies took in the enemy phase, whoever dealt it.
                    var left = marks.Count(m => before.Find(m.id) != null);
                    var v = before.Vampire;
                    var gap = v == null ? -1 : before.Allies.Select(a => Hex.Distance(a.Pos, v.Pos)).DefaultIfEmpty(-1).Min();
                    var hurt = before.Allies.Where(a => !marks.Any(m => m.id == a.Id)).Sum(a => a.Hp - Math.Max(0, b.Find(a.Id)?.Hp ?? 0));
                    var row = $"{Path.GetFileNameWithoutExtension(f)}\t{head[0]}\t{{0}}\t{turn}\t{demand}\t{string.Join("+", marks.Select(m => m.text))}\t{cut}\t{marks.Count - cut - left}\t{(b.Phase == Phase.Over && !end ? 0 : left)}\t{marks.Sum(m => m.pop)}\t{hurt}\t{(v != null && b.Vampire != null ? b.Vampire.Hp - v.Hp : 0)}\t{b.Stats.Risen - before.Stats.Risen}\t{gap}\t{blows}\t{busy}";
                    if (known.Add(key)) rows.Add(row);
                    marks = null;
                }
                foreach (var r in rows) Console.WriteLine(r.Replace("{0}", b.Ending?.ToString() ?? "unfinished"));
                if (rows.Count == 0) Console.WriteLine($"{Path.GetFileNameWithoutExtension(f)}\t{head[0]}\t{b.Ending?.ToString() ?? "unfinished"}\tnone");
            }
            return 0;
        }
    }
}
