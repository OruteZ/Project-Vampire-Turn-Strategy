using System;
using System.Linq;

namespace VampireSpawn.Core
{
    public enum Tier { Peasant, Regular, Knight, Hunter }
    public enum Ability { None, Pike, Charge, Twice, Bury, Mend, Sweep, Trap, Barbs, Satchel, Taunt,
        ShieldWall, Pierce, Lamp, Mound, Offering, Kin, Spite, Lantern, Deathbed, Cover, CloseShot, LongMend, Bolt, Bell, LongBell, Chain, LongChain }
    public enum BonusType { Turns, NoEat, AllMinions, Losses }
    // What wins a battle (docs/dev/battle-goals.md).
    public enum Goal { Boss, Defense, Escort }
    public enum Stance { Charge, Guard, Hold }
    // docs/systems/boss-gimmicks.md.
    public enum Gimmick { None, Shield, Bats, Graves, Veil, Proxy, Dance }
    public enum TriggerKind { Turn, Reach, Kills, Called }

    public sealed class UnitType
    {
        public readonly string Key;
        public readonly Tier Tier;
        public readonly int Pop, Hp, Atk, Def, Mov, Rng, Bane, Heal, UnlockAt;
        public readonly Ability[] Skills;

        public Message Name => new Message("unit." + Key + ".name");
        public Message Glyph => new Message("unit." + Key + ".glyph");
        public Message Desc => new Message("unit." + Key + ".desc");

        public UnitType(string key, Tier tier, int pop, int hp, int atk, int def, int mov, int rng, int bane, int heal,
            int unlockAt, Ability[] skills = null)
        {
            Key = key; Tier = tier; Pop = pop;
            Hp = hp; Atk = atk; Def = def; Mov = mov; Rng = rng; Bane = bane; Heal = heal; UnlockAt = unlockAt;
            Skills = skills ?? Array.Empty<Ability>();
        }
    }

    public readonly struct StatMod
    {
        public readonly int Hp, Atk, Def, Mov, Rng, Bane, Heal;

        public StatMod(int hp, int atk, int def, int mov, int rng, int bane, int heal = 0)
        {
            Hp = hp; Atk = atk; Def = def; Mov = mov; Rng = rng; Bane = bane; Heal = heal;
        }
    }

    public sealed class Upgrade
    {
        public readonly string Unit;
        public readonly string Id;
        public readonly int Cost;
        public Message Name => new Message("upgrade." + Id + ".name");
        public Message Desc => new Message("upgrade." + Id + ".desc");
        // docs/systems/progression.md 15: only hp, atk and mov carry over to a spawn.
        public bool Inherit => Ability == Ability.None && Mod.Def == 0 && Mod.Rng == 0 && Mod.Bane == 0 && Mod.Heal == 0;
        public readonly StatMod Mod;
        public readonly Ability Ability;

        public Upgrade(string unit, string id, int cost, StatMod mod, Ability ability)
        {
            Unit = unit; Id = id; Cost = cost; Mod = mod; Ability = ability;
        }
    }

    // A minion kind (docs/content/enemies.md 2). The vampire's numbers live on each stage.
    public sealed class EnemyType
    {
        public const string Vampire = "vampire";
        // Data key of a spawn placed by the stage, and the unit type it looks like.
        public const string Spawn = "spawn", SpawnOf = "pspear";
        // Data key of a villager already dead when the battle begins: it rises as that spawn unless buried first.
        public const string Corpse = "corpse";

        public readonly string Key;
        public readonly int Hp, Atk, Def, Mov, Rng;
        public Message Name => new Message(Key + ".name");
        public Message Glyph => new Message(Key + ".glyph");
        public Message Note => new Message("unit.card." + Key + "Note");

        public EnemyType(string key, int hp, int atk, int def, int mov, int rng)
        {
            Key = key; Hp = hp; Atk = atk; Def = def; Mov = mov; Rng = rng;
        }
    }

    public sealed class Boss
    {
        public readonly int Hp, Atk, Def, Mov, Heal;
        // One gimmick a health bar, Hp is one bar's; empty = one bar, no gimmick.
        public readonly Gimmick[] Bars;
        // Where it flees as each bar empties, in order.
        public readonly Hex[] Perches, Graves;
        // It makes its stand at the last perch: it and the guards it wakes there keep to it (docs/systems/boss-gimmicks.md 1-1 7).
        public readonly bool Stands;

