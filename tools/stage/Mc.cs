using System;
using System.Collections.Generic;
using System.Linq;
using VampireSpawn.Core;

namespace StagePlay
{
    // A one-turn-lookahead player: each turn it thinks of many turns (who moves where, who hits whom), first at random, then small changes to the best one so far,
    // plays the enemy phase for each, and keeps the turn that leaves the best position.
    // It never plans two turns ahead, so a careful person beats it; it is a yardstick for comparing stages and formations, not a ceiling.
    public static class Mc
    {
        public sealed class Result
        {
            public Ending? End; public bool Won; public int Turns, Lost, Risen, Drained, Idle, FirstSpawn; public bool Bonus; public List<Cmd> Log;
            public List<double[]> Spread = new List<double[]>(); // per player turn, the sampled turn scores, sorted
            public double Left; // population alive at the end over all that was fielded, reinforcements too; 0 for a lost game
            public int Again; // second actions taken (Twice): zero means the bot never found a use for them
            public int LastBar, Off; // ally turns spent on a falling-back boss's last bar, and how far from its last perch it stood when the last turn began
            public int Seen, Untouched, LitTurns, AllyTurns; // enemies met (spawns aside), those left at full health, ally turns begun on a lit hex, ally turns
        }

        // ponytail: one fixed threshold in Score points (a pop is worth 20, so about half a pop). Measured 2026-12-01 on s1, s6, s12; refit when Score changes.
        public const double Near = 10;

        // Restricted play (docs/dev/stage-metrics.md 2, row 7): "hold" never leaves the deployment zone, "nokill" attacks nothing but the vampire,
        // "wait" keeps out of sleeping guards' sight once the boss has fallen back (21), "nocut" never strikes an ally (23).
        static readonly string Persona = Environment.GetEnvironmentVariable("SP_PERSONA") ?? "";

        // One order, written the way StageConsole reads it, so a saved game replays with `sp replay`.
        public readonly struct Cmd
        {
            public readonly string Op, Kind; public readonly int Id, Target; public readonly Hex At;
            Cmd(string op, int id, int target, Hex at, string kind) { Op = op; Id = id; Target = target; At = at; Kind = kind; }
            public static Cmd On(string op, int id, int target) => new Cmd(op, id, target, default, null);
            public static Cmd To(string op, int id, Hex at) => new Cmd(op, id, 0, at, null);
            public static Cmd Place(string kind, Hex at) => new Cmd("p", 0, 0, at, kind);
            public static readonly Cmd Go = new Cmd("go", 0, 0, default, null), End = new Cmd("end", 0, 0, default, null);

            public bool Do(Battle b) => (Op switch
            {
                "m" => b.Move(Id, At), "a" => b.Attack(Id, Target), "x" => b.Execute(Id, Target), "b" => b.Bury(Id, Target), "h" => b.Mend(Id, Target),
                "t" => b.SetTrap(Id, At), "l" => b.SetLamp(Id, At), "g" => b.HeapMound(Id, At), "u" => b.Use(Id, At), "v" => b.UseSilver(Id, Target),
                "p" => b.Place(Kind, At), "go" => b.Start(), "end" => b.EndTurn(), _ => throw new ArgumentException(Op),
            }).Ok;

            public override string ToString() => Op switch
            {
                "go" => Op, "end" => Op, "p" => $"p {Kind} {At}",
                "a" => $"a {Id} {Target}", "x" => $"x {Id} {Target}", "b" => $"b {Id} {Target}", "h" => $"h {Id} {Target}", "v" => $"v {Id} {Target}",
                _ => $"{Op} {Id} {At}",
            };
        }

        // The bot plays on copies (Battle.Fork). Playing the whole game again on a plain battle proves the copies kept to the rules.
        static void Verify(Stage s, string[] up, Placement[] f, List<Cmd> log, Battle end)
        {
            var b = new Battle(s, up, f);
            foreach (var c in log) if (!c.Do(b)) throw new InvalidOperationException($"{s.Id}: replay refused '{c}'. Does Battle.Fork (BattleSave.cs) copy every field?");
            if (b.Snapshot(_ => "") != end.Snapshot(_ => "")) throw new InvalidOperationException($"{s.Id}: replay ended differently. Does Battle.Fork (BattleSave.cs) copy every field?");
        }

