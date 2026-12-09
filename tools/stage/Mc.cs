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
            public Ending? End; public bool Won; public int Turns, Lost, Risen, Drained, Idle, FirstSpawn; public bool Bonus; public List<string> Log;
            public List<double[]> Spread = new List<double[]>(); // per player turn, the sampled turn scores, sorted
            public List<int> Marks = new List<int>(); // per player turn, how many log commands came before it
            public int Seen, Untouched, LitTurns, AllyTurns; // enemies met (spawns aside), those left at full health, ally turns begun on a lit hex, ally turns
        }

        // ponytail: one fixed threshold in Score points (a pop is worth 20, so about half a pop). Measured 2026-12-01 on s1, s6, s12; refit when Score changes.
        public const double Near = 10;

        // Restricted play (docs/dev/stage-metrics.md 2, row 7): "hold" never leaves the deployment zone, "nokill" attacks nothing but the vampire.
        static readonly string Persona = Environment.GetEnvironmentVariable("SP_PERSONA") ?? "";

        static Battle Rebuild(Stage s, string[] up, Placement[] f, List<string> log)
        {
            var b = new Battle(s, up, f);
            StageConsole.B = b;
            foreach (var c in log) StageConsole.Do(c);
            return b;
        }

        // SP_CAP: the turn a game is cut off at. 30 fits the one-screen stages; the long ones (#165) aim at 20-25 turns and need room above that.
        public static readonly int Cap = int.Parse(Environment.GetEnvironmentVariable("SP_CAP") ?? "45");

        public static Result Play(Stage s, string[] up, Placement[] f, int seed, int samples, int cap = 0, List<string> start = null)
        {
            if (cap == 0) cap = Cap;
            var rng = new Random(seed);
            var log = start ?? new List<string> { "go" };
            var b = Rebuild(s, up, f, log);
            int idle = 0, firstSpawn = 0;
            var spread = new List<double[]>();
            var marks = new List<int>();
            var seen = new HashSet<int>();
            int lit = 0, allyTurns = 0;
            while (b.Phase != Phase.Over && b.Turn <= cap)
            {
                if (b.Reinforcing) { log.AddRange(StageSim.Reinforce(b).Select(p => $"p {p.Kind} {p.Col},{p.Row}")); log.Add("go"); b = Rebuild(s, up, f, log); continue; }
                if (b.Phase != Phase.Player) break;
                List<string> best = null; var bestScore = double.MinValue;
                var scores = new double[samples];
                marks.Add(log.Count);
                foreach (var e in b.Enemies.Where(e => e.Role != Role.Spawn)) seen.Add(e.Id);
                foreach (var a in b.Allies) { allyTurns++; if (b.Board.Lit(a.Pos)) lit++; }
                for (var i = 0; i < samples; i++)
                {
                    var t = Rebuild(s, up, f, log);
                    var plan = Plan(t, rng, i == 0);
                    plan.Add("end"); StageConsole.Do("end");
                    var sc = Score(t) + rng.NextDouble() * 0.01;
                    if (sc > bestScore) { bestScore = sc; best = plan; }
                    scores[i] = Math.Max(-1000, Math.Min(1000, sc));
                }
                Array.Sort(scores);
                spread.Add(scores);
                var before = b.Units.Select(u => u.Id).ToList();
                var turn = b.Turn;
                log.AddRange(best);
                b = Rebuild(s, up, f, log);
                // Idle: no one died over this ally turn and the enemy turn after it, and no ally attacked.
                if (!best.Any(c => c.StartsWith("a ")) && before.All(id => b.Find(id) != null)) idle++;
                if (firstSpawn == 0 && b.Stats.Risen > 0) firstSpawn = turn;
            }
            return new Result { End = b.Ending, Won = b.Won == true, Turns = b.Turn, Lost = b.Stats.Lost, Risen = b.Stats.Risen, Drained = b.Stats.Drained, Bonus = b.Won == true && b.BonusMet, Idle = idle, FirstSpawn = firstSpawn, Log = log, Spread = spread, Marks = marks,
                Seen = seen.Count, Untouched = b.Enemies.Count(e => seen.Contains(e.Id) && e.Hp == e.MaxHp), LitTurns = lit, AllyTurns = allyTurns };
        }

        // One random turn, applied to b as it is built so every order is legal.
        static List<string> Plan(Battle b, Random rng, bool plain)
        {
            var plan = new List<string>();
            void Do(string c) { if (StageConsole.Do(c).Contains(" -> ok")) plan.Add(c); }
            var order = b.Units.Where(u => u.Side == Side.Ally).OrderBy(_ => rng.Next()).ToList();
            // Where the party is headed (#165): random steps alone cross a one-screen stage, but not a road two or three screens long.
            var ward = b.Units.FirstOrDefault(u => u.Role == Role.Escort);
            var awake = b.Enemies.Where(e => !e.Asleep).Select(e => e.Pos).ToList();
            var ahead = b.Stage.Goal == Goal.Defense ? Walk(b, b.Stage.Spots) : ward != null ? Walk(b, new[] { ward.Pos }) : awake.Count > 0 ? Walk(b, awake) : null;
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
                    if (to != u.Pos) Do($"m {u.Id} {to.Col},{to.Row}");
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
                    if (to != u.Pos) Do($"m {u.Id} {to.Col},{to.Row}");
                }
                if (b.Phase != Phase.Player || !b.Units.Contains(u) || u.Acted) continue;
                var acts = new List<string>();
                foreach (var e in b.Enemies.Where(e => !e.Asleep && b.InRange(u, u.Pos, e.Pos) && (Persona != "nokill" || e.Role == Role.Vampire)).OrderBy(e => e.Hp).Take(3)) acts.Add($"a {u.Id} {e.Id}");
                foreach (var c in b.Corpses.Where(c => b.CanBury(u, c))) { acts.Insert(0, $"b {u.Id} {c.Id}"); }
                foreach (var t in b.Units.Where(t => b.CanMend(u, t) && t.Hp < t.MaxHp).OrderBy(t => t.Hp).Take(2)) acts.Add($"h {u.Id} {t.Id}");
                if (b.EatTarget is int eat && b.Find(eat) is Unit prey && prey != u && b.InRange(u, u.Pos, prey.Pos) && b.Damage(u, prey) >= prey.Hp && rng.Next(4) == 0)
                    acts.Add($"x {u.Id} {prey.Id}");
                if (u.Has(Ability.Trap))
                {
                    var foe = b.Enemies.Where(e => !e.Asleep).OrderBy(e => Hex.Distance(u.Pos, e.Pos)).FirstOrDefault();
                    var spot = foe == null ? (Hex?)null : b.Board.Neighbors(u.Pos).Where(h => b.CanTrap(u, h)).OrderBy(h => Hex.Distance(h, foe.Pos)).Select(h => (Hex?)h).FirstOrDefault();
                    if (spot.HasValue) acts.Add($"t {u.Id} {spot.Value.Col},{spot.Value.Row}");
                }
                if (u.Has(Ability.Lamp))
                {
                    // The spot next to the most allies.
                    var best = b.Board.Neighbors(u.Pos).Where(h => b.CanLamp(u, h))
                        .OrderByDescending(h => b.Allies.Count(a => Hex.Distance(a.Pos, h) <= Battle.LampRadius)).Select(h => (Hex?)h).FirstOrDefault();
                    if (best.HasValue) acts.Add($"l {u.Id} {best.Value.Col},{best.Value.Row}");
                }
                if (u.Has(Ability.Mound))
                {
                    var foe = b.Enemies.Where(e => !e.Asleep).OrderBy(e => Hex.Distance(u.Pos, e.Pos)).FirstOrDefault();
                    var spot = foe == null ? (Hex?)null : b.Board.Neighbors(u.Pos).Where(h => b.CanMound(u, h)).OrderBy(h => Hex.Distance(h, foe.Pos)).Select(h => (Hex?)h).FirstOrDefault();
                    if (spot.HasValue) acts.Add($"g {u.Id} {spot.Value.Col},{spot.Value.Row}");
                }
                foreach (var h in b.Board.Cells.Where(h => b.CanUse(u, h))) acts.Add($"u {u.Id} {h.Col},{h.Row}");
                if (acts.Count == 0) continue;
                Do(plain || rng.Next(10) < 6 ? acts[0] : acts[rng.Next(acts.Count)]);
            }
            return plan;
        }

        // Walking distance to the nearest foe (straight-line distance parks the bot under a wall). A boulder, keg or fence in the way costs 3, so breaking it shortens the way.
        static Func<Hex, int> Walk(Battle b, IEnumerable<Hex> from)
        {
            var dist = new Dictionary<Hex, int>();
            var q = new Queue<Hex>();
            foreach (var h in from) { dist[h] = 0; q.Enqueue(h); }
            while (q.Count > 0)
            {
                var h = q.Dequeue();
                var d = dist[h];
                foreach (var n in b.Board.Neighbors(h))
                {
                    var t = b.Board.At(n);
                    if (t == Terrain.Rock || t == Terrain.Gap) continue;
                    var nd = d + (t >= Terrain.Boulder ? 3 : 1);
                    if (dist.TryGetValue(n, out var old) && old <= nd) continue;
                    dist[n] = nd;
                    q.Enqueue(n);
                }
            }
            return h => dist.TryGetValue(h, out var d) ? d : 30;
        }

        static int PopOf(Unit u) => GameData.Current.Types.FirstOrDefault(t => t.Key == u.Type)?.Pop ?? 3;

        static double Score(Battle b)
        {
            if (b.Won == true) return 100000 - b.Turn * 10 - b.Stats.Lost * 50;
            if (b.Won == false) return -100000 + b.Turn;
            double s = 0;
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
            }
            s -= 12 * b.Corpses.Count;
            // A marked guide is a lost battle one turn later.
            if (b.EatTarget is int eat && b.Find(eat) is Unit prey) s -= prey.Role == Role.Escort ? 50000 : PopOf(prey) * 10;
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
                if (b.Allies.Any()) s -= 1.5 * b.Allies.Min(a => Walk(b, t.Hexes)(a.Pos));
            s += 25 * b.Stage.Triggers.Count(t => t.Kind == TriggerKind.Reach && b.Fired(t.Id));
            return s - b.Turn * 0.5;
        }
    }
}
