using System;
using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Core
{
    public enum Phase { Deploy, Player, Enemy, Over }
    public enum Role { Ally, Minion, Vampire, Spawn, Escort }
    public enum Ending { Slain, Held, Arrived, Wiped, Overrun, EscortFell }

    public sealed class Unit
    {
        public int Id { get; internal set; }
        public Role Role { get; internal set; }
        // Ally type key, or for a spawn the type it rose from. Null for minions and the vampire.
        public string Type { get; internal set; }
        // Minion type key; null for everything else.
        public string Minion { get; internal set; }
        public Message Name { get; internal set; }
        public Message Glyph { get; internal set; }
        public Message Origin { get; internal set; }
        public Hex Pos { get; internal set; }
        public int Hp { get; internal set; }
        public int MaxHp { get; internal set; }
        public int Atk { get; internal set; }
        public int Def { get; internal set; }
        public int Mov { get; internal set; }
        public int Rng { get; internal set; }
        public int Bane { get; internal set; }
        public int Heal { get; internal set; }
        public int MovedDist { get; internal set; }
        public int MovLeft => Moved ? 0 : System.Math.Max(0, Mov - MovedDist);
        public bool Moved { get; internal set; }
        public bool Acted { get; internal set; }
        // The one extra action of Cleave or Twice was used this turn.
        public bool ActedAgain { get; internal set; }
        public bool Asleep { get; internal set; }
        public bool JustRisen { get; internal set; }
        public int TrapsLaid { get; internal set; }
        public int LampsSet { get; internal set; }
        public int MoundsHeaped { get; internal set; }
        public bool Swapped { get; internal set; }
        // Heard the bell this turn (docs/content/units.md 3-4).
        public bool Rung { get; internal set; }
        public bool JustWoke { get; internal set; }
        public bool JustArrived { get; internal set; }
        // The guard group its horn wakes, and whether the horn is up (docs/systems/triggers.md 2-6).
        public string Horn { get; internal set; }
        public bool Blowing { get; internal set; }
        // The neighbour a shielded boss looks at (docs/systems/boss-gimmicks.md 2); null = no shield up.
        public Hex? Facing { get; internal set; }
        // Health bars emptied so far; Reeling: one emptied since the last enemy phase ended, so all damage is 1 (boss-gimmicks.md 1-1).
        public int Bar { get; internal set; }
        public bool Reeling { get; internal set; }
        // It has traded places this turn (boss-gimmicks.md 7).
        public bool Danced { get; internal set; }
        // An escort that goes by itself (docs/systems/goals.md 3-6).
        public bool Auto { get; internal set; }
        public Stance Stance { get; internal set; }
        public int Alert { get; internal set; }
        public string Group { get; internal set; }
        internal readonly List<Ability> abil = new List<Ability>();
        public IReadOnlyList<Ability> Abil => abil;

        public Side Side => Role == Role.Ally || Role == Role.Escort ? Side.Ally : Side.Enemy;
        public string Kind => Role == Role.Ally ? Type : Role == Role.Minion ? Minion : Role.ToString().ToLowerInvariant();
        public bool IsUndead => Role == Role.Vampire || Role == Role.Spawn;
        public bool Has(Ability a) => abil.Contains(a);
        internal Unit Copy() => (Unit)MemberwiseClone();
    }

    // A scout's trap (docs/content/units.md 3-2 함정). Enemies do not see it.
    public sealed class Trap
    {
        public int Id { get; internal set; }
        public Hex Pos { get; internal set; }
        public int Owner { get; internal set; }
        public int Damage { get; internal set; }
    }

    public sealed class Corpse
    {
        public int Id { get; internal set; }
        public Hex Pos { get; internal set; }
        public Message Name { get; internal set; }
        public Message Glyph { get; internal set; }
        public string Type { get; internal set; }
        public int MaxHp { get; internal set; }
        public int Atk { get; internal set; }
        public int Def { get; internal set; }
        public int Mov { get; internal set; }
    }

    public sealed class BattleStats
    {
        // Every ally gone, the ones in Executed too (docs/systems/goals.md 1-6).
        public int Lost { get; internal set; }
        public int Executed { get; internal set; }
        public int Risen { get; internal set; }
        public int Drained { get; internal set; }
    }

    public readonly struct LogEntry
    {
        public readonly Message Text;
        public readonly string Style;
        public LogEntry(Message text, string style) { Text = text; Style = style; }
    }

    public sealed partial class Battle
    {
        const int LogCap = 80;

        public readonly Stage Stage;
        public readonly string[] Kinds;
        public readonly Board Board;
        public readonly BattleStats Stats = new BattleStats();
        public Phase Phase { get; private set; } = Phase.Deploy;
        public int Turn { get; private set; } = 1;
        int moon;
        public int Moon { get => moon; private set => moon = value; }
        // Allies marked for the coming full moon, in the order they are bitten (docs/systems/full-moon.md 13); fallen ones stay listed.
        readonly List<int> marks = new List<int>();
        public IReadOnlyList<int> Marks => marks;
        // The first mark still standing, else the first one.
        public int? EatTarget => marks.Count == 0 ? (int?)null : marks.Where(id => Find(id) != null).DefaultIfEmpty(marks[0]).First();
        int moons;
        // docs/systems/full-moon.md 12: the population the next full moon takes; 0 = the stage has no demand.
        public int Demand => Stage.Demand == 0 ? 0 : Stage.Demand + moons;
        public bool? Won { get; private set; }
        public Ending? Ending { get; private set; }
        public IReadOnlyList<Placement> StartFormation { get; private set; } = Array.Empty<Placement>();

        readonly List<Unit> units = new List<Unit>();
        readonly List<Corpse> corpses = new List<Corpse>();
        readonly List<LogEntry> log = new List<LogEntry>();
        public IReadOnlyList<Unit> Units => units;
        public IReadOnlyList<Corpse> Corpses => corpses;
        public IReadOnlyList<Trap> Traps => traps;
        public Trap TrapAt(Hex h) => traps.FirstOrDefault(t => t.Pos == h);
        readonly List<Trap> traps = new List<Trap>();
        public IReadOnlyList<LogEntry> Log => log;

        readonly HashSet<string> upgrades;
        readonly List<Placement> pending = new List<Placement>();
        // Reinforcements not on the board yet, in stage order.
        public IReadOnlyList<Placement> Pending => pending;
        readonly HashSet<string> fired = new HashSet<string>();
        public bool Fired(string trigger) => fired.Contains(trigger);
        public int MinionsKilled { get; private set; }

        // docs/systems/reinforce.md 3: a reinforcement brings a fixed population and silver on top of the allies alive and the silver unspent, what was lost never comes back.
        public int PopCap { get; private set; }
        public int SilverCap { get; private set; }
        // What deployment left of the silver, to spend in battle (docs/content/units.md 3-4).
        public int Silver { get; private set; }
        public bool Reinforcing { get; private set; }
        readonly HashSet<Hex> zone = new HashSet<Hex>();
        readonly HashSet<int> newcomers = new HashSet<int>();
        readonly HashSet<Reinforcement> opened = new HashSet<Reinforcement>();
        readonly Dictionary<string, int> numbered = new Dictionary<string, int>();
        public IEnumerable<Reinforcement> Upcoming => Stage.Reinforcements.Where(r => !opened.Contains(r));
        public bool IsNewcomer(Unit u) => u != null && newcomers.Contains(u.Id);

        void OpenReinforcements()
        {
            var due = Upcoming.Where(r => fired.Contains(r.Trigger)).ToList();
            if (due.Count == 0) return;
            foreach (var r in due)
            {
                opened.Add(r);
                foreach (var h in r.Hexes) zone.Add(h);
            }
            PopCap = Used(t => t.Pop) + due.Sum(r => r.Pop);
            var silver = due.Sum(r => r.Silver);
            SilverCap = Used(t => t.Silver) + Silver + silver;
            newcomers.Clear();
            Reinforcing = true;
            Phase = Phase.Deploy;
            Emit(BattleEvent.Banner(BannerKind.Reinforce, new Message("banner.reinforce")));
            var pop = due.Sum(r => r.Pop);
            Say(silver > 0 ? new Message("log.reinforceSilver", pop, silver) : new Message("log.reinforce", pop), "t");
        }

        CommandResult FinishReinforcing()
        {
            foreach (var u in Allies.Where(IsNewcomer))
            {
                var n = numbered.TryGetValue(u.Type, out var k) ? k + 1 : 1;
                numbered[u.Type] = n;
                if (n > 1) u.Name = new Message("name.numbered", GameData.Type(u.Type).Name, n);
            }
            if (newcomers.Count > 0) Say(new Message("log.reinforced", newcomers.Count), "t");
            newcomers.Clear();
            zone.Clear();
            Reinforcing = false;
            Silver = SilverCap - Used(t => t.Silver);
            Phase = Phase.Player;
            return Done();
        }

        Unit Placed(Placement p, Hex at)
        {
            var u = MakeEnemy(p.Kind, at);
            u.Stance = p.Stance;
            u.Alert = p.Alert;
            u.Group = p.Group;
            if (p.Horn != null) { u.Horn = p.Horn; u.Name = new Message("hornblower.name"); u.Mov = 1; }
            return u;
        }

        // docs/systems/triggers.md 1-1..1-2. Effects wait for the next enemy phase start (Arrive).
        void Fire(Func<Trigger, bool> met)
        {
            Light(met);
            // 1-1 Called: whichever ally reinforcement was called first brings it, so it is asked after the rest.
            Light(t => t.Kind == TriggerKind.Called && Stage.Reinforcements.Any(r => fired.Contains(r.Trigger)));
        }

        void Light(Func<Trigger, bool> met)
        {
            foreach (var t in Stage.Triggers)
            {
                if (fired.Contains(t.Id) || !met(t)) continue;
                fired.Add(t.Id);
                if (Stage.Doors.Any(d => d.Trigger == t.Id) || Stage.Enemies.Any(e => e.Wave == t.Id))
                    Say(new Message("log.trigger", new Message("trigger.fired")), "k");
                if (Stage.Reinforcements.Any(r => r.Trigger == t.Id)) Emit(BattleEvent.ReinforcementCalled());
            }
        }
        readonly List<BattleEvent> events = new List<BattleEvent>();
        // Ids are never shown; only their order matters (creation order is acting order).
        int nextId = 1;

        // kinds: the types the player may field; null = the stage's own roster at first play (tools, tests).
        public Battle(Stage stage, IEnumerable<string> ownedUpgrades = null, IEnumerable<Placement> formation = null, IEnumerable<string> kinds = null)
        {
            Stage = stage;
            Kinds = (kinds ?? GameData.Current.Roster(stage, 0)).ToArray();
            Board = new Board(stage.Map) { Bearers = Bearers };
            upgrades = new HashSet<string>(ownedUpgrades ?? Array.Empty<string>());
            foreach (var id in upgrades)
                if (GameData.Upgrades.All(u => u.Id != id)) throw new ArgumentException("unknown upgrade " + id);
            foreach (var e in stage.Enemies)
                if (e.Kind == EnemyType.Corpse) corpses.Add(Fallen(new Hex(e.Col, e.Row)));
                else if (e.Reinforcement) pending.Add(e);
                else units.Add(Placed(e, new Hex(e.Col, e.Row)));
            if (stage.Escort is EscortStats es)
                units.Add(new Unit
                {
                    Id = nextId++, Role = Role.Escort, Name = stage.EscortName, Glyph = new Message("escort.glyph"), Pos = es.Start,
                    Hp = es.Hp, MaxHp = es.Hp, Def = es.Def, Mov = es.Mov, Auto = es.Auto,
                });
            PopCap = stage.Pop;
            SilverCap = stage.Silver;
            formation = (formation ?? stage.Sample).ToArray();
            savedFormation = formation.Select(a => $"{a.Kind} {a.Col} {a.Row}").ToArray();
            foreach (var a in formation)
                if (Kinds.Contains(a.Kind) && UnitAt(new Hex(a.Col, a.Row)) == null) units.Add(MakeAlly(a.Kind, new Hex(a.Col, a.Row)));
            TrimToCaps();
        }

        // The allies the player placed; the escort is not one of them (docs/systems/goals.md 1-2).
        public IEnumerable<Unit> Allies => units.Where(u => u.Role == Role.Ally);
        IEnumerable<Hex> Bearers() => Allies.Where(u => u.Has(Ability.Lantern)).Select(u => u.Pos);
        // The end-turn ring's number (battle-hud.md 3-6) and the end guide's cue (tutorial.md 2).
        public int AlliesToAct => Allies.Count(u => !u.Acted);
        public Unit Escort => First(Role.Escort);
        Unit First(Role role) { foreach (var u in units) if (u.Role == role) return u; return null; }
        public IEnumerable<Unit> Enemies => units.Where(u => u.Side == Side.Enemy);
        public Unit Vampire => First(Role.Vampire);
        // Ranged attacks (range 2 or more) need a clear line; a wall blocks it (hex-grid.md 4-1).
        // A melee blow does not reach a unit on a gap (triggers.md 2).
        public bool InRange(Unit u, Hex from, Hex to) => Hex.Distance(from, to) <= Range(u, from) && (u.Rng <= 1 ? Board.At(to) != Terrain.Gap : Board.Sees(from, to));
        public bool Perched(Unit u) => Board.At(u.Pos) == Terrain.Gap;
        // docs/systems/props.md 2: a tower lengthens a ranged unit's reach by one, either side.
        public int Range(Unit u, Hex from) => u.Rng + (u.Rng >= 2 && Board.At(from) == Terrain.Tower ? TowerReach : 0);
        // Plain loops: the bot asks these millions of times a game (docs/dev/stage-tools.md).
        public Unit UnitAt(Hex h) { foreach (var u in units) if (u.Pos == h) return u; return null; }
        public Corpse CorpseAt(Hex h) { foreach (var c in corpses) if (c.Pos == h) return c; return null; }
        public Unit Find(int id) { foreach (var u in units) if (u.Id == id) return u; return null; }
        public int Used(Func<UnitType, int> cost) => Allies.Sum(u => cost(GameData.Type(u.Type)));
        // docs/systems/waves.md 11: minions a burrow has yet to send do not count.
        public bool BonusMet => Stage.Bonus.IsMet(Turn, Stats.Drained, units.Any(u => u.Role == Role.Minion) || pending.Any(p => p.Every == 0), Stats.Lost);

        public Occupant OccupantAt(Hex h)
        {
            var u = UnitAt(h);
            if (u != null) return u.Side == Side.Ally ? Occupant.Ally : Occupant.Enemy;
            return CorpseAt(h) != null ? Occupant.Corpse : Occupant.Empty;
        }

        // OccupantAt of every hex by Board.Index, for path searches. Good until the next call on this thread.
        [ThreadStatic] static Occupant[] grid;
        Occupant[] Occupants()
        {
            var size = Board.Cols * Board.Rows;
            if (grid == null || grid.Length < size) grid = new Occupant[size];
            else Array.Clear(grid, 0, size);
            foreach (var c in corpses) grid[Board.Index(c.Pos)] = Occupant.Corpse;
            foreach (var u in units) grid[Board.Index(u.Pos)] = u.Side == Side.Ally ? Occupant.Ally : Occupant.Enemy;
            return grid;
        }

        // docs/systems/turn.md 2: what is left of the move; rough ground's free first step is only the turn's first.
        public Dictionary<Hex, int> Reach(Unit u) => ReachList(u).ToDictionary(r => r.hex, r => r.steps);
        internal List<(Hex hex, int steps)> ReachList(Unit u) => Board.Reachable(u.Pos, u.Mov - u.MovedDist, u.Side, Occupants(), u.MovedDist == 0);

        public bool InDeploy(Hex h) => Reinforcing ? zone.Contains(h) && Board.InBounds(h) && Board.Walkable(h) : Board.InBounds(h) && Board.At(h) == Terrain.Deploy;

        Unit MakeAlly(string kind, Hex at)
        {
            var t = GameData.Type(kind);
            var u = new Unit
            {
                Id = nextId++, Role = Role.Ally, Type = kind, Name = t.Name, Glyph = t.Glyph, Pos = at,
                Hp = t.Hp, MaxHp = t.Hp, Atk = t.Atk, Def = t.Def, Mov = t.Mov, Rng = t.Rng, Bane = t.Bane, Heal = t.Heal,
            };
            u.abil.AddRange(t.Skills);
            foreach (var up in GameData.Branches(kind))
            {
                if (!upgrades.Contains(up.Id)) continue;
                u.Hp += up.Mod.Hp; u.MaxHp += up.Mod.Hp; u.Atk += up.Mod.Atk; u.Def += up.Mod.Def;
                u.Mov += up.Mod.Mov; u.Rng += up.Mod.Rng; u.Bane += up.Mod.Bane; u.Heal += up.Mod.Heal;
                if (up.Ability != Ability.None) u.abil.Add(up.Ability);
            }
            return u;
        }

        Corpse Fallen(Hex at)
        {
            var m = GameData.Minion(EnemyType.Spawn);
            var t = GameData.Type(EnemyType.SpawnOf);
            return new Corpse { Id = nextId++, Pos = at, Name = t.Name, Type = t.Key, Glyph = t.Glyph, MaxHp = m.Hp, Atk = m.Atk, Def = m.Def, Mov = m.Mov };
        }

        Unit MakeEnemy(string kind, Hex at)
        {
            if (kind == EnemyType.Vampire)
            {
                var b = Stage.Boss;
                return new Unit
                {
                    Id = nextId++, Role = Role.Vampire, Name = Stage.BossName, Glyph = new Message("vampire.glyph"), Pos = at,
                    Hp = b.Hp, MaxHp = b.Hp, Atk = b.Atk, Def = b.Def, Mov = b.Mov, Rng = 1, Heal = b.Heal, Asleep = true,
                };
            }
            // A villager that rose before the battle began (docs/content/enemies.md 5): a real spawn, so allies it kills rise too.
            if (kind == EnemyType.Spawn)
            {
                var m = GameData.Minion(kind);
                var t = GameData.Type(EnemyType.SpawnOf);
                return new Unit
                {
                    Id = nextId++, Role = Role.Spawn, Type = t.Key, Name = new Message("name.spawn", t.Name), Glyph = t.Glyph, Origin = t.Name, Pos = at,
                    Hp = m.Hp, MaxHp = m.Hp, Atk = m.Atk, Def = m.Def, Mov = m.Mov, Rng = 1,
                };
            }
            var s = GameData.Minion(kind);
            return new Unit
            {
                Id = nextId++, Role = Role.Minion, Minion = kind, Name = s.Name, Glyph = s.Glyph, Pos = at,
                Hp = s.Hp, MaxHp = s.Hp, Atk = s.Atk, Def = s.Def, Mov = s.Mov, Rng = s.Rng,
            };
        }

        // Base type plus every owned upgrade, used by the roster and armory lines.
        public static Unit Preview(string kind, IEnumerable<string> ownedUpgrades) =>
            new Battle(GameData.Stages[0], ownedUpgrades).MakeAlly(kind, default);

        // An enemy still on its way, as it will stand on the board.
        public static Unit Preview(Placement p) => new Battle(GameData.Stages[0]).Placed(p, default);

        void TrimToCaps()
        {
            while (Used(t => t.Pop) > PopCap || Used(t => t.Silver) > SilverCap)
                units.Remove(Allies.Last());
        }

        void Emit(BattleEvent e) { if (!quiet) events.Add(e); }

        void Say(Message text, string style = "")
        {
            if (quiet) return;
            log.Insert(0, new LogEntry(text, style));
            if (log.Count > LogCap) log.RemoveAt(log.Count - 1);
            Emit(BattleEvent.Log(text, style));
        }

        static Message PhaseName(Phase p) => new Message("phase." + p.ToString().ToLowerInvariant());

        bool Begin(Phase phase, out CommandResult rejected)
        {
            events.Clear();
            rejected = Phase == phase ? default : CommandResult.Rejected(new Message("reason.notPhase", PhaseName(phase)));
            return Phase == phase;
        }

        CommandResult Done() => CommandResult.Done(events);

        public CommandResult Place(string kind, Hex at)
        {
            if (!Begin(Phase.Deploy, out var no)) return no;
            if (!Kinds.Contains(kind)) return CommandResult.Rejected(new Message("reason.typeNotAllowed"));
            if (!InDeploy(at) || UnitAt(at) != null) return CommandResult.Rejected(new Message("reason.cannotPlace"));
            var t = GameData.Type(kind);
            if (Used(x => x.Pop) + t.Pop > PopCap) return CommandResult.Rejected(new Message("reason.noPop"));
            if (Used(x => x.Silver) + t.Silver > SilverCap) return CommandResult.Rejected(new Message("reason.noSilver"));
            var made = MakeAlly(kind, at);
            units.Add(made);
            if (Reinforcing) newcomers.Add(made.Id);
            return Kept("Place", kind, at.Col, at.Row);
        }

        public CommandResult Recall(int id)
        {
            if (!Begin(Phase.Deploy, out var no)) return no;
            var u = Find(id);
            if (u == null || u.Role != Role.Ally || (Reinforcing && !IsNewcomer(u))) return CommandResult.Rejected(new Message("reason.noRecall"));
            units.Remove(u);
            newcomers.Remove(u.Id);
            return Kept("Recall", id);
        }

        public CommandResult Relocate(int id, Hex to)
        {
            if (!Begin(Phase.Deploy, out var no)) return no;
            var u = Find(id);
            if (u == null || u.Role != Role.Ally || (Reinforcing && !IsNewcomer(u))) return CommandResult.Rejected(new Message("reason.noRelocate"));
            if (!InDeploy(to))
            {
                units.Remove(u);
                newcomers.Remove(u.Id);
                Emit(BattleEvent.Hint(new Message("hint.recalled", u.Name)));
                return Kept("Relocate", id, to.Col, to.Row);
            }
            var o = UnitAt(to);
            if (o == null) u.Pos = to;
            else if (o.Role == Role.Ally && o != u && (!Reinforcing || IsNewcomer(o))) { var p = u.Pos; u.Pos = o.Pos; o.Pos = p; }
            return Kept("Relocate", id, to.Col, to.Row);
        }

        public CommandResult ClearAllies(string kind = null)
        {
            if (!Begin(Phase.Deploy, out var no)) return no;
            units.RemoveAll(u => u.Role == Role.Ally && (!Reinforcing || newcomers.Contains(u.Id)) && (kind == null || u.Type == kind));
            newcomers.RemoveWhere(id => Find(id) == null);
            return Kept("ClearAllies", kind);
        }

        // Unlike the constructor this does not filter by Kinds: the sample is the stage's own, so it is trusted.
        public CommandResult UseSample()
        {
            if (!Begin(Phase.Deploy, out var no)) return no;
            if (Reinforcing) return CommandResult.Rejected(new Message("reason.cannotPlace"));
            units.RemoveAll(u => u.Role == Role.Ally);
            foreach (var a in Stage.Sample)
                if (UnitAt(new Hex(a.Col, a.Row)) == null) units.Add(MakeAlly(a.Kind, new Hex(a.Col, a.Row)));
            TrimToCaps();
            return Kept("UseSample");
        }

        public CommandResult Start()
        {
            if (!Begin(Phase.Deploy, out var no)) return no;
            if (Reinforcing) { FinishReinforcing(); return Kept("Start"); }
            if (!Allies.Any()) return CommandResult.Rejected(new Message("reason.noAllies"));
            var count = Allies.GroupBy(u => u.Type).ToDictionary(g => g.Key, g => g.Count());
            foreach (var kv in count) numbered[kv.Key] = kv.Value;
            var index = new Dictionary<string, int>();
            foreach (var u in Allies)
            {
                if (count[u.Type] <= 1) continue;
                index[u.Type] = index.TryGetValue(u.Type, out var n) ? n + 1 : 1;
                u.Name = new Message("name.numbered", GameData.Type(u.Type).Name, index[u.Type]);
            }
            Silver = SilverCap - Used(t => t.Silver);
            StartFormation = Allies.Select(u => new Placement(u.Type, u.Pos.Col, u.Pos.Row)).ToArray();
            AllyTurn(Stage.Goal == Goal.Boss ? new Message("log.start", Stage.BossName) : new Message("log.startGoal", Stage.Objective));
            return Kept("Start");
        }

        void AllyTurn(Message line)
        {
            Phase = Phase.Player;
            var last = Stage.Goal == Goal.Defense && Turn == Stage.Hold;
            Say(line, "t");
            if (last) Say(new Message("log.lastTurn", Stage.Place), "h");
            Emit(BattleEvent.Banner(BannerKind.PlayerTurn, last ? new Message("banner.lastTurn") : new Message("banner.playerTurn", Turn)));
        }

        Unit Ready(int id)
        {
            var u = Find(id);
            return u != null && u.Side == Side.Ally && !u.Acted && !u.Auto ? u : null;
        }

        // docs/systems/turn.md 2-4: acting ends the unit's movement. An upgrade that moves after acting leaves Moved alone here.
        void Spend(Unit u) => u.Acted = u.Moved = true;

        public CommandResult Move(int id, Hex to) => Move(id, to, countCrossings: true);

        CommandResult Move(int id, Hex to, bool countCrossings)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Find(id);
            if (u == null || u.Side != Side.Ally || u.Moved || u.Auto) return CommandResult.Rejected(new Message("reason.cannotMove"));
            var steps = -1;
            if (to != u.Pos && OccupantAt(to) == Occupant.Empty)
                foreach (var r in ReachList(u)) if (r.hex == to) { steps = r.steps; break; }
            if (steps < 0) return CommandResult.Rejected(new Message("reason.cannotReach"));
            u.MovedDist += steps;
            u.Moved = u.MovedDist >= u.Mov;
            var path = Walk(u, to);
            var crossedCamp = false;
            Fire(t =>
            {
                if (t.Kind != TriggerKind.Reach) return false;
                if (t.Hexes.Contains(to)) return true;
                if (!countCrossings || path.Count < 2 || !t.Hexes.Any(path.Contains) || !Stage.Reinforcements.Any(r => r.Trigger == t.Id)) return false;
                crossedCamp = true;
                return true;
            });
            CheckEnd();
            return Kept("Move", id, to.Col, to.Row, crossedCamp ? CampPath : null);
        }

        // docs/systems/turn.md 1: two unmoved allies side by side trade hexes; each spends one step of its move.
        public bool CanSwap(Unit u, Unit o) => u != null && o != null && u != o && Phase == Phase.Player && Fresh(u) && Fresh(o)
            && Hex.Distance(u.Pos, o.Pos) == 1;

        static bool Fresh(Unit u) => u.Role == Role.Ally && !u.Moved && !u.Acted && !u.Swapped && u.MovedDist == 0;

        public CommandResult Swap(int id, int otherId)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Find(id);
            var o = Find(otherId);
            if (!CanSwap(u, o)) return CommandResult.Rejected(new Message("reason.cannotSwap"));
            var (a, b) = (u.Pos, o.Pos);
            foreach (var (x, to, from) in new[] { (u, b, a), (o, a, b) })
            {
                x.Pos = to;
                x.MovedDist = 1;
                x.Swapped = true;
                x.Moved = x.Mov <= 1;
                Emit(BattleEvent.Walk(x.Id, new[] { to }, from));
            }
            Say(new Message("log.swap", u.Name, o.Name), "h");
            Fire(t => t.Kind == TriggerKind.Reach && (t.Hexes.Contains(a) || t.Hexes.Contains(b)));
            CheckEnd();
            return Kept("Swap", id, otherId);
        }

        public static bool CanMarch(Unit u) => u != null && u.Side == Side.Ally && !u.Auto && !u.Moved;
        // docs/ui/battle-hud.md 3-6: ending the turn asks while there are any.
        public int MovesLeft => Allies.Count(u => CanMarch(u) && !u.Acted);

        // docs/systems/turn.md 3: where allies sent together to goal stop, in the order they walk; those that stay are left out.
        // Every stop is a legal Move once the ones before it are made. shun: hexes nobody stops on.
        public List<(Unit unit, Hex to)> GroupPlan(IEnumerable<int> ids, Hex goal, ICollection<Hex> shun)
        {
            var plan = new List<(Unit, Hex)>();
            var group = ids.Select(Find).Where(CanMarch).ToList();
            if (group.Count == 0 || !Board.Walkable(goal) || OccupantAt(goal) == Occupant.Enemy) return plan;
            Dictionary<Hex, int> Field(Hex to) => Board.DistField(new[] { to }, Side.Ally, OccupantAt);
            static int Cost(Dictionary<Hex, int> field, Hex h) => field.TryGetValue(h, out var n) ? n : Board.Far;
            var toGoal = Field(goal);
            var step = group.Min(u => u.MovLeft);
            var occupied = (Occupant[])Occupants().Clone();
            var placed = new List<(int was, int now)>();
            Hex start = default, stop = default;
            Dictionary<Hex, int> toStart = null, toStop = null;
            foreach (var u in group.OrderBy(u => Cost(toGoal, u.Pos)).ThenBy(u => u.Id))
            {
                var was = Cost(toGoal, u.Pos);
                var open = Board.Reachable(u.Pos, step, u.Side, occupied, u.MovedDist == 0).Select(r => r.hex).Where(h => h != u.Pos && !shun.Contains(h)).ToList();
                var to = u.Pos;
                // OrderBy keeps the search order among equals.
                if (toStart == null)
                {
                    if (was == Board.Far) return plan;
                    to = open.Where(h => Cost(toGoal, h) < was).OrderBy(h => Cost(toGoal, h)).DefaultIfEmpty(u.Pos).First();
                    (start, stop) = (u.Pos, to);
                    (toStart, toStop) = (Field(start), Field(stop));
                }
                else if (Cost(toStart, u.Pos) != Board.Far)
                {
                    var ahead = placed.Where(p => p.was < was).Select(p => p.now).DefaultIfEmpty(0).Max();
                    open.RemoveAll(h => Cost(toGoal, h) < ahead);
                    var abreast = Hex.Shift(u.Pos, start, stop);
                    to = open.Contains(abreast) && Cost(toStop, abreast) <= Cost(toStart, u.Pos) ? abreast
                        : open.Where(h => Cost(toStop, h) < Cost(toStop, u.Pos)).OrderBy(h => Cost(toStop, h)).ThenBy(h => Hex.Distance(h, abreast)).DefaultIfEmpty(u.Pos).First();
                }
                placed.Add((was, Cost(toGoal, to)));
                if (to == u.Pos) continue;
                occupied[Board.Index(u.Pos)] = Occupant.Empty;
                occupied[Board.Index(to)] = Occupant.Ally;
                plan.Add((u, to));
            }
            return plan;
        }

        public CommandResult Attack(int id, int targetId)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Ready(id);
            var t = Find(targetId);
            if (u == null || t == null || t.Side != Side.Enemy || t.Asleep || !InRange(u, u.Pos, t.Pos))
                return CommandResult.Rejected(new Message("reason.cannotAttack"));
            var hit = Struck(t);
            ApplyHit(u, t);
            Spend(u);
            if (CheckEnd()) return Kept("Attack", id, targetId);
            if (!units.Contains(hit)) ActAgain(u, Ability.Cleave, "log.cleave");
            return Kept("Attack", id, targetId);
        }

        public const int BellRange = 3, LongBellRange = 5, ChainRange = 3;
        public static int ChainReach(Unit u) => ChainRange + (u.Has(Ability.LongChain) ? 1 : 0);

        // docs/content/units.md 3-4: a bolt is the unit's action; a bell and a chain take silver alone, so they may also follow it.
        public bool CanSilver(Unit u, Unit t) => u != null && t != null && u != t && Silver > 0 && u.Role == Role.Ally && (
            u.Has(Ability.Bolt) && !u.Acted && t.IsUndead && !t.Asleep && InRange(u, u.Pos, t.Pos)
            || u.Has(Ability.Bell) && t.Role == Role.Ally && !t.Rung && (t.MovedDist > 0 || t.Moved)
                && Hex.Distance(u.Pos, t.Pos) <= (u.Has(Ability.LongBell) ? LongBellRange : BellRange)
            || Chains(u, u.Pos, t));

        // From a hold hex it would put the foe on that hex and lose the battle there and then (goals.md 2).
        public bool Chains(Unit u, Hex from, Unit t) => u.Has(Ability.Chain) && t.Side == Side.Enemy && !t.Asleep && !Perched(t)
            && !(Stage.Goal == Goal.Defense && Stage.Spots.Contains(from)) && Hex.Distance(from, t.Pos) <= ChainReach(u) && Board.Sees(from, t.Pos);

        // The blow being struck or previewed is a silver bolt.
        bool bolt;

        public CommandResult UseSilver(int id, int targetId)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Find(id);
            var t = Find(targetId);
            if (!CanSilver(u, t)) return CommandResult.Rejected(new Message(Silver == 0 ? "reason.noSilver" : "reason.cannotSilver"));
            Silver--;
            if (u.Has(Ability.Bolt))
            {
                bolt = true;
                ApplyHit(u, t);
                bolt = false;
                Spend(u);
            }
            else if (u.Has(Ability.Bell))
            {
                t.Rung = true;
                t.Moved = t.Acted = t.ActedAgain = t.Swapped = false;
                t.MovedDist = 0;
                Emit(BattleEvent.Popup(t.Id, PopupKind.Bell, new Message("popup.bell"), u.Id));
                Say(new Message("log.bell", u.Name, t.Name), "h");
            }
            else
            {
                // Facing is a hex, so a shielded boss needs the same edge of its new one.
                var edge = t.Facing is Hex f ? t.Pos.AllNeighbors().ToList().IndexOf(f) : -1;
                (u.Pos, t.Pos) = (t.Pos, u.Pos);
                if (edge >= 0) t.Facing = t.Pos.AllNeighbors()[edge];
                Emit(BattleEvent.Popup(t.Id, PopupKind.Chain, new Message("popup.chain"), u.Id));
                Say(new Message("log.chain", u.Name, t.Name), "h");
                Fire(x => x.Kind == TriggerKind.Reach && x.Hexes.Contains(u.Pos));
            }
            CheckEnd();
            return Kept("UseSilver", id, targetId);
        }

        // The one extra action a turn: Cleave after a kill, Twice after a burial.
        void ActAgain(Unit u, Ability with, string log)
        {
            if (!u.Has(with) || u.ActedAgain) return;
            u.ActedAgain = true;
            u.Acted = false;
            Say(new Message(log, u.Name), "h");
        }

        public CommandResult Execute(int id, int targetId)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Ready(id);
            var t = Find(targetId);
            if (u == null || t == null || t.Role != Role.Ally || t == u || !InRange(u, u.Pos, t.Pos))
                return CommandResult.Rejected(new Message("reason.cannotExecute"));
            Strike(u, t, DeathCause.Execute);
            Spend(u);
            CheckEnd();
            return Kept("Execute", id, targetId);
        }

        public const int BuryRange = 2;

        public bool CanBury(Unit u, Corpse c) => u != null && c != null && u.Side == Side.Ally && !u.Acted && u.Has(Ability.Bury) && Hex.Distance(u.Pos, c.Pos) <= BuryRange;

        // docs/content/units.md 3-2.
        public CommandResult Bury(int id, int corpseId)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Ready(id);
            var c = corpses.FirstOrDefault(x => x.Id == corpseId);
            if (!CanBury(u, c)) return CommandResult.Rejected(new Message("reason.cannotBury"));
            corpses.Remove(c);
            Emit(BattleEvent.Buried(c.Id, c.Pos));
            Emit(BattleEvent.Popup(u.Id, PopupKind.Bury, new Message("popup.bury")));
            Say(new Message("log.bury", u.Name, c.Name), "h");
            Spend(u);
            ActAgain(u, Ability.Twice, "log.buryAgain");
            return Kept("Bury", id, corpseId);
        }

        // A ram is no body to mend (goals.md 3-6); people on the way are.
        public bool CanMend(Unit u, Unit t) => u != null && t != null && u != t && u.Side == Side.Ally && t.Side == Side.Ally && !t.Auto && !u.Acted
            && u.Has(Ability.Mend) && t.Hp < t.MaxHp && Hex.Distance(u.Pos, t.Pos) <= MendRange(u);

        public const int LongMendReach = 2;
        public static int MendRange(Unit u) => Rules.MendRange + (u.Has(Ability.LongMend) ? LongMendReach : 0);

        public int MendAmount(Unit u, Unit t) => Math.Min(u.Heal, t.MaxHp - t.Hp);

        public CommandResult Mend(int id, int targetId)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Ready(id);
            var t = Find(targetId);
            if (!CanMend(u, t)) return CommandResult.Rejected(new Message("reason.cannotMend"));
            var heal = MendAmount(u, t);
            t.Hp += heal;
            Emit(BattleEvent.HpChanged(t.Id, t.Hp));
            Emit(BattleEvent.Popup(t.Id, PopupKind.Heal, new Message("popup.heal", heal)));
            Say(new Message("log.mend", u.Name, t.Name, heal), "h");
            Spend(u);
            return Kept("Mend", id, targetId);
        }

        public const int TrapDamage = 3, BarbsDamage = 2, TrapsHeld = 3, SatchelHeld = 4;

        // A scout carries this many traps into a battle and gets none back.
        public static int TrapsCarried(Unit u) => u.Has(Ability.Satchel) ? SatchelHeld : TrapsHeld;
        public int TrapsLeft(Unit u) => TrapsCarried(u) - u.TrapsLaid;

        public bool CanTrap(Unit u, Hex h) => u != null && u.Side == Side.Ally && !u.Acted && u.Has(Ability.Trap) && TrapsLeft(u) > 0 && Hex.Distance(u.Pos, h) == 1
            && Board.InBounds(h) && Board.Walkable(h) && UnitAt(h) == null && CorpseAt(h) == null && TrapAt(h) == null;

        public CommandResult SetTrap(int id, Hex at)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Ready(id);
            if (!CanTrap(u, at)) return CommandResult.Rejected(new Message("reason.cannotTrap"));
            u.TrapsLaid++;
            traps.Add(new Trap { Id = nextId++, Pos = at, Owner = u.Id, Damage = TrapDamage + (u.Has(Ability.Barbs) ? BarbsDamage : 0) });
            Say(new Message("log.trapSet", u.Name), "h");
            Spend(u);
            return Kept("SetTrap", id, at.Col, at.Row);
        }

        public const int LampsHeld = 1, LampRadius = 1, MoundsHeld = 2;

        public int LampsLeft(Unit u) => LampsHeld - u.LampsSet;
        public int MoundsLeft(Unit u) => MoundsHeld - u.MoundsHeaped;

        bool FreeNext(Unit u, Hex h) => u != null && u.Side == Side.Ally && !u.Acted && Hex.Distance(u.Pos, h) == 1
            && Board.InBounds(h) && Board.Walkable(h) && UnitAt(h) == null && CorpseAt(h) == null && TrapAt(h) == null && !Board.Lamps.ContainsKey(h);

        public bool CanLamp(Unit u, Hex h) => FreeNext(u, h) && u.Has(Ability.Lamp) && LampsLeft(u) > 0;

        // Not on a defended hex or destination (it would win a defence by itself), nor on a light source or a brazier or tower it would bury.
        public bool CanMound(Unit u, Hex h) => FreeNext(u, h) && u.Has(Ability.Mound) && MoundsLeft(u) > 0
            && Board.At(h) is not (Terrain.Torch or Terrain.Sun or Terrain.Brazier or Terrain.Tower) && !Stage.Spots.Contains(h);

        public CommandResult SetLamp(int id, Hex at)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Ready(id);
            if (!CanLamp(u, at)) return CommandResult.Rejected(new Message("reason.cannotLamp"));
            u.LampsSet++;
            Board.SetLamp(at, LampRadius);
            Emit(BattleEvent.LampSet(at));
            Say(new Message("log.lampSet", u.Name), "h");
            Spend(u);
            return Kept("SetLamp", id, at.Col, at.Row);
        }

        public CommandResult HeapMound(int id, Hex at)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Ready(id);
            if (!CanMound(u, at)) return CommandResult.Rejected(new Message("reason.cannotMound"));
            u.MoundsHeaped++;
            Board.Heap(at);
            Emit(BattleEvent.Heaped(at));
            Say(new Message("log.moundSet", u.Name), "h");
            Spend(u);
            ActAgain(u, Ability.Twice, "log.buryAgain");
            return Kept("HeapMound", id, at.Col, at.Row);
        }

        public const int TowerReach = 1, BoulderDamage = 4, BoulderRoll = 3, KegDamage = 3;

        // docs/systems/props.md: a brazier is lit from next to it or on it, a boulder is pushed from next to it, a keg or a fence is hit from attack range.
        public bool CanUse(Unit u, Hex h)
        {
            if (u == null || u.Role != Role.Ally || u.Acted || !Board.InBounds(h)) return false;
            switch (Board.At(h))
            {
                case Terrain.Brazier: return Hex.Distance(u.Pos, h) <= 1 && UnitAt(h)?.Side != Side.Enemy;
                case Terrain.Boulder: return Hex.Distance(u.Pos, h) == 1;
                case Terrain.Keg: case Terrain.Fence: return InRange(u, u.Pos, h);
                default: return false;
            }
        }

        public CommandResult Use(int id, Hex at)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Ready(id);
            if (!CanUse(u, at)) return CommandResult.Rejected(new Message("reason.cannotUse"));
            var kind = Board.At(at);
            if (kind == Terrain.Brazier) Board.Kindle(at); else Board.Open(at);
            Emit(BattleEvent.PropUsed(u.Id, at, (int)kind));
            Say(new Message("log.prop." + kind.ToString().ToLowerInvariant(), u.Name), "h");
            if (kind == Terrain.Boulder) Roll(u, at);
            if (kind == Terrain.Keg) Burst(u, at);
            Spend(u);
            CheckEnd();
            return Kept("Use", id, at.Col, at.Row);
        }

        // Away from the pusher in a straight line, through units, until a blocked hex or the board edge.
        public List<Hex> RollPath(Hex pusher, Hex from)
        {
            int Q(Hex h) => h.Col;
            int R(Hex h) => h.Row - (h.Col - (h.Col & 1)) / 2;
            int dq = Q(from) - Q(pusher), dr = R(from) - R(pusher), q = Q(from), r = R(from);
            var path = new List<Hex>();
            for (var i = 0; i < BoulderRoll; i++)
            {
                q += dq; r += dr;
                var h = new Hex(q, r + (q - (q & 1)) / 2);
                if (!Board.InBounds(h) || !Board.Walkable(h)) break;
                path.Add(h);
            }
            return path;
        }

        void Roll(Unit by, Hex from)
        {
            var path = RollPath(by.Pos, from);
            Emit(BattleEvent.Rolled(from, path));
            // Taken before the first blow: a boss it drives off may land further down the path.
            foreach (var u in path.Select(UnitAt).Where(u => u != null).ToList()) Crush(by, u, BoulderDamage);
        }

        void Burst(Unit by, Hex at)
        {
            var around = Board.Neighbors(at).ToList();
            foreach (var u in around.Select(UnitAt).Where(u => u != null).ToList()) Crush(by, u, KegDamage);
            foreach (var n in around)
                if (Board.At(n) == Terrain.Keg) { Board.Open(n); Emit(BattleEvent.PropUsed(by.Id, n, (int)Terrain.Keg)); Burst(by, n); }
        }

        void Crush(Unit by, Unit t, int damage)
        {
            if (t == null || !units.Contains(t)) return;
            damage = Hurt(t, damage);
            if (t.Side == Side.Enemy) Provoke(by, t);
            Say(new Message("log.prop.hurt", t.Name, damage), "h");
            if (t.Hp <= 0) Kill(t, by, t.Role == Role.Ally ? DeathCause.Execute : DeathCause.Blow);
        }

        // The enemy that stepped on it is hurt and does nothing more this phase.
        void Spring(Trap t, Unit e)
        {
            traps.Remove(t);
            var d = Hurt(e, t.Damage);
            Say(new Message("log.trapSprung", e.Name, d), "h");
            if (e.Hp <= 0) Kill(e, Find(t.Owner), DeathCause.Blow);
        }

        public CommandResult Wait(int id)
        {
            if (!Begin(Phase.Player, out var no)) return no;
            var u = Ready(id);
            if (u == null) return CommandResult.Rejected(new Message("reason.noWait"));
            Spend(u);
            return Kept("Wait", id);
        }

        public CommandResult EndTurn()
        {
            if (!Begin(Phase.Player, out var no)) return no;
            if (!Advance() || !CheckEnd()) EnemyPhase();
            return Kept("EndTurn");
        }

        // docs/systems/goals.md 3-6: the hex an escort that goes by itself enters next, whoever stands on it, and how many are left.
        public (Hex? To, int Left, bool Blocked) Course()
        {
            var e = Escort;
            if (e == null || !e.Auto) return default;
            var dist = Board.Steps(Stage.Spots);
            var left = dist[Board.Index(e.Pos)];
            if (left == 0 || left == Board.Far) return (null, left, left > 0);
            foreach (var n in Board.Neighbors(e.Pos))
                if (dist[Board.Index(n)] == left - 1) return (n, left, OccupantAt(n) != Occupant.Empty);
            return default;
        }

        bool Advance()
        {
            var (to, _, blocked) = Course();
            if (blocked || !(to is Hex h)) return false;
            Walk(Escort, h);
            Fire(t => t.Kind == TriggerKind.Reach && t.Hexes.Contains(h));
            return true;
        }

        static readonly List<Hex> NoPath = new List<Hex>();

        List<Hex> Walk(Unit u, Hex to)
        {
            // Only the view and reinforcement hexes on the way (Move) ask how it got there.
            if (quiet && (u.Side == Side.Enemy || Stage.Reinforcements.Length == 0)) { u.Pos = to; return NoPath; }
            var path = Board.PathTo(u.Pos, to, u.Side, Occupants());
            Emit(BattleEvent.Walk(u.Id, path, u.Pos));
            if (path.Count > 0) u.Pos = path[path.Count - 1];
            return path;
        }

        public (int damage, List<Message> tags) DamageParts(Unit att, Unit def)
        {
            var tags = new List<Message>();
            return (Damage(att, def, tags), tags);
        }

        public (int damage, List<Message> tags) BoltParts(Unit att, Unit def)
        {
            bolt = true;
            try { return DamageParts(att, def); }
            finally { bolt = false; }
        }

        // The blow as it lands once att has walked to from (docs/ui/battle-hud.md 3-4 5).
        public (int damage, List<Message> tags) DamageParts(Unit att, Unit def, Hex from) => StandingAt(att, from, () => DamageParts(att, def));
        public List<(Unit unit, int damage)> AlsoHit(Unit att, Unit def, Hex from) => StandingAt(att, from, () => AlsoHit(att, def));

        T StandingAt<T>(Unit att, Hex from, Func<T> ask)
        {
            var (pos, dist) = (att.Pos, att.MovedDist);
            if (from != pos) { att.MovedDist += Reach(att)[from]; att.Pos = from; }
            try { return ask(); }
            finally { (att.Pos, att.MovedDist) = (pos, dist); }
        }

        // tags null: the number alone.
        int Damage(Unit att, Unit def, List<Message> tags)
        {
            var boss = def.Role == Role.Vampire;
            if (def.Reeling) { tags?.Add(new Message("tag.reeling")); return 1; }
            if (!bolt && Fends(def, att.Pos)) { tags?.Add(new Message("tag.front")); return 1; }
            if (!bolt && boss && Veiled(att, def)) { tags?.Add(new Message("tag.veil")); return 1; }
            var d = att.Atk;
            if (bolt) { d += att.Bane; tags?.Add(new Message("tag.bane")); }
            if (att.Has(Ability.Kin) && def.Role == Role.Spawn) { d += 1; tags?.Add(new Message("tag.kin")); }
            if (att.Has(Ability.Charge) && att.MovedDist >= 2) { d += 2; tags?.Add(new Message("tag.charge")); }
            if (Covers(att, def)) { d += CoverBonus; tags?.Add(new Message("tag.cover")); }
            var armor = def.Def;
            if (att.Has(Ability.Pierce)) { if (armor > 0) tags?.Add(new Message("tag.pierce")); armor = 0; }
            var shield = att.Rng >= 2 ? ShieldCut(def) : 0;
            if (shield > 0) tags?.Add(new Message("tag.shield"));
            var dealt = Math.Max(1, d - armor - shield);
            if (att.Rng >= 2 && !att.Has(Ability.CloseShot) && Hex.Distance(att.Pos, def.Pos) == 1) { dealt = Math.Max(1, dealt / 2); tags?.Add(new Message("tag.pointBlank")); }
            var graves = boss && !bolt ? GravesCut() : 0;
            if (graves > 0) { dealt = Math.Max(1, dealt - graves); tags?.Add(new Message("tag.graves")); }
            return dealt;
        }

        // docs/systems/boss-gimmicks.md 2: a blow from the front of a shielded boss does 1.
        public static bool Fends(Unit def, Hex from) => def.Facing is Hex f && Hex.Ahead(def.Pos, f, from);
        public static IEnumerable<Hex> Front(Unit u) => u.Pos.AllNeighbors().Where(n => Fends(u, n));

        public const int ShieldWallCut = 1, CoverBonus = 1;

        // Bearers do not stack.
        int ShieldCut(Unit def)
        {
            foreach (var o in units)
                if (o != def && o.Side == def.Side && Hex.Distance(o.Pos, def.Pos) == 1 && o.Has(Ability.ShieldWall)) return ShieldWallCut;
            return 0;
        }

        // docs/content/units.md 3-1 엄호.
        bool Covers(Unit att, Unit def) => att.Has(Ability.Cover) && def.Side != att.Side
            && units.Any(o => o != att && o.Side == att.Side && Hex.Distance(o.Pos, def.Pos) == 1);

        public int Damage(Unit att, Unit def) => Damage(att, def, null);

        void ApplyHit(Unit att, Unit def, Message why = default)
        {
            var hit = Struck(def);
            // Taken before the blow: the boss may flee from it.
            var also = AlsoHit(att, def);
            Strike(att, def, DeathCause.Blow, why);
            foreach (var (o, d) in also)
            {
                if (!units.Contains(o)) continue;
                Hurt(o, d);
                Provoke(att, o);
                Say(new Message("log.hitTags", att.Name, o.Name, d, new Message("tags.1", new Message("tag.sweep"))));
                if (o.Hp <= 0) Kill(o, att, DeathCause.Blow);
            }
            if (Vampire is Unit v && (v == hit || also.Any(x => x.unit == v))) Dance(v);
        }

        // A guard charges once hit. A unit told to hold its ground does too when hit from where it cannot hit back (docs/systems/triggers.md 3).
        void Provoke(Unit att, Unit def)
        {
            if (def.Stance == Stance.Guard) Wake(def);
            else if (def.Stance == Stance.Hold && att.Side != def.Side && !Perched(def) && Hex.Distance(att.Pos, def.Pos) > def.Rng) def.Stance = Stance.Charge;
        }

        // docs/systems/triggers.md 2-5: a guard wakes with every guard of its group. Roused lets a lying guard get up (unit-visuals.md 4-2).
        void Wake(Unit g)
        {
            foreach (var u in units.Where(u => u == g || g.Group != null && u.Group == g.Group && u.Stance == Stance.Guard))
            {
                if (u.Stance == Stance.Guard && u.Hp > 0) Emit(BattleEvent.Roused(u.Id));
                u.Stance = Stance.Charge;
            }
        }

        // Takes the damage and shows it. by: the attacker's id, 0 when nobody swings (trap, sweep), null for no Hit event at all (a pike's jab). Returns what it took.
        int Hurt(Unit u, int d, int? by = 0, int aimed = 0)
        {
            if (u.Reeling) d = 1;
            u.Hp -= d;
            if (!quiet)
            {
                if (by is int id) Emit(BattleEvent.Hit(u.Id, id, d, bolt, aimed));
                Emit(BattleEvent.HpChanged(u.Id, u.Hp));
                Emit(BattleEvent.Popup(u.Id, PopupKind.Damage, new Message("popup.damage", d)));
            }
            LowerHorn(u);
            return d;
        }

        void LowerHorn(Unit u)
        {
            if (!u.Blowing) return;
            u.Blowing = false;
            if (u.Hp > 0) Horn(u, "Cut");
        }

        // The damage half of an attack, shared with attacking an ally (docs/systems/spawn.md 2).
        void Strike(Unit att, Unit def, DeathCause cause, Message why = default)
        {
            var hit = Struck(def);
            if (quiet)
            {
                Hurt(hit, Damage(att, def), att.Id);
                Provoke(att, hit);
            }
            else
            {
                var (d, tags) = DamageParts(att, def);
                if (!why.IsEmpty) tags.Add(why);
                if (hit != def) Say(new Message("log.proxy", hit.Name, def.Name), "k");
                Hurt(hit, d, att.Id, hit != def ? def.Id : 0);
                Provoke(att, hit);
                var line = tags.Count == 0
                    ? new Message("log.hit", att.Name, hit.Name, d)
                    : new Message("log.hitTags", att.Name, hit.Name, d, new Message("tags." + tags.Count, tags.Cast<object>().ToArray()));
                Say(line, att.Side == Side.Enemy ? "k" : "");
            }
            if (hit.Hp > 0) return;
            if (cause == DeathCause.Execute) Emit(BattleEvent.Popup(hit.Id, PopupKind.Execute, new Message("popup.execute")));
            Kill(hit, att, cause);
        }

        // docs/content/units.md 3-1 휩쓸기: who else the blow at def lands on, and for how much.
        public List<(Unit unit, int damage)> AlsoHit(Unit att, Unit def)
        {
            if (!att.Has(Ability.Sweep)) return new List<(Unit, int)>();
            return units.Where(o => o.Side != att.Side && !o.Asleep && o != def && InRange(att, att.Pos, o.Pos)).Select(o => (Struck(o), Damage(att, o))).ToList();
        }

        enum DeathCause { Blow, Execute, Drain }

        public const int SpiteDamage = 2;

        // docs/content/units.md 3-3 원한의 화살: an archer struck down by the undead hurts its killer. A bite is no blow.
        void Spite(Unit u, Unit killer)
        {
            if (!u.Has(Ability.Spite) || killer == null || !killer.IsUndead || !units.Contains(killer)) return;
            var d = Hurt(killer, SpiteDamage);
            Say(new Message("log.spite", u.Name, killer.Name, d), "h");
            if (killer.Hp <= 0) Kill(killer, u, DeathCause.Blow);
        }

        void Kill(Unit u, Unit killer, DeathCause cause)
        {
            if (u.Role == Role.Vampire && BarsLeft > 1) { BreakBar(u); return; }
            // Taken while u still stands: a lamplighter is struck in its own light (units.md 3-2 등불 든 이).
            var lit = Board.Lit(u.Pos);
            units.Remove(u);
            if (u.Role == Role.Vampire) marks.Clear();
            Moon = Math.Min(Rules.MoonMax, Moon + 1);
            Emit(BattleEvent.Died(u.Id, u.Pos));
            if (u.Side == Side.Enemy)
            {
                if (u.Role == Role.Minion)
                {
                    MinionsKilled++;
                    Fire(t => t.Kind == TriggerKind.Kills && MinionsKilled >= t.Value);
                }
                Say(new Message("log.enemyFell", u.Name), u.Role == Role.Vampire ? "t" : "sys");
                return;
            }
            if (u.Role == Role.Escort)
            {
                Say(new Message("log.escortFell", u.Name), "k");
                return;
            }
            Stats.Lost++;
            if (cause == DeathCause.Execute)
            {
                Stats.Executed++;
                Say(new Message("log.executed", killer.Name, u.Name), "h");
                return;
            }
            if (!killer.IsUndead) { Say(new Message("log.diedToMinion", u.Name), "sys"); return; }
            // A drained ally rises once the vampire has fed (FullMoonAct).
            if (cause == DeathCause.Drain) return;
            if (lit) Say(new Message("log.diedInLight", u.Name), "h");
            else RiseNow(u);
            // After the rise: a boss it drives to its next perch must not land on the hex the ally rises on.
            Spite(u, killer);
        }

        // The one place a battle is won or lost (docs/dev/battle-goals.md). Null while it goes on.
        // dawn: the enemy phase has just ended. A win is checked before a loss (docs/systems/goals.md 1-4).
        Ending? Outcome(bool dawn = false)
        {
            // docs/systems/goals.md 1-2: only a boss stage is won by killing the vampire; other goals end on their own terms.
            if (Stage.Goal == Goal.Boss && Vampire == null) return Core.Ending.Slain;
            var escort = Escort;
            var goal = Stage.Goal switch
            {
                Goal.Boss => null,
                Goal.Defense => dawn && Turn >= Stage.Hold || Cleared ? Core.Ending.Held
                    : Stage.Spots.Any(h => UnitAt(h)?.Side == Side.Enemy) ? Core.Ending.Overrun : (Ending?)null,
                Goal.Escort => escort == null ? Core.Ending.EscortFell
                    : Stage.Spots.Contains(escort.Pos) ? Core.Ending.Arrived : (Ending?)null,
                _ => throw new ArgumentOutOfRangeException(nameof(Stage.Goal), Stage.Goal, null),
            };
            return goal ?? (Allies.Any() ? (Ending?)null : Core.Ending.Wiped);
        }

        // docs/systems/goals.md 2-2: nobody left to fight and nobody on the way, a body that may rise included.
        bool Cleared => pending.Count == 0 && corpses.Count == 0 && !Enemies.Any();

        bool CheckEnd(bool dawn = false)
        {
            if (!(Outcome(dawn) is Ending end)) return false;
            Phase = Phase.Over;
            Ending = end;
            Won = end == Core.Ending.Slain || end == Core.Ending.Held || end == Core.Ending.Arrived;
            return true;
        }

        public Message EndLine => Ending switch
        {
            Core.Ending.Slain => new Message("over.wonLine", Turn, Stage.BossName),
            Core.Ending.Held => Cleared ? new Message("over.cleared", Turn, Stage.Place) : new Message("over.held", Stage.Hold, Stage.Place),
            Core.Ending.Arrived => new Message("over.arrived", Turn, Stage.EscortName, Stage.Place),
            Core.Ending.Overrun => new Message("over.overrun", Stage.Place, Stage.Spots.Select(UnitAt).First(u => u?.Side == Side.Enemy).Name),
            Core.Ending.EscortFell => new Message("over.escortFell", Stage.EscortName),
            Core.Ending.Wiped => new Message("over.lostLine"),
            _ => default,
        };

        public string Snapshot(Func<Message, string> text)
        {
            static int B(bool v) => v ? 1 : 0;
            var won = Won.HasValue ? B(Won.Value).ToString() : "-";
            var lines = new List<string>
            {
                $"t={Turn} ph={Phase.ToString().ToLowerInvariant()} moon={Moon} eat={(marks.Count > 0 ? string.Join("+", marks) : "-")}{(Stage.Demand > 0 ? " dm=" + Demand : "")}{(Silver > 0 ? " ag=" + Silver : "")} won={won} st={Stats.Lost},{Stats.Executed},{Stats.Risen},{Stats.Drained}",
            };
            foreach (var u in units)
            {
                var flags = u.Side == Side.Ally
                    ? $"m{B(u.Moved)}a{B(u.Acted)}d{u.MovedDist}c{B(u.ActedAgain)}{(u.Rung ? "r" : "")}"
                    : $"s{B(u.Asleep)}r{B(u.JustRisen)}w{B(u.JustWoke)}{(u.Blowing ? "h" : "")}{(u.Facing is Hex f ? "f" + f : "")}{(u.Bar > 0 ? "b" + u.Bar : "")}{(u.Reeling ? "x" : "")}{(u.Danced ? "d" : "")}";
                var side = u.Side == Side.Ally ? "ally" : "enemy";
                var abil = string.Join("+", u.abil.Select(a => a.ToString().ToLowerInvariant()));
                lines.Add($"U {u.Id}:{side}:{u.Kind}:{text(u.Name)}:{text(u.Glyph)}:{text(u.Origin)}:{u.Pos}:{u.Hp}/{u.MaxHp}:{u.Atk},{u.Def},{u.Mov},{u.Rng},{u.Bane},{u.Heal}:{abil}:{flags}");
            }
            foreach (var c in corpses)
                lines.Add($"C {c.Id}:{c.Type}:{text(c.Name)}:{text(c.Glyph)}:{c.Pos}:{c.MaxHp},{c.Atk},{c.Def},{c.Mov}");
            return string.Join("\n", lines);
        }
    }
}