        // SP_CAP: the turn a game is cut off at. 30 fits the one-screen stages; the long ones (#165) aim at 20-25 turns and need room above that.
        public static readonly int Cap = int.Parse(Environment.GetEnvironmentVariable("SP_CAP") ?? "45");

        // sp forks: what the first turn played must do about the marked allies.
        public enum Marked { Any, Cut, Leave }

        // One player turn as the bot saw it (sp trace): the position, every sampled score, and the best, middle and worst turn it thought of.
        public sealed class Look
        {
            public Battle Before; public double[] Scores;
            public List<(string name, double score, List<Cmd> plan, Battle after)> Picks = new List<(string, double, List<Cmd>, Battle)>();
        }

        // from: play on from this position instead of the start (its log is not known, so Log holds only what came after). states: gets the position at each player turn.
        public static Result Play(Stage s, string[] up, Placement[] f, int seed, int samples, Battle from = null, List<Battle> states = null, List<Look> looks = null, Marked first = Marked.Any)
        {
            var rng = new Random(seed);
            var log = new List<Cmd>();
            Battle b;
            if (from != null) b = from.Fork();
            else { b = new Battle(s, up, f).Fork(); Cmd.Go.Do(b); log.Add(Cmd.Go); }
            var start = b.Allies.Sum(PopOf);
            int idle = 0, firstSpawn = 0;
            var spread = new List<double[]>();
            var seen = new HashSet<int>();
            int lit = 0, allyTurns = 0, again = 0, lastBar = 0, off = 0;
            while (b.Phase != Phase.Over && b.Turn <= Cap)
            {
                if (b.Reinforcing)
                {
                    var came = StageSim.Reinforce(b);
                    start += came.Sum(p => GameData.Type(p.Kind).Pop);
                    log.AddRange(came.Select(p => Cmd.Place(p.Kind, new Hex(p.Col, p.Row)))); log.Add(Cmd.Go); Cmd.Go.Do(b);
                    continue;
                }
                if (b.Phase != Phase.Player) break;
                states?.Add(b.Fork());
                foreach (var e in b.Enemies.Where(e => e.Role != Role.Spawn)) seen.Add(e.Id);
                if (b.Vampire is Unit boss && boss.Bar > 0 && s.Boss.Perches.Length > 0 && b.NextPerch == null) { lastBar++; off = Hex.Distance(boss.Pos, s.Boss.Perches[^1]); }
                foreach (var a in b.Allies) { allyTurns++; if (b.Board.Lit(a.Pos)) lit++; }
                var tried = Search(b, rng, samples, first);
                if (first == Marked.Cut && !tried[0].Cut) return null;
                first = Marked.Any;
                spread.Add(tried.Where(t => t.Fresh).Select(t => Math.Max(-1000, Math.Min(1000, t.Score))).OrderBy(x => x).ToArray());
                var (best, after) = (tried[0].Plan, tried[0].After);
                if (looks != null)
                {
                    var look = new Look { Before = b.Fork(), Scores = tried.Select(x => x.Score).ToArray() };
                    foreach (var (name, x) in new[] { ("best", tried[0]), ("middle", tried[tried.Count / 2]), ("worst", tried[tried.Count - 1]) }) look.Picks.Add((name, x.Score, x.Plan, x.After));
                    looks.Add(look);
                }
                var before = b.Units.Select(u => u.Id).ToList();
                var turn = b.Turn;
                log.AddRange(best);
                again += best.Where(c => c.Op != "m" && c.Op != "end").GroupBy(c => c.Id).Sum(g => g.Count() - 1);
                b = after;
                // Idle: no one died over this ally turn and the enemy turn after it, and no ally attacked.
                if (!best.Any(c => c.Op == "a") && before.All(id => b.Find(id) != null)) idle++;
                if (firstSpawn == 0 && b.Stats.Risen > 0) firstSpawn = turn;
            }
            if (from == null) Verify(s, up, f, log, b);
            return new Result { End = b.Ending, Won = b.Won == true, Turns = b.Turn, Lost = b.Stats.Lost, Risen = b.Stats.Risen, Drained = b.Stats.Drained, Bonus = b.Won == true && b.BonusMet, Again = again, Idle = idle, FirstSpawn = firstSpawn, Log = log, Spread = spread,
                Left = b.Won == true ? b.Allies.Sum(PopOf) / (double)Math.Max(1, start) : 0,
                LastBar = lastBar, Off = off, Seen = seen.Count, Untouched = b.Enemies.Count(e => seen.Contains(e.Id) && e.Bar == 0 && e.Hp == e.MaxHp), LitTurns = lit, AllyTurns = allyTurns };
        }