        public Boss(int hp, int atk, int def, int mov, int heal, Gimmick[] bars = null, Hex[] perches = null, Hex[] graves = null, bool stands = false)
        {
            Hp = hp; Atk = atk; Def = def; Mov = mov; Heal = heal; Stands = stands;
            Bars = bars ?? Array.Empty<Gimmick>(); Perches = perches ?? Array.Empty<Hex>(); Graves = graves ?? Array.Empty<Hex>();
        }
    }

    // The unit to bring on an escort stage (docs/systems/goals.md 3).
    public sealed class EscortStats
    {
        public readonly int Hp, Def, Mov;
        public readonly Hex Start;
        // It goes by itself, a hex a turn, and takes no orders (goals.md 3-6).
        public readonly bool Auto;

        public EscortStats(int hp, int def, int mov, Hex start, bool auto = false)
        {
            Hp = hp; Def = def; Mov = mov; Start = start; Auto = auto;
        }
    }

    public sealed class Bonus
    {
        public readonly BonusType Type;
        public readonly int Value, Gold;

        public Bonus(BonusType type, int value, int gold)
        {
            Type = type; Value = value; Gold = gold;
        }

        public bool IsMet(int turn, int drained, bool minionsLeft, int lost = 0) => Type switch
        {
            BonusType.Turns => turn <= Value,
            BonusType.NoEat => drained == 0,
            BonusType.Losses => lost <= Value,
            _ => !minionsLeft,
        };

        public Message Text => Type switch
        {
            BonusType.Turns => new Message("bonus.turns", Value),
            BonusType.NoEat => new Message("bonus.noEat"),
            BonusType.Losses => new Message("bonus.losses", Value),
            _ => new Message("bonus.allMinions"),
        };
    }

    // Kind is a unit type key for allies, a minion key or EnemyType.Vampire for enemies.
    public readonly struct Placement
    {
        public readonly string Kind;
        public readonly int Col, Row;
        // Enemy phase it appears at; 0 = there from the start (docs/systems/waves.md).
        public readonly int Arrive;
        // Trigger id that brings this enemy in (docs/systems/triggers.md 1-4); null = none.
        public readonly string Wave;
        public readonly Stance Stance;
        public readonly int Alert;
        // Guards sharing a group wake together (docs/systems/triggers.md 2-5); null = none.
        public readonly string Group;
        // A burrow comes again every this many enemy phases from Arrive on (docs/systems/waves.md 8); 0 = once.
        public readonly int Every;
        // The guard group this minion's horn wakes (docs/systems/triggers.md 2-6); null = no horn.
        public readonly string Horn;

        public Placement(string kind, int col, int row, int arrive = 0, string wave = null, Stance stance = Stance.Charge, int alert = 0, string group = null, int every = 0, string horn = null)
        {
            Kind = kind; Col = col; Row = row; Arrive = arrive; Wave = string.IsNullOrEmpty(wave) ? null : wave; Stance = stance; Alert = alert;
            Group = string.IsNullOrEmpty(group) ? null : group;
            Every = every;
            Horn = string.IsNullOrEmpty(horn) ? null : horn;
        }

        public bool Reinforcement => Arrive > 0 || Wave != null;
    }

    public sealed class Trigger
    {
        public readonly string Id;
        public readonly TriggerKind Kind;
        public readonly int Value;
        public readonly Hex[] Hexes;

        public Trigger(string id, TriggerKind kind, int value, Hex[] hexes = null)
        {
            Id = id; Kind = kind; Value = value; Hexes = hexes ?? Array.Empty<Hex>();
        }

        public Message Condition => Kind switch
        {
            TriggerKind.Turn => new Message("unit.card.arrive", Value),
            TriggerKind.Reach => new Message("trigger.reach"),
            TriggerKind.Called => new Message("trigger.called"),
            _ => new Message("trigger.kills", Value),
        };
    }

