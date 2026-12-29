using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using VampireSpawn.Core;

namespace StagePlay
{
    // Headless seat at a battle (docs/dev/stage-tools.md): the rules assembly runs outside Unity on the game's own GameData.json,
    // so stages can be played, replayed and bot-run from a shell, many at once.
    // A session is a text file: first line "stage|formation|upgrades", then one command line per call. Every call replays it from the top.
    public static class Program
    {
        static string Root => Environment.GetEnvironmentVariable("SP_DIR") ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..");

        public static int Main(string[] a)
        {
            // Runs on nearly every core for minutes: whatever the user is doing goes first.
            System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var code = Run(a);
            if (Environment.GetEnvironmentVariable("SP_TIME") != null) Console.Error.WriteLine($"{clock.Elapsed.TotalSeconds:0.0} s, cpu {System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds:0} s");
            return code;
        }

        static int Run(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8;
            var data = Environment.GetEnvironmentVariable("SP_DATA") ?? Path.Combine(Root, "..", "..", "Assets", "_Project", "Data", "GameData.json");
            GameData.Use(GameDataJson.Read(File.ReadAllText(data)));
            if (a.Length == 0) { Console.WriteLine("look all | look <stage> [c,r ...] | new <session> <stage> [formation] [upgrades] | play <session> [cmds] | replay <file>... | bot [stage] [formation] [upgrades] | validate | info <session> threat|reach <id>"); return 1; }
            switch (a[0])
            {
                case "look": return Look.Run(a.Skip(1).ToArray());
                case "moons": return Moons.Run(a.Skip(1).Select(SessionPath));
                case "validate":
                    var v = GameData.Current.Validate();
                    Console.WriteLine(v.Count == 0 ? "valid" : string.Join("\n", v));
                    return v.Count == 0 ? 0 : 2;
                case "new":
                    File.WriteAllText(SessionPath(a[1]), $"{a[2]}|{(a.Length > 3 ? a[3] : "")}|{(a.Length > 4 ? a[4] : "")}\n");
                    Open(a[1], out _);
                    Console.Write(Compact(StageConsole.State()));
                    return 0;
                case "play":
                    {
                        var b = Open(a[1], out var path);
                        var done = new List<string>();
                        var sb = new StringBuilder(); var halt = false;
                        foreach (var raw in (a.Length > 2 ? a[2] : "").Split(';').Select(x => x.Trim()).Where(x => x.Length > 0))
                            foreach (var c in raw == "auto" ? Auto(b) : new[] { raw })
                            {
                                if (halt) { sb.Append("(not played) ").Append(c).Append('\n'); continue; }
                                var r = StageConsole.Do(c);
                                var ok = r.Contains(" -> ok");
                                if (ok) done.Add(c); else halt = true;
                                sb.Append("> ").Append(Short(r)).Append('\n');
                            }
                        if (done.Count > 0) File.AppendAllText(path, string.Join("; ", done) + "\n");
                        Console.Write(sb);
                        Console.Write(Compact(StageConsole.State()));
                        return 0;
                    }
                case "info":
                    Open(a[1], out _);
                    Console.Write(a[2] == "threat" ? StageConsole.Threat() : StageConsole.Reach(int.Parse(a[3])));
                    return 0;
                case "replay":
                    foreach (var f in a.Skip(1))
                    {
                        var b = Open(f, out _);
                        var head = File.ReadLines(File.Exists(f) ? f : SessionPath(f)).First().Split('|');
                        var team = string.Join("+", b.Units.Where(u => u.Side == Side.Ally).Select(u => u.Kind).GroupBy(k => k).Select(g => g.Key + g.Count()));
                        Console.WriteLine($"{Path.GetFileNameWithoutExtension(f)}\t{head[0]}\t{(b.Ending?.ToString() ?? "unfinished")}\tturn {b.Turn}\tlost {b.Stats.Lost}\trisen {b.Stats.Risen}\tdrained {b.Stats.Drained}\tbonus {(b.Won == true && b.BonusMet ? "yes" : "no")}\tup [{head.ElementAtOrDefault(2)}]\tleft {team}");
                    }
                    return 0;
                case "form":
                    Console.WriteLine(string.Join(" ", Comp(GameData.Stages.First(s => s.Id == a[1]), a[2]).Select(p => $"{p.Kind}@{p.Col},{p.Row}")));
                    return 0;
                case "builds":
                    {
                        // builds <stage,stage|all> <n> [seed]: n random builds a stage (a few unit kinds, random counts, at most one upgrade branch per kind), one lookahead-bot game each.
                        // stage, formation, upgrades, end, won, lost, turns, buries, mends, traps, ally attacks, drained, idle turns, first spawn turn (0 = none), lamps, mounds, player turns, flat turns, killer turns, longest flat run, win probability per player turn (empty without SP_CURVE), hexes stood on, enemies left untouched, enemies met, lit ally turns, ally turns
                        var n = int.Parse(a[2]);
                        var seed = a.Length > 3 ? int.Parse(a[3]) : 1;
                        var samples = int.Parse(Environment.GetEnvironmentVariable("SP_SAMPLES") ?? "500");
                        int.TryParse(Environment.GetEnvironmentVariable("SP_CURVE"), out var k);
                        var games = Picked(a[1]).SelectMany(s => { var rng = new Random(seed); return Enumerable.Range(0, n).Select(i => (s, i, b: Build(s, rng))).ToList(); }).ToList();
                        var done = Each(games, g => { var at = k > 0 ? new List<Battle>() : null; return (r: Mc.Play(g.s, g.b.up, g.b.f, g.i + 1, samples, null, at), at); });
                        // SP_CURVE=k: for the first 6 won games a stage, win probability at the start of each player turn, from k more games played on from there (docs/dev/stage-metrics.md 3).
                        var spots = done.Select((d, x) => (d, x)).Where(p => k > 0 && p.d.r.Won).GroupBy(p => games[p.x].s.Id).SelectMany(g => g.Take(6))
                            .SelectMany(p => p.d.at.Select((from, t) => (p.x, from, t))).ToList();
                        var odds = Each(spots, p => { var g = games[p.x]; return (p.x, won: Enumerable.Range(1, k).Count(j => Mc.Play(g.s, g.b.up, g.b.f, 1000 + g.i * 100 + p.t * 10 + j, samples, p.from).Won) / (double)k); }).ToLookup(o => o.x, o => o.won);
                        for (var x = 0; x < games.Count; x++)
                        {
                            var (s, _, (f, up)) = games[x];
                            var r = done[x].r;
                            int Count(string c) => r.Log.Count(l => l.Op == c);
                            // Decision weight (docs/dev/stage-metrics.md 2): a turn is flat when half the sampled turns score within Near of the best one, a killer turn when at most 5% do.
                            var flat = r.Spread.Select(sc => sc[sc.Length / 2] >= sc[sc.Length - 1] - Mc.Near).ToList();
                            var killer = r.Spread.Count(sc => sc.Count(v => v >= sc[sc.Length - 1] - Mc.Near) * 20 <= sc.Length);
                            int run = 0, longest = 0;
                            foreach (var fl in flat) { run = fl ? run + 1 : 0; longest = Math.Max(longest, run); }
                            var curve = string.Join(",", odds[x].Select(o => o.ToString("0.00")));
                            // Hexes an ally stood on: where it was placed and every move's end (stage-metrics.md 2, row 8).
                            var stood = f.Select(p => $"{p.Col},{p.Row}").Concat(r.Log.Where(l => l.Op == "m" || l.Op == "p").Select(l => l.At.ToString())).Distinct();
                            Console.WriteLine($"{s.Id}\t{Team(f)}\t{string.Join(",", up)}\t{(r.End?.ToString() ?? "cap")}\t{(r.Won ? 1 : 0)}\t{r.Lost}\t{r.Turns}\t{Count("b")}\t{Count("h")}\t{Count("t")}\t{Count("x")}\t{r.Drained}\t{r.Idle}\t{r.FirstSpawn}\t{Count("l")}\t{Count("g")}\t{flat.Count}\t{flat.Count(v => v)}\t{killer}\t{longest}\t{curve}\t{string.Join(" ", stood)}\t{r.Untouched}\t{r.Seen}\t{r.LitTurns}\t{r.AllyTurns}");
                        }
                        return 0;
                    }
                case "lab":
                    {
                        // lab <stage,stage|all> <n> [seed]: n random formations a stage, each played four times with the same bot seed and only the upgrades different, and once more with another seed (docs/dev/stage-tools.md).
                        // stage, build, arm, formation, upgrades, end, won, population left (0..1), lost, turns, drained, risen, gold, second actions
                        // arms: none | clear: bought with the gold of every earlier stage's clear | bonus: its bonus gold too | half: each upgrade by a coin toss, gold aside (for telling upgrades apart) | again: the clear game with another bot seed (late stages buy everything either way, so clear and bonus are then one and the same game).
                        var n = int.Parse(a[2]);
                        var seed = a.Length > 3 ? int.Parse(a[3]) : 1;
                        var samples = int.Parse(Environment.GetEnvironmentVariable("SP_SAMPLES") ?? "200");
                        foreach (var s in Picked(a[1]))
                        {
                            var num = GameData.Current.Number(s);
                            var before = GameData.Current.CampaignStages.Take(num - 1).ToList();
                            int clear = before.Sum(x => x.Reward), bonus = clear + before.Sum(x => x.Bonus.Gold);
                            var rng = new Random(seed * 1000 + num);
                            var games = Enumerable.Range(0, n).SelectMany(i =>
                            {
                                var f = Build(s, rng).f;
                                // All gold goes to the kinds fielded, in a random order: a player who raises the units they use.
                                var shop = f.Select(p => p.Kind).Distinct().Where(k => GameData.Type(k).UnlockAt < num).SelectMany(GameData.Branches).OrderBy(_ => rng.Next()).ToList();
                                string[] Buy(int gold) => shop.Where(u => { if (u.Cost > gold) return false; gold -= u.Cost; return true; }).Select(u => u.Id).ToArray();
                                return new (int i, Placement[] f, string arm, string[] up, int gold)[] { (i, f, "none", new string[0], 0), (i, f, "clear", Buy(clear), clear), (i, f, "bonus", Buy(bonus), bonus), (i, f, "half", shop.Where(_ => rng.Next(2) == 0).Select(u => u.Id).ToArray(), 0), (i, f, "again", Buy(clear), clear) };
                            }).ToList();
                            if (Environment.GetEnvironmentVariable("SP_ARMS") is string arms) games = games.Where(g => arms.Split(',').Contains(g.arm)).ToList();
                            var done = Each(games, g => Mc.Play(s, g.up, g.f, seed * 100000 + g.i + (g.arm == "again" ? 50000 : 0), samples));
                            for (var x = 0; x < games.Count; x++)
                            {
                                var (g, r) = (games[x], done[x]);
                                Console.WriteLine($"{s.Id}\t{seed}-{g.i}\t{g.arm}\t{Team(g.f)}\t{string.Join(",", g.up)}\t{(r.End?.ToString() ?? "cap")}\t{(r.Won ? 1 : 0)}\t{r.Left:0.000}\t{r.Lost}\t{r.Turns}\t{r.Drained}\t{r.Risen}\t{g.gold}\t{r.Again}");
                            }
                        }
                        return 0;
                    }
                case "pick":
                    {
                        // pick <stage,stage|all> <pool> [seed]: the bot chooses its own kinds, places and upgrades (docs/dev/stage-tools.md).
                        // Five rounds of two games for each of <pool> builds: the best quarter stays, the rest become small changes of it. The last eight play 20 new games, and the best of those 60 more, which the picking never saw.
                        // stage, what (random = the first pool | last = one of the eight | best = its 60 new games), games, wins, population left (0..1, a loss 0), population left in won games, turns, team, places, upgrades bought
                        var n = int.Parse(a[2]);
                        var seed = a.Length > 3 ? int.Parse(a[3]) : 1;
                        var samples = int.Parse(Environment.GetEnvironmentVariable("SP_SAMPLES") ?? "200");
                        var pools = Picked(a[1]).Select(s => new Pool(s, n, seed)).ToList();
                        void Rate(Func<Pool, IEnumerable<Pick>> who, int games, int from)
                        {
                            var todo = pools.SelectMany(p => who(p).SelectMany(c => Enumerable.Range(0, games).Select(g => (p, c, g)))).ToList();
                            var done = Each(todo, t => Mc.Play(t.p.Stage, t.p.Bought(t.c), t.c.F, seed * 1000000 + from + t.g, samples));
                            for (var i = 0; i < todo.Count; i++) todo[i].c.Games.Add(done[i]);
                        }
                        void Print(Pool p, string what, IReadOnlyList<Pick> cs)
                        {
                            var gs = cs.SelectMany(c => c.Games).ToList();
                            var c0 = cs[0];
                            Console.WriteLine($"{p.Stage.Id}\t{what}\t{gs.Count}\t{gs.Count(g => g.Won)}\t{gs.Average(g => g.Left):0.000}\t{gs.Where(g => g.Won).Select(g => g.Left).DefaultIfEmpty().Average():0.000}\t{gs.Average(g => g.Turns):0.0}\t" + (cs.Count > 1 ? "\t\t" : $"{Team(c0.F)}\t{string.Join(" ", c0.F.Select(x => $"{x.Kind}@{x.Col},{x.Row}"))}\t{string.Join(",", p.Bought(c0))}") + $"\t{gs.Where(g => g.Won).Select(g => g.LastBar).DefaultIfEmpty().Average():0.0}\t{gs.Where(g => g.Won).Select(g => g.Off).DefaultIfEmpty().Average():0.0}");
                        }
                        for (var round = 0; round < 5; round++)
                        {
                            Rate(p => p.All, 2, round * 2);
                            foreach (var p in pools) { if (round == 0) Print(p, "random", p.All); p.Next(n, round < 4); }
                            if (Environment.GetEnvironmentVariable("SP_RANDOM") != null) return 0;
                        }
                        foreach (var p in pools) { p.All = p.All.Take(8).ToList(); foreach (var c in p.All) c.Games.Clear(); }
                        Rate(p => p.All, 20, 100);
                        foreach (var p in pools) { p.All = p.All.OrderByDescending(c => c.Games.Average(g => g.Left)).ToList(); foreach (var c in p.All) Print(p, "last", new[] { c }); p.All[0].Games.Clear(); }
                        Rate(p => p.All.Take(1), 60, 200);
                        foreach (var p in pools) Print(p, "best", new[] { p.All[0] });
                        return 0;
                    }
                case "forks":
                    {
                        // forks <stage,stage|all> <n> [seed]: n random builds a stage (SP_BUILDS=<output of pick>: n games of its last eight builds, best first), and from every turn that began with marked allies, SP_SEEDS (6) games played on with all of them cut that turn and as many with none cut (docs/dev/stage-metrics.md 23).
                        // stage, build, turn, moon number, demand, marks (kind:pop:hp), allies left, boss distance to the nearest ally, cut games (0: no way found to cut them all), won, allies lost by the end, then the same three for none cut, 1 when the boss is in its last stand
                        var n = int.Parse(a[2]);
                        var seed = a.Length > 3 ? int.Parse(a[3]) : 1;
                        int seeds = int.Parse(Environment.GetEnvironmentVariable("SP_SEEDS") ?? "6"), samples = int.Parse(Environment.GetEnvironmentVariable("SP_SAMPLES") ?? "200");
                        var picked = Environment.GetEnvironmentVariable("SP_BUILDS") is string file ? File.ReadAllLines(file).Select(l => l.Split('\t')).Where(l => l[1] == "last").ToLookup(l => l[0], l => (f: StageConsole.Formation(l[8]), up: l[9].Split(',', StringSplitOptions.RemoveEmptyEntries))) : null;
                        var games = Picked(a[1]).SelectMany(s => { var rng = new Random(seed * 100 + GameData.Current.Number(s)); return Enumerable.Range(0, n).Select(i => (s, i, b: picked == null ? Build(s, rng) : picked[s.Id].ElementAt(i % 4))).ToList(); }).ToList();
                        var spots = Each(games, g => { var at = new List<Battle>(); Mc.Play(g.s, g.b.up, g.b.f, seed * 1000 + g.i, samples, null, at); return at.Where(b => b.Marks.Count > 0).ToList(); })
                            .SelectMany((at, x) => at.Select((from, m) => (g: games[x], from, m))).ToList();
                        var arms = Each(spots.SelectMany(p => Enumerable.Range(0, seeds * 2).Select(j => (p, j))).ToList(), t => Mc.Play(t.p.g.s, t.p.g.b.up, t.p.g.b.f, 7000 + t.p.g.i * 100 + t.p.m * 10 + t.j / 2, samples, t.p.from, first: t.j % 2 == 0 ? Mc.Marked.Cut : Mc.Marked.Leave));
                        for (var x = 0; x < spots.Count; x++)
                        {
                            var (g, b, m) = spots[x];
                            string Arm(int side) { var rs = Enumerable.Range(0, seeds).Select(j => arms[x * seeds * 2 + j * 2 + side]).Where(r => r != null).ToList(); return $"{rs.Count}\t{rs.Count(r => r.Won)}\t{rs.Select(r => (double)r.Lost).DefaultIfEmpty().Average():0.00}"; }
                            Console.WriteLine($"{g.s.Id}\t{seed}-{g.i}\t{b.Turn}\t{m + 1}\t{b.Demand}\t{string.Join("+", b.Marks.Select(b.Find).Select(u => $"{u.Kind}:{PopOf(u)}:{u.Hp}"))}\t{b.Allies.Count()}\t{b.Allies.Min(u => Hex.Distance(u.Pos, b.Vampire.Pos))}\t{Arm(0)}\t{Arm(1)}\t{(b.Vampire.Post != null ? 1 : 0)}");
                        }
                        return 0;
                    }
                case "army":
                    {
                        // army <stage,stage|all> [seed] [kinds ...]: every set of one to three kinds taken through the whole campaign, to see whether one army beats every stage (docs/dev/stage-tools.md).
                        // Equal numbers of its kinds, leftover room filled with peasants; upgrades cheapest first with the gold of the clears so far and kept, as in the game. One game a stage for all, five new ones for the best 40 and every single kind, twenty new ones for the best 8.
                        // round, kinds, stage, games, wins, population left (0..1, a loss 0), team
                        var seed = a.Length > 2 ? int.Parse(a[2]) : 1;
                        var samples = int.Parse(Environment.GetEnvironmentVariable("SP_SAMPLES") ?? "200");
                        var keys = GameData.Types.Where(t => t.Pop > 0).Select(t => t.Key).ToArray();
                        var sets = (from i in Enumerable.Range(0, keys.Length) from j in Enumerable.Range(i, keys.Length - i) from k in Enumerable.Range(j, keys.Length - j) where j > i || k == j select new[] { keys[i], keys[j], keys[k] }.Distinct().ToArray()).ToList();
                        // SP_FORCE=<kind>: only the sets with it, two games a stage and no later rounds, for trying other values of that kind (SP_DATA).
                        var must = Environment.GetEnvironmentVariable("SP_FORCE");
                        // More arguments name the armies instead (archer,sword parcher,parcher,sword): a kind named twice comes twice as often, so two peasants stand against one unit of population 2. Four games a stage.
                        var named = a.Skip(3).Select(x => x.Split(',')).ToList();
                        if (named.Count > 0) sets = named;
                        else if (must != null) sets = sets.Where(k => k.Contains(must)).ToList();
                        (Placement[] f, string[] up) Army(Stage s, string[] kinds)
                        {
                            var core = Comp(s, string.Join(" ", kinds.Select(k => k + ":*"))).GroupBy(p => p.Kind).Select(g => $"{g.Key}:{g.Count()} ");
                            var own = new List<string>();
                            var gold = 0;
                            foreach (var past in GameData.Current.CampaignStages.Take(GameData.Current.Number(s) - 1))
                            {
                                gold += past.Reward;
                                foreach (var u in kinds.Where(k => GameData.Type(k).UnlockAt <= GameData.Current.Number(past)).SelectMany(GameData.Branches).OrderBy(u => u.Cost))
                                    if (u.Cost <= gold && !own.Contains(u.Id)) { gold -= u.Cost; own.Add(u.Id); }
                            }
                            return (Comp(s, string.Concat(core) + "pspear:* parcher:*"), own.ToArray());
                        }
                        foreach (var (round, games, keep) in named.Count > 0 ? new[] { (1, 4, 0) } : must != null ? new[] { (1, 2, 0) } : new[] { (1, 1, 40), (2, 5, 8), (3, 20, 0) })
                        {
                            var todo = sets.SelectMany(k => Picked(a[1]).Select(s => (k, s, b: Army(s, k)))).SelectMany(t => Enumerable.Range(0, games).Select(g => (t.k, t.s, t.b, g))).ToList();
                            var done = Each(todo, t => Mc.Play(t.s, t.b.up, t.b.f, seed * 1000000 + round * 1000 + t.g, samples));
                            foreach (var g in todo.Select((t, i) => (t, r: done[i])).GroupBy(x => (x.t.k, x.t.s)))
                                Console.WriteLine($"{round}\t{string.Join("+", g.Key.k)}\t{g.Key.s.Id}\t{games}\t{g.Count(x => x.r.Won)}\t{g.Average(x => x.r.Left):0.000}\t{Team(g.First().t.b.f)}");
                            var best = todo.Select((t, i) => (t.k, done[i].Left)).GroupBy(x => x.k).OrderByDescending(g => g.Average(x => x.Left)).Take(keep).Select(g => g.Key).ToList();
                            sets = round == 1 ? best.Union(sets.Where(k => k.Length == 1)).ToList() : best;
                        }
                        return 0;
                    }
                case "mc":
                    {
                        // mc <stage|all> [formation] [upgrades] ; env SP_SEEDS (8), SP_SAMPLES (200), SP_SAVE (play-file prefix for the first win)
                        var up = a.Length > 3 && a[3].Length > 0 ? a[3].Split(',') : null;
                        int seeds = int.Parse(Environment.GetEnvironmentVariable("SP_SEEDS") ?? "8"), samples = int.Parse(Environment.GetEnvironmentVariable("SP_SAMPLES") ?? "200");
                        var save = Environment.GetEnvironmentVariable("SP_SAVE");
                        foreach (var s in Picked(a[1]))
                        {
                            var f = FormationFor(s, a.Length > 2 ? a[2] : null);
                            var rs = Each(Enumerable.Range(1, seeds).ToList(), seed => Mc.Play(s, up, f, seed, samples)).ToList();
                            var wins = rs.Where(r => r.Won).ToList();
                            Console.WriteLine($"{s.Id}	{(f == null ? "sample" : Team(f))}	win {wins.Count}/{seeds}	lost {(wins.Count > 0 ? wins.Average(r => r.Lost).ToString("0.0") : "-")}	turns {(wins.Count > 0 ? wins.Average(r => r.Turns).ToString("0.0") : "-")}	bonus {wins.Count(r => r.Bonus)}	idle {rs.Average(r => r.Idle / (double)Math.Max(1, r.Turns)):0.00}	untouched {rs.Average(r => r.Untouched):0.0}	lastbar {wins.Select(r => r.LastBar).DefaultIfEmpty().Average():0.0}	off {wins.Select(r => r.Off).DefaultIfEmpty().Average():0.0}	ends {string.Join(",", rs.GroupBy(r => r.End?.ToString() ?? "cap").Select(g => g.Key + g.Count()))}");
                            Console.Error.WriteLine($"{s.Id}	" + string.Join(" ", rs.Select(r => $"{r.End?.ToString() ?? "cap"}:t{r.Turns}:lost{r.Lost}:bite{r.Drained}:last{r.LastBar}:off{r.Off}")));
                            if (!string.IsNullOrEmpty(save))
                            {
                                var w = wins.OrderBy(r => r.Lost).FirstOrDefault() ?? rs[0]; // no win: the first game, to see where it stuck
                                var form = f ?? s.Sample;
                                File.WriteAllText(SessionPath(save + s.Id), $"{s.Id}|{string.Join(" ", form.Select(p => $"{p.Kind}@{p.Col},{p.Row}"))}|{(up == null ? "" : string.Join(",", up))}\n{string.Join("; ", w.Log)}\n");
                            }
                        }
                        return 0;
                    }
                case "trace":
                    {
                        // trace <stage> <formation|""> <upgrades|""> <seed> ... : one or more games as JSON, every turn the way the bot saw it. watch.sh makes a page of it.
                        var samples = int.Parse(Environment.GetEnvironmentVariable("SP_SAMPLES") ?? "200");
                        object Units(Battle b) => b.Units.Select(u => new { id = u.Id, kind = u.Kind, side = u.Side == Side.Ally ? 0 : 1, c = u.Pos.Col, r = u.Pos.Row, hp = u.Hp, max = u.MaxHp, asleep = u.Asleep || u.Stance == Stance.Guard, marked = b.Marks.Contains(u.Id) })
                            .Concat(b.Corpses.Select(x => new { id = x.Id, kind = "corpse", side = 2, c = x.Pos.Col, r = x.Pos.Row, hp = 0, max = 1, asleep = false, marked = false })).ToList();
                        object Steps(Battle before, List<Mc.Cmd> plan)
                        {
                            var b = before.Fork();
                            var steps = new List<object>();
                            foreach (var c in plan)
                            {
                                if (c.Op == "end") break;
                                var u = b.Find(c.Id);
                                var from = u.Pos;
                                var (tu, body) = (b.Find(c.Target), b.Corpses.FirstOrDefault(x => x.Id == c.Target));
                                var to = "axhv".Contains(c.Op) ? tu.Pos : c.Op == "b" ? body.Pos : c.At;
                                steps.Add(new { op = c.Op, id = c.Id, kind = u.Kind, target = tu?.Kind ?? (body != null ? "corpse" : null), fc = from.Col, fr = from.Row, tc = to.Col, tr = to.Row });
                                c.Do(b);
                            }
                            return steps;
                        }
                        double[] Parts(Battle b) { var p = new double[4]; Mc.Score(b, p); return p.Select(x => Math.Round(x, 1)).ToArray(); }
                        var games = new List<object>();
                        for (var i = 1; i + 3 < a.Length; i += 4)
                        {
                            var s = GameData.Stages.First(x => x.Id == a[i]);
                            var f = FormationFor(s, a[i + 1]) ?? s.Sample;
                            var up = a[i + 2].Split(',', StringSplitOptions.RemoveEmptyEntries);
                            var looks = new List<Mc.Look>();
                            var r = Mc.Play(s, up, f, int.Parse(a[i + 3]), samples, looks: looks);
                            games.Add(new
                            {
                                stage = s.Id, team = f.GroupBy(p => p.Kind).Select(g => new { kind = g.Key, n = g.Count() }), up, won = r.Won, end = r.End?.ToString(), turns = r.Turns, lost = r.Lost,
                                look = looks.Select(l => new
                                {
                                    turn = l.Before.Turn, moon = l.Before.Moon, units = Units(l.Before), scores = l.Scores.Select(x => Math.Round(x, 1)),
                                    map = Enumerable.Range(0, l.Before.Board.Rows).Select(y => string.Concat(Enumerable.Range(0, l.Before.Board.Cols).Select(x => ".#TSd,_XWBOP=^"[(int)l.Before.Board.At(new Hex(x, y))]))),
                                    lit = l.Before.Board.Cells.Where(h => l.Before.Board.Lit(h)).Select(h => new[] { h.Col, h.Row }),
                                    picks = l.Picks.Select(p => new { p.name, score = Math.Round(p.score, 1), parts = Parts(p.after), end = p.after.Ending?.ToString(), steps = Steps(l.Before, p.plan), after = Units(p.after) }),
                                }),
                            });
                        }
                        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(games));
                        return 0;
                    }
                case "bot":
                    {
                        Console.WriteLine("stage\tend\tturns\tlost\trisen\tkilled");
                        var f = a.Length > 2 && a[2].Length > 0 ? StageConsole.Formation(a[2]) : null;
                        var up = a.Length > 3 && a[3].Length > 0 ? a[3].Split(',') : null;
                        foreach (var s in GameData.Stages.Where(s => a.Length < 2 || a[1] == "all" || s.Id == a[1]))
                        {
                            var r = StageSim.Play(s, up, f);
                            Console.WriteLine($"{r.Stage}\t{(r.End?.ToString() ?? "unfinished")}\t{r.Turns}\t{r.Lost}\t{r.Risen}\t{r.Killed}");
                        }
                        return 0;
                    }
            }
            return 1;
        }