        sealed class Try { public double Score; public bool Fresh, Cut; public List<Cmd> Plan = new List<Cmd>(); public List<int> Order; public Battle After; }

        // The turns thought of from b, best first: a fifth at random, the rest small changes to the best so far.
        // Measured (#208, docs/dev/stage-metrics.md 9): keeping more than one to change, or playing the best few a turn further, wins no more than spending the same time on more samples.
        static List<Try> Search(Battle b, Random rng, int samples, Marked marked)
        {
            // The same for every sample of the turn: no prop appears in play, and the turn's start is one position.
            var ahead = Ahead(b);
            var props = b.Board.Cells.Where(h => b.Board.At(h) == Terrain.Brazier || b.Board.At(h) >= Terrain.Boulder).ToList();
            var all = new List<Try>(samples);
            Try best = null;
            for (var i = 0; i < samples; i++)
            {
                var t = new Try { After = b.Fork(), Fresh = i * 5 < samples };
                Plan(t, rng, i == 0, ahead, props, t.Fresh ? null : best, marked);
                t.Cut = marked == Marked.Cut && b.Marks.All(m => t.After.Find(m) == null);
                if (Cmd.End.Do(t.After)) t.Plan.Add(Cmd.End); // refused when the turn itself won or lost the battle
                t.Score = Score(t.After) + rng.NextDouble() * 0.01 - (marked == Marked.Cut && !t.Cut ? 1e6 : 0);
                all.Add(t);
                if (best == null || t.Score > best.Score) best = t;
            }
            all.Sort((x, y) => y.Score.CompareTo(x.Score));
            return all;
        }

        // Where the party is headed (#165): random steps alone cross a one-screen stage, but not a road two or three screens long.
        static Func<Hex, int> Ahead(Battle b)
        {
            var ward = b.Units.FirstOrDefault(u => u.Role == Role.Escort);
            var awake = b.Enemies.Where(e => !e.Asleep).Select(e => e.Pos).ToList();
            return b.Stage.Goal == Goal.Defense ? Walk(b, b.Stage.Spots) : ward != null ? Walk(b, new[] { ward.Pos }) : awake.Count > 0 ? Walk(b, awake) : null;
        }