    // docs/systems/reinforce.md 1: when the trigger takes effect the next ally phase opens a deploy step.
    public sealed class Reinforcement
    {
        public readonly string Trigger;
        public readonly int Pop, Silver;
        public readonly Hex[] Hexes;

        public Reinforcement(string trigger, int pop, int silver, Hex[] hexes)
        {
            Trigger = trigger; Pop = pop; Silver = silver; Hexes = hexes ?? Array.Empty<Hex>();
        }
    }

    public sealed class Door
    {
        public readonly Hex[] Hexes;
        public readonly string Trigger;

        public Door(Hex[] hexes, string trigger)
        {
            Hexes = hexes; Trigger = trigger;
        }
    }

    public sealed class Stage
    {
        public readonly string Id;
        public Message Label => new Message("stage." + Id + ".label");
        public Message Title => new Message("stage." + Id + ".title");
        public Message Brief => new Message("stage." + Id + ".brief");
        public Message BossName => new Message("stage." + Id + ".boss");
        public Message Place => new Message("stage." + Id + ".place");
        public Message EscortName => new Message("stage." + Id + ".escort");
        public readonly string[] Units;
        public readonly int Pop, Silver, Reward;
        public readonly Goal Goal;
        public readonly Bonus Bonus;
        public readonly Boss Boss;
        public readonly string[] Map;
        // Art only, never read by the rules (docs/art/stage-dressing.md 8). Empty = every cell takes its theme's look.
        public readonly string[] Looks;
        public readonly Placement[] Enemies;
        public readonly Placement[] Sample;
        // Defended hexes on a defence stage, destinations on an escort stage.
        public readonly Hex[] Spots;
        public readonly int Hold;
        public readonly EscortStats Escort;
        public readonly Trigger[] Triggers;
        public readonly Door[] Doors;
        public readonly Reinforcement[] Reinforcements;
        // Population the first full moon takes, one more each moon after (docs/systems/full-moon.md 11); 0 = one ally a moon.
        public readonly int Demand;

        public Stage(string id, string[] units, int pop, int silver, int reward, Goal goal,
            Bonus bonus, Boss boss, string[] map, Placement[] enemies, Placement[] sample,
            Hex[] spots = null, int hold = 0, EscortStats escort = null, Trigger[] triggers = null, Door[] doors = null, Reinforcement[] reinforcements = null, string[] looks = null, int demand = 0)
        {
            Id = id; Units = units; Pop = pop; Silver = silver; Reward = reward; Goal = goal;
            Bonus = bonus; Boss = boss; Map = map; Enemies = enemies; Sample = sample;
            Spots = spots ?? Array.Empty<Hex>(); Hold = hold; Escort = escort;
            Triggers = triggers ?? Array.Empty<Trigger>(); Doors = doors ?? Array.Empty<Door>();
            Reinforcements = reinforcements ?? Array.Empty<Reinforcement>();
            Looks = looks ?? Array.Empty<string>();
            Demand = demand;
        }

        // docs/systems/waves.md 11: a burrow's endless minions are not counted.
        public Placement[] Minions => Enemies.Where(e => e.Kind != EnemyType.Vampire && e.Kind != EnemyType.Corpse && e.Every == 0).ToArray();

        // docs/ui/stage-select.md 3-2 3: the boss first, then the most numerous; the sort is stable, so ties keep the stage's own order.
        public (string kind, int count)[] Foes => Enemies.Where(e => e.Kind != EnemyType.Corpse && e.Every == 0).GroupBy(e => e.Kind)
            .Select(g => (kind: g.Key, count: g.Count())).OrderByDescending(f => f.kind == EnemyType.Vampire).ThenByDescending(f => f.count).ToArray();

        public Message Objective => Goal switch
        {
            Goal.Boss => new Message("battle.defeatBoss", BossName),
            Goal.Defense => new Message("goal.defense", Place, Hold),
            Goal.Escort => new Message("goal.escort", EscortName, Place),
            _ => throw new ArgumentOutOfRangeException(nameof(Goal), Goal, null),
        };

        // docs/systems/goals.md 1-7: a stage may have no vampire at all.
        public bool HasBoss => Enemies.Any(e => e.Kind == EnemyType.Vampire);
    }
}
