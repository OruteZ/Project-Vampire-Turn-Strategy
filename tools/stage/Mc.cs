using System;
using System.Collections.Generic;
using System.Linq;
using VampireSpawn.Core;

namespace StagePlay
{
    // A one-turn-lookahead player: each turn it tries many random orders (who moves where, who hits whom),
    // plays the enemy phase for each, and keeps the turn that leaves the best position.
    // It never plans two turns ahead, so a careful person beats it; it is a yardstick for comparing stages and formations, not a ceiling.
    public static class Mc
    {
        public sealed class Result
        {
            public Ending? End; public bool Won; public int Turns, Lost, Risen, Drained, Idle, FirstSpawn; public bool Bonus; public List<Cmd> Log;
            public List<double[]> Spread = new List<double[]>(); // per player turn, the sampled turn scores, sorted
            public double Left; // population alive at the end over all that was fielded, reinforcements too; 0 for a lost game
            public int Again; // second actions taken (Cleave, Twice): zero means the bot never found a use for them
            public int Seen, Untouched, LitTurns, AllyTurns; // enemies met (spawns aside), those left at full health, ally turns begun on a lit hex, ally turns
        }

        // ponytail: one fixed threshold in Score points (a pop is worth 20, so about half a pop). Measured 2026-12-01 on s1, s6, s12; refit when Score changes.
        public const double Near = 10;