        // One turn, applied to its battle as it is built so every order is legal: random, or like another one with one to three units thinking again.
        static void Plan(Try into, Random rng, bool plain, Func<Hex, int> ahead, List<Hex> props, Try like, Marked marked)
        {
            var (b, plan) = (into.After, into.Plan);
            var queue = new List<int>();
            // An ally that hears the bell takes its turn again after everyone else.
            bool Do(Cmd c) { if (!c.Do(b)) return false; plan.Add(c); if (c.Op == "v" && b.Find(c.Target)?.Role == Role.Ally) queue.Add(c.Target); return true; }
            var order = like?.Order.ToList() ?? b.Units.Where(u => u.Side == Side.Ally && !u.Auto).Select(u => u.Id).OrderBy(_ => rng.Next()).ToList();
            var again = new List<int>();
            if (like != null)
                for (var n = rng.Next(6) is var d && d < 3 ? 1 : d < 5 ? 2 : 3; n > 0; n--)
                {
                    var id = order[rng.Next(order.Count)];
                    again.Add(id);
                    if (rng.Next(2) == 0) { order.Remove(id); order.Insert(rng.Next(order.Count + 1), id); }
                }
            into.Order = order;
            queue.AddRange(order);
            for (var q = 0; q < queue.Count; q++)
            {
                if (b.Phase != Phase.Player) break;
                var (id, late) = (queue[q], q >= order.Count);
                var u = b.Find(id);
                if (u == null) continue;
                // Keeps to the other turn's orders until one is refused, because someone before it did something else.
                // What it did before the bell belongs to its first turn, the rest to its second.
                var rang = like == null ? -1 : like.Plan.FindIndex(c => c.Op == "v" && c.Target == id);
                if (like != null && !again.Contains(id) && (!late || rang >= 0))
                {
                    var kept = true;
                    for (var i = late ? rang + 1 : 0; i < (late || rang < 0 ? like.Plan.Count : rang); i++)
                        if (like.Plan[i] is var c && c.Id == id && c.Op != "p" && !(kept = Do(c))) break;
                    if (kept) continue;
                    if (b.Phase != Phase.Player || u.Acted) continue;
                }
                if (u.Role == Role.Escort)
                {
                    var reach = b.ReachList(u).ConvertAll(x => x.hex);
                    // A person keeps the guide out of reach of the next enemy phase; without this the guide walks ahead of its guards and dies two turns later.
                    int Gap(Hex h) => b.Enemies.Select(e => Hex.Distance(h, e.Pos) - (e.Stance == Stance.Hold ? 0 : e.Mov) - b.Range(e, e.Pos)).DefaultIfEmpty(9).Min();
                    var safe = reach.Where(h => Gap(h) > 0).ToList();
                    if (safe.Count == 0) safe.Add(reach.OrderByDescending(Gap).First());
                    var to = rng.Next(3) == 0 ? safe[rng.Next(safe.Count)] : Nearest(safe, Walk(b, b.Stage.Spots, safe));
                    if (to != u.Pos) Do(Cmd.To("m", u.Id, to));
                    continue;
                }
                // A chain thrown before the walk leaves the walk to come back with.
                if (!plain && Persona != "hold" && u.Has(Ability.Chain) && b.Silver > 0 && rng.Next(3) == 0
                    && b.Units.Where(t => b.CanSilver(u, t)).OrderBy(_ => rng.Next()).FirstOrDefault() is Unit pulled) Do(Cmd.On("v", u.Id, pulled.Id));
                if (!plain && !u.Moved)
                {
                    var reach = b.ReachList(u).ConvertAll(x => x.hex);
                    if (Persona == "hold") reach.RemoveAll(h => h != u.Pos && b.Board.At(h) != Terrain.Deploy);
                    if (Persona == "wait" && b.Vampire is Unit boss && boss.Bar > 0) reach.RemoveAll(h => h != u.Pos && b.Enemies.Any(e => e.Role == Role.Minion && e.Stance == Stance.Guard && Hex.Distance(h, e.Pos) <= e.Alert && b.Board.Sees(e.Pos, h)));
                    if (reach.Count == 0) reach.Add(u.Pos);
                    var roll = rng.Next(10);
                    if (marked == Marked.Cut && rng.Next(2) == 0 && reach.FindAll(h => b.Marks.Select(b.Find).Any(p => p != null && p != u && b.InRange(u, h, p.Pos))) is { Count: > 0 } near) (roll, reach) = (6, near);
                    var hit = roll < 4 ? reach.FindAll(h => Strikes(b, u, h)) : null;
                    Hex to = u.Pos;
                    if (hit?.Count > 0) to = hit[rng.Next(hit.Count)];
                    else if (roll < 7) to = reach[rng.Next(reach.Count)];
                    else if (roll < 9 && ahead != null) to = Nearest(reach, ahead);
                    if (to != u.Pos) Do(Cmd.To("m", u.Id, to));
                }
                // Twice at most: some upgrades give a second action after a kill or a burial (Battle.ActAgain). A bell and a chain do not take the action, so one more.
                for (var n = 0; n < (u.Has(Ability.Chain) || u.Has(Ability.Bell) ? 3 : 2) && b.Phase == Phase.Player && b.Units.Contains(u) && !u.Acted; n++)
                {
                    var acts = new List<Cmd>();
                    var marks = new List<Unit>();
                    foreach (var e in b.Units) if (e.Side == Side.Enemy && !e.Asleep && b.InRange(u, u.Pos, e.Pos) && (Persona != "nokill" || e.Role == Role.Vampire)) marks.Add(e);
                    foreach (var e in marks.Count > 1 ? marks.OrderBy(e => e.Hp).Take(3) : marks) acts.Add(Cmd.On("a", u.Id, e.Id));
                    foreach (var c in b.Corpses) if (b.CanBury(u, c)) acts.Insert(0, Cmd.On("b", u.Id, c.Id));
                    if (u.Has(Ability.Mend)) foreach (var t in b.Units.Where(t => b.CanMend(u, t) && t.Hp < t.MaxHp).OrderBy(t => t.Hp).Take(2)) acts.Add(Cmd.On("h", u.Id, t.Id));
                    foreach (var prey in b.Marks.Select(b.Find).Where(p => p != null && p != u).ToList())
                        if (marked != Marked.Leave && Persona != "nocut" && b.InRange(u, u.Pos, prey.Pos) && (marked == Marked.Cut || b.Damage(u, prey) >= prey.Hp && rng.Next(4) == 0))
                            acts.Insert(marked == Marked.Cut ? 0 : acts.Count, Cmd.On("x", u.Id, prey.Id));
                    if (u.Has(Ability.Trap))
                    {
                        var foe = b.Enemies.Where(e => !e.Asleep).OrderBy(e => Hex.Distance(u.Pos, e.Pos)).FirstOrDefault();
                        var spot = foe == null ? (Hex?)null : b.Board.Neighbors(u.Pos).Where(h => b.CanTrap(u, h)).OrderBy(h => Hex.Distance(h, foe.Pos)).Select(h => (Hex?)h).FirstOrDefault();
                        if (spot.HasValue) acts.Add(Cmd.To("t", u.Id, spot.Value));
                    }
                    if (u.Has(Ability.Lamp))
                    {
                        // The spot next to the most allies.
                        var best = b.Board.Neighbors(u.Pos).Where(h => b.CanLamp(u, h))
                            .OrderByDescending(h => b.Allies.Count(a => Hex.Distance(a.Pos, h) <= Battle.LampRadius)).Select(h => (Hex?)h).FirstOrDefault();
                        if (best.HasValue) acts.Add(Cmd.To("l", u.Id, best.Value));
                    }
                    if (u.Has(Ability.Mound))
                    {
                        var foe = b.Enemies.Where(e => !e.Asleep).OrderBy(e => Hex.Distance(u.Pos, e.Pos)).FirstOrDefault();
                        var spot = foe == null ? (Hex?)null : b.Board.Neighbors(u.Pos).Where(h => b.CanMound(u, h)).OrderBy(h => Hex.Distance(h, foe.Pos)).Select(h => (Hex?)h).FirstOrDefault();
                        if (spot.HasValue) acts.Add(Cmd.To("g", u.Id, spot.Value));
                    }
                    foreach (var h in props.Where(h => b.CanUse(u, h))) acts.Add(Cmd.To("u", u.Id, h));
                    // First or last at even odds.
                    if (b.Silver > 0 && !(Persona == "hold" && u.Has(Ability.Chain))) foreach (var t in b.Units.Where(t => b.CanSilver(u, t)).OrderBy(_ => rng.Next()).Take(3).ToList())
                        acts.Insert(rng.Next(2) * acts.Count, Cmd.On("v", u.Id, t.Id));
                    if (acts.Count == 0) break;
                    Do(plain || rng.Next(10) < 6 ? acts[0] : acts[rng.Next(acts.Count)]);
                }
            }
        }

