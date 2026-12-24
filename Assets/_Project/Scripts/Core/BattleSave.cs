using System;
using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Core
{
    // docs/ui/battle-hud.md 6-4: Core has no randomness, so a battle is its inputs plus every accepted order replayed.
    [Serializable]
    public sealed class BattleSave
    {
        // DataSet.Stamp: the orders replay into another battle once the game data has changed.
        public int data;
        public string stage;
        public string[] upgrades;
        public string[] kinds;
        public string[] formation;
        public string[] orders;
    }

    public sealed partial class Battle
    {
        string[] savedFormation;
        readonly List<string> orders = new List<string>();
        public IReadOnlyList<string> Orders => orders;

        // A copy for looking ahead (tools/stage): it plays on by the same rules but keeps no events, log or orders.
        // A new field on Battle or Unit that changes in play must be copied here. The bot replays every game it played on a plain Battle and stops when the two differ.
        public Battle Fork() => new Battle(this);
        readonly bool quiet;

        Battle(Battle o)
        {
            quiet = true;
            Stage = o.Stage; Kinds = o.Kinds; Board = new Board(o.Board) { Bearers = Bearers }; upgrades = o.upgrades; savedFormation = o.savedFormation; StartFormation = o.StartFormation;
            Phase = o.Phase; Turn = o.Turn; moon = o.moon; moons = o.moons; Won = o.Won; Ending = o.Ending; MinionsKilled = o.MinionsKilled; nextId = o.nextId;
            PopCap = o.PopCap; SilverCap = o.SilverCap; Silver = o.Silver; Reinforcing = o.Reinforcing;
            Stats = new BattleStats { Lost = o.Stats.Lost, Executed = o.Stats.Executed, Risen = o.Stats.Risen, Drained = o.Stats.Drained };
            marks.AddRange(o.marks);
            units.Capacity = o.units.Count + 4;
            foreach (var u in o.units) units.Add(u.Copy());
            corpses.AddRange(o.corpses);
            traps.AddRange(o.traps);
            pending.AddRange(o.pending);
            owed.AddRange(o.owed);
            fired.UnionWith(o.fired);
            zone.UnionWith(o.zone);
            newcomers.UnionWith(o.newcomers);
            opened.UnionWith(o.opened);
            guarded.UnionWith(o.guarded);
            foreach (var n in o.numbered) numbered[n.Key] = n.Value;
        }

        CommandResult Kept(params object[] parts)
        {
            if (quiet) return Done();
            orders.Add(string.Join(" ", parts.Where(p => p != null)));
            return Done();
        }

        static Hex ArgHex(string[] a, int i) => new Hex(int.Parse(a[i]), int.Parse(a[i + 1]));
        static int ArgId(string[] a, int i) => int.Parse(a[i]);

        // Old moves checked only the destination. An extra deployment during replay would invalidate later orders.
        const string CampPath = "path";

        static readonly Dictionary<string, Func<Battle, string[], CommandResult>> Replay = new Dictionary<string, Func<Battle, string[], CommandResult>>
        {
            ["Place"] = (b, a) => b.Place(a[1], ArgHex(a, 2)),
            ["Recall"] = (b, a) => b.Recall(ArgId(a, 1)),
            ["Relocate"] = (b, a) => b.Relocate(ArgId(a, 1), ArgHex(a, 2)),
            ["ClearAllies"] = (b, a) => b.ClearAllies(a.Length > 1 ? a[1] : null),
            ["UseSample"] = (b, a) => b.UseSample(),
            ["Start"] = (b, a) => b.Start(),
            ["Move"] = (b, a) => b.Move(ArgId(a, 1), ArgHex(a, 2), countCrossings: a.Length > 4 && a[4] == CampPath),
            ["Swap"] = (b, a) => b.Swap(ArgId(a, 1), ArgId(a, 2)),
            ["Attack"] = (b, a) => b.Attack(ArgId(a, 1), ArgId(a, 2)),
            ["Execute"] = (b, a) => b.Execute(ArgId(a, 1), ArgId(a, 2)),
            ["Bury"] = (b, a) => b.Bury(ArgId(a, 1), ArgId(a, 2)),
            ["Mend"] = (b, a) => b.Mend(ArgId(a, 1), ArgId(a, 2)),
            ["SetTrap"] = (b, a) => b.SetTrap(ArgId(a, 1), ArgHex(a, 2)),
            ["SetLamp"] = (b, a) => b.SetLamp(ArgId(a, 1), ArgHex(a, 2)),
            ["HeapMound"] = (b, a) => b.HeapMound(ArgId(a, 1), ArgHex(a, 2)),
            ["Use"] = (b, a) => b.Use(ArgId(a, 1), ArgHex(a, 2)),
            ["UseSilver"] = (b, a) => b.UseSilver(ArgId(a, 1), ArgId(a, 2)),
            ["Wait"] = (b, a) => b.Wait(ArgId(a, 1)),
            ["EndTurn"] = (b, a) => b.EndTurn(),
        };

        public static IEnumerable<string> Replayable => Replay.Keys;

        public BattleSave Save() => new BattleSave
        {
            data = GameData.Current.Stamp,
            stage = Stage.Id,
            upgrades = upgrades.ToArray(),
            kinds = Kinds.ToArray(),
            formation = savedFormation.ToArray(),
            orders = orders.ToArray(),
        };

        // Null when the save was made on other game data or no longer fits the rules.
        public static Battle Load(BattleSave s)
        {
            try
            {
                var stage = GameData.Stages.FirstOrDefault(x => x.Id == s.stage);
                if (stage == null || s.data != GameData.Current.Stamp) return null;
                var formation = s.formation.Select(l => l.Split(' ')).Select(a => new Placement(a[0], int.Parse(a[1]), int.Parse(a[2]))).ToArray();
                var b = new Battle(stage, s.upgrades, formation, s.kinds?.Length > 0 ? s.kinds : null);
                foreach (var a in s.orders.Select(l => l.Split(' ')))
                    if (!Replay.TryGetValue(a[0], out var run) || !run(b, a).Ok) return null;
                return b;
            }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is IndexOutOfRangeException || e is NullReferenceException || e is OverflowException)
            {
                return null;
            }
        }
    }
}