        // Restricted play (docs/dev/stage-metrics.md 2, row 7): "hold" never leaves the deployment zone, "nokill" attacks nothing but the vampire.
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
                "t" => b.SetTrap(Id, At), "l" => b.SetLamp(Id, At), "g" => b.HeapMound(Id, At), "u" => b.Use(Id, At),
                "p" => b.Place(Kind, At), "go" => b.Start(), "end" => b.EndTurn(), _ => throw new ArgumentException(Op),
            }).Ok;

            public override string ToString() => Op switch
            {
                "go" => Op, "end" => Op, "p" => $"p {Kind} {At}",
                "a" => $"a {Id} {Target}", "x" => $"x {Id} {Target}", "b" => $"b {Id} {Target}", "h" => $"h {Id} {Target}",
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

        // One player turn as the bot saw it (sp trace): the position, every sampled score, and the best, middle and worst turn it thought of.
        public sealed class Look
        {
            public Battle Before; public double[] Scores;
            public List<(string name, double score, List<Cmd> plan, Battle after)> Picks = new List<(string, double, List<Cmd>, Battle)>();
        }

        // from: play on from this position instead of the start (its log is not known, so Log holds only what came after). states: gets the position at each player turn.
        public static Result Play(Stage s, string[] up, Placement[] f, int seed, int samples, Battle from = null, List<Battle> states = null, List<Look> looks = null)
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
            int lit = 0, allyTurns = 0, again = 0;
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
                var tried = looks == null ? null : new List<(double score, List<Cmd> plan, Battle after)>();
                List<Cmd> best = null; Battle after = null; var bestScore = double.MinValue;
                var scores = new double[samples];
                foreach (var e in b.Enemies.Where(e => e.Role != Role.Spawn)) seen.Add(e.Id);
                foreach (var a in b.Allies) { allyTurns++; if (b.Board.Lit(a.Pos)) lit++; }
                // The same for every sample of the turn: no prop appears in play, and the turn's start is one position.
                var ahead = Ahead(b);
                var props = b.Board.Cells.Where(h => b.Board.At(h) == Terrain.Brazier || b.Board.At(h) >= Terrain.Boulder).ToList();
                for (var i = 0; i < samples; i++)
                {
                    var t = b.Fork();
                    var plan = Plan(t, rng, i == 0, ahead, props);
                    if (Cmd.End.Do(t)) plan.Add(Cmd.End); // refused when the turn itself won or lost the battle
                    var sc = Score(t) + rng.NextDouble() * 0.01;
                    if (sc > bestScore) { bestScore = sc; best = plan; after = t; }
                    tried?.Add((sc, plan, t));
                    scores[i] = Math.Max(-1000, Math.Min(1000, sc));
                }
                Array.Sort(scores);
                spread.Add(scores);
                if (tried != null)
                {
                    tried = tried.OrderByDescending(x => x.score).ToList();
                    var look = new Look { Before = b.Fork(), Scores = tried.Select(x => x.score).ToArray() };
                    foreach (var (name, x) in new[] { ("best", tried[0]), ("middle", tried[tried.Count / 2]), ("worst", tried[tried.Count - 1]) }) look.Picks.Add((name, x.score, x.plan, x.after));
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
                Seen = seen.Count, Untouched = b.Enemies.Count(e => seen.Contains(e.Id) && e.Hp == e.MaxHp), LitTurns = lit, AllyTurns = allyTurns };
        }

        // Where the party is headed (#165): random steps alone cross a one-screen stage, but not a road two or three screens long.
        static Func<Hex, int> Ahead(Battle b)
        {
            var ward = b.Units.FirstOrDefault(u => u.Role == Role.Escort);
            var awake = b.Enemies.Where(e => !e.Asleep).Select(e => e.Pos).ToList();
            return b.Stage.Goal == Goal.Defense ? Walk(b, b.Stage.Spots) : ward != null ? Walk(b, new[] { ward.Pos }) : awake.Count > 0 ? Walk(b, awake) : null;
        }

        // One random turn, applied to b as it is built so every order is legal.
        static List<Cmd> Plan(Battle b, Random rng, bool plain, Func<Hex, int> ahead, List<Hex> props)
        {
            var plan = new List<Cmd>();
            void Do(Cmd c) { if (c.Do(b)) plan.Add(c); }
            var order = b.Units.Where(u => u.Side == Side.Ally).OrderBy(_ => rng.Next()).ToList();
            foreach (var u in order)
            {
                if (b.Phase != Phase.Player || !b.Units.Contains(u)) break;
                if (u.Role == Role.Escort)
                {
                    var reach = b.Reach(u).Keys.ToList();
                    var dest = b.Stage.Spots.OrderBy(h => Hex.Distance(u.Pos, h)).First();
                    // A person keeps the guide out of reach of the next enemy phase; without this the guide walks ahead of its guards and dies two turns later.
                    int Gap(Hex h) => b.Enemies.Select(e => Hex.Distance(h, e.Pos) - (e.Stance == Stance.Hold ? 0 : e.Mov) - b.Range(e, e.Pos)).DefaultIfEmpty(9).Min();
                    var safe = reach.Where(h => Gap(h) > 0).ToList();
                    if (safe.Count == 0) safe.Add(reach.OrderByDescending(Gap).First());
                    var way = Walk(b, b.Stage.Spots);
                    var to = rng.Next(3) == 0 ? safe[rng.Next(safe.Count)] : safe.OrderBy(way).First();
                    if (to != u.Pos) Do(Cmd.To("m", u.Id, to));
                    continue;
                }
                if (!plain && !u.Moved)
                {
                    var reach = b.Reach(u).Keys.Where(h => Persona != "hold" || h.Equals(u.Pos) || b.Board.At(h) == Terrain.Deploy).ToList();
                    if (reach.Count == 0) reach.Add(u.Pos);
                    var foes = b.Enemies.Where(e => !e.Asleep).ToList();
                    var hit = reach.Where(h => foes.Any(e => b.InRange(u, h, e.Pos))).ToList();
                    var roll = rng.Next(10);
                    Hex to = u.Pos;
                    if (roll < 4 && hit.Count > 0) to = hit[rng.Next(hit.Count)];
                    else if (roll < 7) to = reach[rng.Next(reach.Count)];
                    else if (roll < 9 && ahead != null) to = reach.OrderBy(ahead).First();
                    if (to != u.Pos) Do(Cmd.To("m", u.Id, to));
                }
                // Twice at most: some upgrades give a second action after a kill or a burial (Battle.ActAgain).
                for (var n = 0; n < 2 && b.Phase == Phase.Player && b.Units.Contains(u) && !u.Acted; n++)
                {
                    var acts = new List<Cmd>();
                    foreach (var e in b.Enemies.Where(e => !e.Asleep && b.InRange(u, u.Pos, e.Pos) && (Persona != "nokill" || e.Role == Role.Vampire)).OrderBy(e => e.Hp).Take(3)) acts.Add(Cmd.On("a", u.Id, e.Id));
                    foreach (var c in b.Corpses.Where(c => b.CanBury(u, c))) { acts.Insert(0, Cmd.On("b", u.Id, c.Id)); }
                    foreach (var t in b.Units.Where(t => b.CanMend(u, t) && t.Hp < t.MaxHp).OrderBy(t => t.Hp).Take(2)) acts.Add(Cmd.On("h", u.Id, t.Id));
                    foreach (var prey in b.Marks.Select(b.Find).Where(p => p != null && p != u).ToList())
                        if (b.InRange(u, u.Pos, prey.Pos) && b.Damage(u, prey) >= prey.Hp && rng.Next(4) == 0)
                            acts.Add(Cmd.On("x", u.Id, prey.Id));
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
                    if (acts.Count == 0) break;
                    Do(plain || rng.Next(10) < 6 ? acts[0] : acts[rng.Next(acts.Count)]);
                }
            }
            return plan;
        }

        // Walking distance to the nearest foe (straight-line distance parks the bot under a wall). A boulder, keg or fence in the way costs 3, so breaking it shortens the way.
        static Func<Hex, int> Walk(Battle b, IEnumerable<Hex> from)
        {
            var board = b.Board;
            var dist = new int[board.Cols * board.Rows];
            Array.Fill(dist, Board.Far);
            var q = queue ??= new Queue<int>();
            foreach (var h in from) { dist[board.Index(h)] = 0; q.Enqueue(board.Index(h)); }
            while (q.Count > 0)
            {
                var i = q.Dequeue();
                foreach (var n in board.Near(i))
                {
                    if (n < 0) continue;
                    var t = board.At(n);
                    if (t == Terrain.Rock || t == Terrain.Gap || t == Terrain.Outside) continue;
                    var nd = dist[i] + (t >= Terrain.Boulder ? 3 : 1);
                    if (dist[n] <= nd) continue;
                    dist[n] = nd;
                    q.Enqueue(n);
                }
            }
            return h => dist[board.Index(h)] is var d && d != Board.Far ? d : 30;
        }

        [ThreadStatic] static Queue<int> queue;

        static int PopOf(Unit u) => GameData.Current.Types.FirstOrDefault(t => t.Key == u.Type)?.Pop ?? 3;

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
                    s += 30.0 * u.Hp / u.MaxHp - 4 * Walk(b, b.Stage.Spots)(u.Pos);
                }
                else
                {
                    s -= u.Role == Role.Vampire ? 1.6 * u.Hp : u.Role == Role.Spawn ? 6 + 1.2 * u.Hp : 3 + 1.0 * u.Hp;
                }
                Part(u.Role == Role.Ally ? 0 : u.Role == Role.Escort ? 3 : 1);
            }
            s -= 12 * b.Corpses.Count;
            // A marked guide is a lost battle one turn later.
            foreach (var prey in b.Marks.Select(b.Find).Where(p => p != null)) s -= prey.Role == Role.Escort ? 50000 : PopOf(prey) * 10;
            Part(2);
            if (b.Stage.Goal != Goal.Defense)
            {
                // A vampire walled into its crypt or behind a door that has not opened is no one to walk toward yet.
                var shut = b.Stage.Doors.Any(d => d.Hexes.Any(h => b.Board.At(h) == Terrain.Rock));
                var foes = b.Enemies.Where(e => !e.Asleep && (e.Role != Role.Vampire || !shut && b.Board.Neighbors(e.Pos).Any(b.Board.Walkable))).ToList();
                // When everyone left holds a post, nothing comes to the bot: walking in has to outweigh the first hits taken. A pack on guard comes once woken, so it does not count.
                var still = foes.All(e => e.Role == Role.Vampire || e.Stance == Stance.Hold);
                if (foes.Count > 0)
                {
                    var walk = Walk(b, foes.Select(e => e.Pos));
                    // Long stages (#165) keep their packs on guard a screen away: past 4 hexes the pull is strong, so the party walks up to the next pack instead of idling by a torch.
                    s -= b.Allies.Sum(a => { var d = walk(a.Pos); return (still ? 3.0 : 0.15) * d + Math.Max(0, d - 4); });
                }
            }
            // Long stages (#165): the hexes to hold and the escort start a screen away from the party, and nothing above pulls the party toward them.
            if (b.Stage.Goal == Goal.Defense) { var far = Walk(b, b.Stage.Spots); s -= b.Allies.Sum(a => { var d = far(a.Pos); return 0.15 * d + Math.Max(0, d - 2); }); }
            if (b.Units.FirstOrDefault(u => u.Role == Role.Escort) is Unit ward) { var far = Walk(b, new[] { ward.Pos }); s -= 0.15 * b.Allies.Sum(a => far(a.Pos)); }
            // A door that opens when someone reaches a hex: lean toward it, or the bot never finds the boss behind it.
            foreach (var t in b.Stage.Triggers.Where(t => t.Kind == TriggerKind.Reach && !b.Fired(t.Id) && t.Hexes.Length > 0))
                if (b.Allies.Any()) { var far = Walk(b, t.Hexes); s -= 1.5 * b.Allies.Min(a => far(a.Pos)); }
            s += 25 * b.Stage.Triggers.Count(t => t.Kind == TriggerKind.Reach && b.Fired(t.Id));
            s -= b.Turn * 0.5;
            Part(3);
            return s;
        }
    }
}