        // The bot sees one turn ahead, so it has to be told that silver is worth keeping. In Score points; 0, 1, 3 and 6 tried on s17-s20 on 2026-12-24 (#202).
        const double SilverWorth = 3;

        static bool Strikes(Battle b, Unit u, Hex from) { foreach (var e in b.Units) if (e.Side == Side.Enemy && !e.Asleep && b.InRange(u, from, e.Pos)) return true; return false; }

        // The first of those with the smallest value.
        static Hex Nearest(List<Hex> hexes, Func<Hex, int> far)
        {
            var (best, least) = (hexes[0], far(hexes[0]));
            foreach (var h in hexes) if (far(h) is var d && d < least) (best, least) = (h, d);
            return best;
        }

        // Walking distance to the nearest foe (straight-line distance parks the bot under a wall). A boulder, keg or fence in the way costs 3, so breaking it shortens the way.
        // to: the only hexes that will be asked about, so the search can stop there. The answer is good until the next call on this thread; without to it is the caller's to keep.
        static Func<Hex, int> Walk(Battle b, IEnumerable<Hex> from, IEnumerable<Hex> to = null)
        {
            var board = b.Board;
            var size = board.Cols * board.Rows;
            var dist = to == null || walked == null || walked.Length < size ? new int[size] : walked;
            if (to != null) walked = dist;
            Array.Fill(dist, Board.Far);
            var left = -1;
            if (to != null)
            {
                left = 0;
                if (asked == null || asked.Length < size) asked = new bool[size]; else Array.Clear(asked, 0, size);
                foreach (var h in to) if (!asked[board.Index(h)]) { asked[board.Index(h)] = true; left++; }
            }
            rings ??= new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            foreach (var l in rings) l.Clear();
            foreach (var h in from) { dist[board.Index(h)] = 0; rings[0].Add(board.Index(h)); }
            for (var d = 0; left != 0 && rings[0].Count + rings[1].Count + rings[2].Count + rings[3].Count > 0; d++)
            {
                var ring = rings[d & 3];
                for (var q = 0; q < ring.Count; q++)
                {
                    var i = ring[q];
                    if (dist[i] != d) continue;
                    if (left > 0 && asked[i]) { asked[i] = false; left--; }
                    foreach (var n in board.Near(i))
                    {
                        if (n < 0 || dist[n] <= d + 1) continue;
                        var t = board.At(n);
                        if (t == Terrain.Rock || t == Terrain.Gap || t == Terrain.Outside) continue;
                        // At most 3, one ring each. A half broken fence is nearer than a whole one, or no one would strike the first blow.
                        var nd = d + (Board.Toughness(t) > 0 ? 1 + (board.HpAt(board.HexAt(n)) + 2) / 3 : t >= Terrain.Boulder ? 3 : 1);
                        if (dist[n] <= nd) continue;
                        dist[n] = nd;
                        rings[nd & 3].Add(n);
                    }
                }
                ring.Clear();
            }
            return h => dist[board.Index(h)] is var d && d != Board.Far ? d : 30;
        }