        static List<Stage> Picked(string ids) => ids == "all" ? GameData.Current.CampaignStages.ToList() : ids.Split(',').Select(id => GameData.Stages.First(s => s.Id == id)).ToList();

        static int PopOf(Unit u) => GameData.Current.Types.FirstOrDefault(t => t.Key == u.Type)?.Pop ?? 0;

        static string Team(Placement[] f) => string.Join("+", f.GroupBy(p => p.Kind).Select(g => g.Key + g.Count()));

        // Runs every item over the cores, two left for the machine's other work (SP_CORES sets the number), results in the items' order.
        static TOut[] Each<TIn, TOut>(IReadOnlyList<TIn> items, Func<TIn, TOut> run)
        {
            var done = new TOut[items.Count];
            var cores = int.TryParse(Environment.GetEnvironmentVariable("SP_CORES"), out var c) ? c : Math.Max(1, Environment.ProcessorCount - 2);
            // One by one, not in ranges: a long stage takes ten times a short one.
            Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, items.Count), EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = cores }, i => done[i] = run(items[i]));
            return done;
        }

        sealed class Pick { public Placement[] F; public List<string> Wish; public List<Mc.Result> Games = new List<Mc.Result>(); }

        sealed class Pool
        {
            public readonly Stage Stage;
            public List<Pick> All;
            readonly Random rng;
            readonly int num, gold;
            readonly UnitType[] kinds;
            readonly List<Hex> cells;

            public Pool(Stage s, int n, int seed)
            {
                Stage = s; num = GameData.Current.Number(s); rng = new Random(seed * 1000 + num);
                gold = GameData.Current.CampaignStages.Take(num - 1).Sum(x => x.Reward);
                kinds = GameData.Current.Roster(s, 0).Select(GameData.Type).ToArray();
                var b = new Battle(s, null, new Placement[0]);
                cells = b.Board.Cells.Where(h => b.InDeploy(h) && b.UnitAt(h) == null).ToList();
                var ups = kinds.Where(t => t.UnlockAt < num).SelectMany(t => GameData.Branches(t.Key)).Select(u => u.Id).ToList();
                All = Enumerable.Range(0, n).Select(_ => new Pick { F = Build(s, rng).f, Wish = ups.OrderBy(x => rng.Next()).ToList() }).ToList();
            }

            // Down the wish list, only for kinds it fields, whatever the gold still pays for.
            public string[] Bought(Pick c)
            {
                var left = gold;
                return c.Wish.Select(id => GameData.Upgrades.First(u => u.Id == id)).Where(u => { if (u.Cost > left || !c.F.Any(p => p.Kind == u.Unit)) return false; left -= u.Cost; return true; }).Select(u => u.Id).ToArray();
            }

            // Best first. A build with few games counts as partly average, so one lucky game does not carry it.
            public void Next(int n, bool grow)
            {
                var avg = All.SelectMany(c => c.Games).Average(g => g.Left);
                All = All.OrderByDescending(c => (c.Games.Sum(g => g.Left) + 4 * avg) / (c.Games.Count + 4)).DistinctBy(c => string.Join(" ", c.F.Select(p => $"{p.Kind}@{p.Col},{p.Row}").Concat(Bought(c)).OrderBy(x => x, StringComparer.Ordinal))).ToList();
                if (!grow) return;
                All = All.Take(n / 4).ToList(); var keep = All.Count;
                for (var i = 0; All.Count < n; i++) All.Add(Change(All[i % keep]));
            }

            Pick Change(Pick old)
            {
                var f = old.F.ToList();
                var wish = old.Wish.ToList();
                for (var edits = 1 + rng.Next(3); edits > 0; edits--)
                {
                    var what = rng.Next(4);
                    if (what < 2) { f.RemoveAt(rng.Next(f.Count)); Fill(f); }
                    else if (what == 2)
                    {
                        int i = rng.Next(f.Count); var to = cells[rng.Next(cells.Count)]; var j = f.FindIndex(p => p.Col == to.Col && p.Row == to.Row); var was = f[i];
                        f[i] = new Placement(was.Kind, to.Col, to.Row);
                        if (j >= 0 && j != i) f[j] = new Placement(f[j].Kind, was.Col, was.Row);
                    }
                    else if (wish.Count > 0)
                    {
                        var mine = wish.Where(id => f.Any(p => p.Kind == GameData.Upgrades.First(u => u.Id == id).Unit)).ToList();
                        if (mine.Count == 0) continue;
                        var up = mine[rng.Next(mine.Count)]; wish.Remove(up); wish.Insert(0, up);
                    }
                }
                return new Pick { F = f.ToArray(), Wish = wish };
            }

            void Fill(List<Placement> f)
            {
                while (true)
                {
                    var pop = Stage.Pop - f.Sum(p => GameData.Type(p.Kind).Pop);
                    var fit = kinds.Where(t => t.Pop <= pop).ToList();
                    var free = cells.Where(h => !f.Any(p => p.Col == h.Col && p.Row == h.Row)).ToList();
                    if (fit.Count == 0 || free.Count == 0) return;
                    var at = free[rng.Next(free.Count)];
                    f.Add(new Placement(fit[rng.Next(fit.Count)].Key, at.Col, at.Row));
                }
            }
        }

        // Two to four kinds in random numbers, and for half of them one upgrade.
        static (Placement[] f, string[] up) Build(Stage s, Random rng)
        {
            string force = Environment.GetEnvironmentVariable("SP_FORCE"), ban = Environment.GetEnvironmentVariable("SP_BAN");
            var roster = GameData.Current.Roster(s, 0);
            var kinds = roster.Where(k => k != ban && k != force).OrderBy(_ => rng.Next()).Take(Math.Min(roster.Length, 2 + rng.Next(3))).ToList();
            if (!string.IsNullOrEmpty(force)) kinds.Insert(0, force);
            var spec = string.Join(" ", kinds.Select((k, j) => j == 0 || rng.Next(3) == 0 ? k + ":" + (j == 0 && !string.IsNullOrEmpty(force) ? 2 : 1 + rng.Next(3)) : k + ":*"));
            if (!spec.Contains("*")) spec += " " + roster[rng.Next(Math.Min(2, roster.Length))] + ":*";
            var f = Comp(s, spec);
            var up = f.Select(p => p.Kind).Distinct().Where(k => GameData.Type(k).UnlockAt < GameData.Current.Number(s) && rng.Next(2) == 0)
                .Select(k => { var br = GameData.Branches(k); return br.Length == 0 ? null : br[rng.Next(br.Length)].Id; }).Where(x => x != null).ToArray();
            return (f, up);
        }

        // "knight:2 archer:1 pspear:* parcher:*": fixed counts first, then the starred kinds in turn until the population cap.
        // Melee stands on the deploy hexes nearest the enemy, sturdiest first; ranged and support behind them.
        static Placement[] Comp(Stage s, string spec)
        {
            var picks = new List<UnitType>(); var pop = 0;
            bool Add(string k)
            {
                if (!GameData.Current.Roster(s, 0).Contains(k)) return false;
                var t = GameData.Type(k);
                if (pop + t.Pop > s.Pop) return false;
                picks.Add(t); pop += t.Pop; return true;
            }
            var parts = spec.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':')).ToList();
            foreach (var p in parts.Where(p => p[1] != "*")) for (var i = 0; i < int.Parse(p[1]); i++) Add(p[0]);
            var fill = parts.Where(p => p[1] == "*").Select(p => p[0]).ToList();
            for (var any = true; any && fill.Count > 0;) { any = false; foreach (var k in fill) any |= Add(k); }
            var b = new Battle(s, null, new Placement[0]);
            var foes = s.Enemies.Where(e => e.Arrive == 0 && e.Wave == null).Select(e => new Hex(e.Col, e.Row)).ToList();
            var cells = b.Board.Cells.Where(h => b.InDeploy(h) && b.UnitAt(h) == null).OrderBy(h => foes.Min(e => Hex.Distance(h, e))).ThenBy(h => Math.Abs(h.Col - b.Board.Cols / 2)).ToList();
            var order = picks.OrderBy(t => t.Rng > 1 || t.Heal > 0 ? 1 : 0).ThenByDescending(t => t.Hp).ToList();
            return order.Take(cells.Count).Select((t, i) => new Placement(t.Key, cells[i].Col, cells[i].Row)).ToArray();
        }

        static Placement[] FormationFor(Stage s, string f) => string.IsNullOrEmpty(f) ? null : f.StartsWith("comp:") ? Comp(s, f.Substring(5)) : StageConsole.Formation(f);

        static string SessionPath(string name) => File.Exists(name) ? name : Path.Combine(Directory.CreateDirectory(Path.Combine(Root, "plays")).FullName, name + ".play");

        static Battle Open(string session, out string path)
        {
            path = SessionPath(session);
            var lines = File.ReadAllLines(path);
            var head = lines[0].Split('|');
            var stage = GameData.Stages.First(x => x.Id == head[0]);
            var up = head.Length > 2 && head[2].Length > 0 ? head[2].Split(',') : null;
            StageConsole.B = new Battle(stage, up, head.Length > 1 && head[1].Length > 0 ? StageConsole.Formation(head[1]) : null);
            foreach (var l in lines.Skip(1)) foreach (var c in l.Split(';')) if (c.Trim().Length > 0) StageConsole.Do(c.Trim());
            return StageConsole.B;
        }

        // Every ally that has not acted hits the weakest awake enemy in reach, ones it can kill first.
        static IEnumerable<string> Auto(Battle b)
        {
            foreach (var u in b.Units.Where(x => x.Side == Side.Ally && x.Role != Role.Escort).ToList())
            {
                if (!b.Units.Contains(u) || u.Acted || u.Atk <= 0 || b.Phase != Phase.Player) continue;
                var t = b.Enemies.Where(e => !e.Asleep && b.InRange(u, u.Pos, e.Pos)).OrderBy(e => e.Hp).FirstOrDefault();
                if (t != null) yield return $"a {u.Id} {t.Id}";
            }
        }

        static string Names(string s)
        {
            s = Regex.Replace(s, @"name\.numbered\(unit\.(\w+)\.name,(\d+)\)", "$1$2");
            return s.Replace(".name", "").Replace("log.", "").Replace("unit.", "").Replace("skeleton", "sk").Replace("stage.", "");
        }

        static string Short(string r) => Names(string.Join(" / ", r.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !Regex.IsMatch(l, @"^(ALLY|ENEMY|CORPSE|ESCORT|turn) "))));

        internal static string Compact(string state)
        {
            var sb = new StringBuilder();
            foreach (var l0 in state.Split('\n'))
            {
                var l = Regex.Replace(l0.TrimEnd(), " +", " ");
                var m = Regex.Match(l, @"^(ALLY|ENEMY) (\d+) (\w+) (\S+) hp (\S+) atk (\d+) def (\d+) mov (\d+) rng (\d+)(.*)$");
                if (m.Success)
                {
                    var g = m.Groups;
                    l = $"{g[1].Value[0]}{g[2].Value} {g[3].Value.Replace("skeleton", "sk")} {g[4].Value} {g[5].Value} a{g[6].Value}d{g[7].Value}m{g[8].Value}r{g[9].Value}{g[10].Value}";
                }
                sb.Append(l0.StartsWith("  ") || l0.StartsWith("   ") ? l0.TrimEnd() : l).Append('\n');
            }
            return sb.ToString();
        }
    }
}
