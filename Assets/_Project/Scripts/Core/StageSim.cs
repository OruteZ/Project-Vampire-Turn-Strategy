using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VampireSpawn.Core
{
    // #113 plan 6: plays each stage with its sample formation and a plain bot, to catch stages that end too fast, never end, or soft-lock.
    // A bot is weaker than a person, so this only flags extremes; it says nothing about fun. Run: script eval "return VampireSpawn.Core.StageSim.Report();"
    public static class StageSim
    {
        public const int TurnCap = 40;

        public readonly struct Run
        {
            public readonly string Stage;
            public readonly bool Won;
            public readonly Ending? End;
            public readonly int Turns, Lost, Risen, Killed, PeakEnemies;

            public Run(string stage, bool won, Ending? end, int turns, int lost, int risen, int killed, int peak)
            {
                Stage = stage; Won = won; End = end; Turns = turns; Lost = lost; Risen = risen; Killed = killed; PeakEnemies = peak;
            }
        }

        public static string Report(string only = null)
        {
            var sb = new StringBuilder("stage | end | turns | lost | risen | minions killed | peak enemies\n");
            foreach (var s in GameData.Stages.Where(s => only == null || s.Id == only))
            {
                var r = Play(s);
                sb.Append($"{r.Stage} | {(r.End?.ToString() ?? "unfinished")} | {r.Turns} | {r.Lost} | {r.Risen} | {r.Killed} | {r.PeakEnemies}\n");
            }
            return sb.ToString();
        }

        public static Run Play(Stage stage, IEnumerable<string> owned = null, IEnumerable<Placement> formation = null)
        {
            var b = new Battle(stage, owned, formation);
            b.Start();
            var peak = b.Enemies.Count();
            while ((b.Phase == Phase.Player || b.Reinforcing) && b.Turn <= TurnCap)
            {
                if (b.Reinforcing) { Reinforce(b); b.Start(); }
                foreach (var u in b.Units.Where(x => x.Side == Side.Ally).ToList())
                    if (b.Phase == Phase.Player && b.Units.Contains(u)) Act(b, u);
                if (b.Phase != Phase.Player) break;
                b.EndTurn();
                peak = System.Math.Max(peak, b.Enemies.Count());
            }
            var won = b.Won == true;
            return new Run(stage.Id, won, b.Ending, b.Turn, b.Stats.Lost, b.Stats.Risen, b.MinionsKilled, peak);
        }

        // docs/systems/reinforce.md: fill the open hexes with the dearest type that still fits, but no silver unit: the bot plays their skills poorly, and they would take every slot. Returns what it placed.
        public static List<Placement> Reinforce(Battle b)
        {
            var placed = new List<Placement>();
            foreach (var h in b.Board.Cells.Where(b.InDeploy))
            {
                if (b.UnitAt(h) != null) continue;
                var kind = b.Kinds.Select(GameData.Type).Where(t => !t.Skills.Any(a => a is Ability.Bolt or Ability.Bell or Ability.Chain)).OrderByDescending(t => t.Pop).Select(t => t.Key).FirstOrDefault(k => b.Place(k, h).Ok);
                if (kind == null) break;
                placed.Add(new Placement(kind, h.Col, h.Row));
            }
            return placed;
        }

        // Attack what it can reach, else walk toward the nearest awake enemy (the escort walks to its nearest destination), then attack again if now in reach.
        static void Act(Battle b, Unit u)
        {
            if (u.Auto) return;
            if (b.Course().To == u.Pos) foreach (var h in b.Board.Neighbors(u.Pos)) if (b.Move(u.Id, h).Ok) break;
            if (u.Role == Role.Escort)
            {
                var dest = b.Stage.Spots.OrderBy(h => Hex.Distance(u.Pos, h)).FirstOrDefault();
                Step(b, u, dest);
                return;
            }
            if (TryHit(b, u) || TryUse(b, u)) return;
            var foe = b.Enemies.Where(e => !e.Asleep && !b.Perched(e)).OrderBy(e => Hex.Distance(u.Pos, e.Pos)).FirstOrDefault()
                ?? b.Enemies.OrderBy(e => Hex.Distance(u.Pos, e.Pos)).FirstOrDefault();
            if (foe == null) return;
            Step(b, u, foe.Pos);
            if (b.Phase == Phase.Player && b.Units.Contains(u) && !TryHit(b, u)) TryUse(b, u);
        }

        // Breaks whatever blocks the way (docs/systems/props.md), or a caged enemy would never be reached.
        static bool TryUse(Battle b, Unit u)
        {
            var at = b.Board.Cells.Where(h => b.Board.At(h) >= Terrain.Boulder && b.CanUse(u, h)).Cast<Hex?>().FirstOrDefault();
            return at is Hex h && b.Use(u.Id, h).Ok;
        }

        // On a defence stage the bot never strays more than this from the defended hexes.
        const int Leash = 3;

        static bool Allowed(Battle b, Hex h) =>
            b.Stage.Goal != Goal.Defense || b.Stage.Spots.Length == 0 || b.Stage.Spots.Min(s => Hex.Distance(s, h)) <= Leash;

        static bool TryHit(Battle b, Unit u)
        {
            if (u.Acted) return false;
            var t = b.Enemies.Where(e => !e.Asleep && b.InRange(u, u.Pos, e.Pos)).OrderBy(e => e.Hp).FirstOrDefault();
            return t != null && b.Attack(u.Id, t.Id).Ok;
        }

        static void Step(Battle b, Unit u, Hex goal)
        {
            if (u.Moved) return;
            var reach = b.Reach(u);
            var next = b.Course().To;
            var ok = reach.Keys.Where(h => u.Role == Role.Escort || Allowed(b, h) && h != next).ToList();
            if (ok.Count == 0) return;
            var field = b.Board.DistField(new[] { goal }, Side.Ally, b.OccupantAt);
            int Left(Hex h) => field.TryGetValue(h, out var d) ? d : 1000 + Hex.Distance(h, goal);
            var best = ok.OrderBy(Left).ThenBy(h => reach[h]).First();
            if (best != u.Pos && Left(best) < Left(u.Pos)) b.Move(u.Id, best);
        }
    }
}