        [ThreadStatic] static int[] walked;
        [ThreadStatic] static bool[] asked;
        [ThreadStatic] static List<int>[] rings;

        static int PopOf(Unit u) { foreach (var t in GameData.Current.Types) if (t.Key == u.Type) return t.Pop; return 3; }

        // parts (sp trace): the same sum split into allies, foes, bites (corpses and the marked ally), way and goal.
        public static double Score(Battle b, double[] parts = null)
        {
            if (b.Won == true) return 100000 - b.Turn * 10 - b.Stats.Lost * 50;
            if (b.Won == false) return -100000 + b.Turn;
            double s = 0, last = 0;
            void Part(int i) { if (parts != null) parts[i] += s - last; last = s; }
            foreach (var u in b.Units)
            {
                if (u.Role == Role.Ally)
                {
                    var pop = PopOf(u);
                    s += pop * 14 + pop * 6.0 * u.Hp / u.MaxHp;
                    if (b.Board.Lit(u.Pos)) s += 0.5;
                }
                else if (u.Role == Role.Escort)
                {
                    s += 30.0 * u.Hp / u.MaxHp - 4 * (u.Auto ? Math.Min(99, b.Course().Left) : Walk(b, b.Stage.Spots, new[] { u.Pos })(u.Pos));
                }
                else
                {
                    s -= u.Role == Role.Vampire ? 1.6 * (u.Hp + (b.BarsLeft - 1) * b.Stage.Boss.Hp) : u.Role == Role.Spawn ? 6 + 1.2 * u.Hp : 3 + 1.0 * u.Hp;
                }
                Part(u.Role == Role.Ally ? 0 : u.Role == Role.Escort ? 3 : 1);
            }
            s -= 12 * b.Corpses.Count;
            if (b.Silver > 0 && b.Allies.Any(u => u.Has(Ability.Bolt) || u.Has(Ability.Bell) || u.Has(Ability.Chain))) s += SilverWorth * b.Silver;
            // A marked guide is a lost battle one turn later.
            foreach (var prey in b.Marks.Select(b.Find).Where(p => p != null)) s -= prey.Role == Role.Escort ? 50000 : PopOf(prey) * 10;
            Part(2);
            var party = new List<Hex>();
            foreach (var u in b.Units) if (u.Role == Role.Ally) party.Add(u.Pos);
            if (b.Stage.Goal != Goal.Defense)
            {
                // A vampire walled into its crypt or behind a door that has not opened is no one to walk toward yet.
                var shut = b.Stage.Doors.Any(d => d.Hexes.Any(h => b.Board.At(h) == Terrain.Rock));
                var foes = b.Enemies.Where(e => !e.Asleep && !b.Perched(e) && (e.Role != Role.Vampire || !shut && b.Board.Neighbors(e.Pos).Any(b.Board.Walkable))).ToList();
                // When everyone left holds a post, nothing comes to the bot: walking in has to outweigh the first hits taken. A pack on guard comes once woken, so it does not count.
                // A boss in its last stand (boss-gimmicks.md 1-1 7) never comes, whoever else still does: gather just out of its reach, then go in together.
                var stand = foes.Any(e => e.Post != null && e.Role == Role.Vampire);
                // The flat sum outweighs the walk that opens up when the boss leaves, or the bot would rather not empty that bar.
                if (stand) { foes.RemoveAll(e => e.Post == null); s += 200; }
                var still = foes.All(e => e.Role == Role.Vampire || e.Stance == Stance.Hold);
                if (foes.Count > 0)
                {
                    var walk = Walk(b, foes.Select(e => e.Pos), party);
                    // Long stages (#165) keep their packs on guard a screen away: past 4 hexes the pull is strong, so the party walks up to the next pack instead of idling by a torch.
                    s -= party.Sum(h => { var d = walk(h); return (still ? 3.0 : stand ? 0.3 : 0.15) * d + (stand ? 1.5 : 0.25) * Math.Max(0, d - (stand ? 5 : 4)); });
                }
            }
            // Long stages (#165): the hexes to hold and the escort start a screen away from the party, and nothing above pulls the party toward them.
            if (b.Stage.Goal == Goal.Defense) { var far = Walk(b, b.Stage.Spots, party); s -= party.Sum(h => { var d = far(h); return 0.15 * d + 0.5 * Math.Max(0, d - 2); }); }
            if (b.Units.FirstOrDefault(u => u.Role == Role.Escort) is Unit ward) { var far = Walk(b, new[] { ward.Pos }, party); s -= 0.15 * party.Sum(far); }
            // A door that opens when someone reaches a hex: lean toward it, or the bot never finds the boss behind it.
            foreach (var t in b.Stage.Triggers.Where(t => t.Kind == TriggerKind.Reach && !b.Fired(t.Id) && t.Hexes.Length > 0))
                if (party.Count > 0) { var far = Walk(b, t.Hexes, party); s -= 1.5 * party.Min(far); }
            s += 25 * b.Stage.Triggers.Count(t => t.Kind == TriggerKind.Reach && b.Fired(t.Id));
            s -= b.Turn * 0.5;
            Part(3);
            return s;
        }
    }
}
