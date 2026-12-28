using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Screens
{
    // What the unit detail window shows (docs/ui/unit-detail.md), as text and tokens; UnitDetail draws it.
    public sealed class DetailModel
    {
        public sealed class Stat { public string Icon, Label, Value, Tip; public bool Changed, Low; }
        // A state is a term: the window shows the name, the description opens on hover (unit-detail.md 7).
        public sealed class State { public string Id, Name, Desc, Icon; public Color Color; }
        public sealed class Skill { public string Icon, Name, Tag, Key, Desc; }
        public sealed class Up { public string Name, Effect; public bool Own, Inherit; }

        // Whose paper it is (unit-detail.md 4-1): ours, a foe's, or a spawn's when neither.
        public bool Ally, Enemy;
        // Icon is the unit key whose look names the sprite; enemies have no look icon, so Fallback is the sprite drawn instead.
        public string Icon, Fallback, Name, RoleText;
        public int Pop;
        public List<Stat> Stats = new List<Stat>();
        public List<State> States = new List<State>();
        // hp, atk, def, mov, rng of the spawn this ally would rise as; null for everything else.
        public int[] Spawn;
        public List<Skill> Skills = new List<Skill>();
        public List<Up> Upgrades;

        // A unit on the board: its values right now.
        public static DetailModel Of(Battle b, Unit u, IEnumerable<string> upgrades) => Build(u, b, upgrades);

        public static string GuardText(Unit u) => Loc.T(u.Group != null ? "unit.card.stance.guardGroup" : "unit.card.stance.guard", u.Alert);

        // docs/systems/boss-gimmicks.md 1-1 6-7.
        public static string PerchText(Battle b) => Loc.T(b.StandNext ? "state.bats.last" : "state.bats.desc");
        public static string StandText(Unit u) => Loc.T(u.Role == Role.Vampire ? "state.stand.desc" : "state.stand.guard");

        // A unit type from a list: its values with the owned upgrades.
        public static DetailModel OfType(string kind, IEnumerable<string> upgrades) => Build(Battle.Preview(kind, upgrades), null, upgrades);

        static DetailModel Build(Unit u, Battle b, IEnumerable<string> upgrades)
        {
            var owned = new HashSet<string>(upgrades ?? Enumerable.Empty<string>());
            var type = u.Role == Role.Ally && u.Type != null ? GameData.Type(u.Type) : null;
            var spawn = u.Role == Role.Spawn;
            var m = new DetailModel
            {
                Ally = u.Side == Side.Ally,
                Enemy = u.Side == Side.Enemy && !spawn,
                Icon = u.Type ?? u.Minion ?? EnemyType.Vampire,
                Fallback = spawn ? Kit.Icon.Fang : u.Role == Role.Vampire ? Kit.Icon.Boss : u.Role == Role.Minion ? Kit.Icon.Skulls : Kit.Icon.Pop,
                Name = spawn ? Loc.T("hud.spawnOf", u.Origin) : Loc.Text(u.Name),
                RoleText = RoleOf(u, type),
                Pop = type?.Pop ?? 0,
            };
            var mine = type == null ? new Upgrade[0] : GameData.Branches(type.Key).Where(x => owned.Contains(x.Id)).ToArray();
            AddStats(m, u, type, mine, b != null);
            if (b != null) AddStates(m, b, u);
            if (type != null) m.Spawn = new[] { u.MaxHp, u.Atk, 0, u.Mov, 1 };
            if (u.Side == Side.Ally) AddSkills(m, u, type);
            else AddTraits(m, u);
            if (u.Rng >= 2) m.Skills.Add(Trait("ranged", Kit.Icon.Rng, u.Rng));
            if (type != null)
                m.Upgrades = GameData.Branches(type.Key).Select(x => new Up
                    { Name = Loc.Text(x.Name), Effect = Loc.Text(x.Desc), Own = owned.Contains(x.Id), Inherit = x.Inherit }).ToList();
            return m;
        }

        static string RoleOf(Unit u, UnitType type)
        {
            switch (u.Role)
            {
                case Role.Ally: return type == null ? Loc.T("unit.card.ally") : Loc.T("role." + type.Key) + " · " + Loc.T("unit.card.ally");
                case Role.Escort: return Loc.T("unit.card.escort");
                case Role.Minion: return Loc.T("unit.card.minion");
                case Role.Vampire: return Loc.T("unit.card.boss");
            }
            return Loc.T("unit.card.spawn");
        }

        static void AddStats(DetailModel m, Unit u, UnitType type, Upgrade[] mine, bool live)
        {
            void Add(string icon, string label, string value, int now, int? was, System.Func<StatMod, int> mod, bool low = false)
            {
                var changed = was.HasValue && was.Value != now;
                var tip = !changed ? null : string.Join("\n", new[] { Loc.T("detail.base", was.Value) }
                    .Concat(mine.Where(x => mod(x.Mod) != 0).Select(x => Loc.Text(x.Name) + " " + mod(x.Mod).ToString("+0;-0"))));
                m.Stats.Add(new Stat { Icon = icon, Label = label, Value = value, Changed = changed, Tip = tip, Low = low });
            }
            Add(Kit.Icon.Hp, Loc.T("unit.card.hp"), live ? u.Hp + "/" + u.MaxHp : u.MaxHp.ToString(), u.MaxHp, type?.Hp, x => x.Hp,
                live && u.Side == Side.Ally && u.Hp * 3 <= u.MaxHp);
            Add(Kit.Icon.Atk, Loc.T("unit.card.atk"), u.Atk.ToString(), u.Atk, type?.Atk, x => x.Atk);
            if (u.Bane > 0) Add(Kit.Icon.Fang, Loc.T("detail.bane"), "+" + u.Bane, u.Bane, type?.Bane, x => x.Bane);
            Add(Kit.Icon.Def, Loc.T("unit.card.def"), u.Def.ToString(), u.Def, type?.Def, x => x.Def);
            Add(Kit.Icon.Mov, Loc.T("unit.card.mov"), u.Mov.ToString(), u.Mov, type?.Mov, x => x.Mov);
            Add(Kit.Icon.Rng, Loc.T("unit.card.rng"), u.Rng.ToString(), u.Rng, type?.Rng, x => x.Rng);
            if (u.Heal > 0 && u.Side == Side.Ally) Add(Kit.Icon.Heal, Loc.T("skill.mend"), u.Heal.ToString(), u.Heal, type?.Heal, x => x.Heal);
        }

        static void AddStates(DetailModel m, Battle b, Unit u)
        {
            void Add(string id, Color c, params object[] args) =>
                m.States.Add(new State { Id = id, Name = Loc.T("state." + id, args), Desc = Loc.T("state." + id + ".desc", args), Color = c });
            var ally = u.Side == Side.Ally;
            var lit = b.Board.Lit(u.Pos);
            if (ally && b.Marks.Contains(u.Id)) Add("target", Ui.Blood);
            if (ally && lit) Add("lit", Ui.Candle);
            if (u.JustRisen) Add("risen", Ui.Spawn);
            if (u.Role == Role.Vampire && u.Asleep) Add("coffin", Ui.Candle, Rules.MoonWake);
            if (u.Role == Role.Vampire && b.Gimmick is not (Gimmick.None or Gimmick.Bats)) Add(b.Gimmick.ToString().ToLowerInvariant(), Ui.Steel);
            // The falling back goes with the hexes of the stage, not with the gimmick of the bar.
            if (u.Role == Role.Vampire && b.NextPerch != null) m.States.Add(new State { Id = "bats", Name = Loc.T("state.bats"), Desc = PerchText(b), Color = Ui.Steel });
            if (u.Post != null) m.States.Add(new State { Id = "stand", Name = Loc.T("state.stand"), Desc = StandText(u), Color = Ui.Candle });
            if (u.Reeling) Add("reeling", Ui.Candle);
            if (b.Signals(u)) Add("horn", Ui.Candle);
            if (!ally && u.Stance == Stance.Guard)
                m.States.Add(new State { Id = "guard", Name = Loc.T("state.guard", u.Alert), Desc = GuardText(u), Color = Ui.Candle });
            if (u.Auto) Add("auto", Ui.Steel);
            if (b.Perched(u)) Add("perched", Ui.Muted);
            else if (!ally && u.Stance == Stance.Hold)
                m.States.Add(new State { Id = "hold", Name = Loc.T("state.hold"), Desc = Loc.T("unit.card.stance.hold"), Color = Ui.Muted });
            if (u.Has(Ability.Trap)) Add("traps", Ui.Steel, b.TrapsLeft(u), Battle.TrapsCarried(u));
            if (u.Has(Ability.Lamp)) Add("lamps", Ui.Candle, b.LampsLeft(u), Battle.LampsHeld);
            if (u.Has(Ability.Mound)) Add("mounds", Ui.Steel, b.MoundsLeft(u), Battle.MoundsHeld);
            if (u.Rung) Add("rung", Ui.Candle);
        }

        static readonly Dictionary<Ability, string> Acts = new Dictionary<Ability, string>
        {
            [Ability.Mend] = Kit.Icon.Heal, [Ability.Trap] = Kit.Icon.Trap, [Ability.Bury] = Kit.Icon.Fang, [Ability.Lamp] = Kit.Icon.Lamp, [Ability.Mound] = Kit.Icon.Mound,
            [Ability.Bolt] = Kit.Icon.Bolt, [Ability.Bell] = Kit.Icon.Bell, [Ability.Chain] = Kit.Icon.Chain,
        };

        static void AddSkills(DetailModel m, Unit u, UnitType type)
        {
            var innate = type?.Skills ?? new Ability[0];
            foreach (var a in u.Abil.Where(a => a != Ability.None).Distinct().OrderBy(a => innate.Contains(a) ? 0 : 1))
            {
                var act = Acts.TryGetValue(a, out var look);
                var id = SkillId(a);
                m.Skills.Add(new Skill
                {
                    Icon = act ? look : Kit.Icon.Up, Name = BattleScreen.SkillName(a), Key = !act ? null : a == Ability.Mound ? "6" : "5",
                    Tag = Loc.T(a is Ability.Bolt or Ability.Bell or Ability.Chain ? "detail.kind.silver" : act ? "detail.kind.action" : "detail.kind.passive") + " · " + Loc.T(innate.Contains(a) ? "detail.src.base" : "detail.src.upgrade"),
                    Desc = Loc.T("skill." + id + ".desc", SkillArgs(a, u)),
                });
            }
        }

        public static string SkillId(Ability a) => char.ToLowerInvariant(a.ToString()[0]) + a.ToString().Substring(1);

        // The numbers a skill's text shows come from the rules and the unit, not from the sentence (unit-detail.md 9).
        static object[] SkillArgs(Ability a, Unit u)
        {
            switch (a)
            {
                case Ability.Bury: return new object[] { Battle.BuryRange };
                case Ability.Mend: return new object[] { Battle.MendRange(u), u.Heal };
                case Ability.Trap: return new object[] { Battle.TrapDamage + (u.Has(Ability.Barbs) ? Battle.BarbsDamage : 0), Battle.TrapsCarried(u) };
                case Ability.Barbs: return new object[] { Battle.BarbsDamage };
                case Ability.Satchel: return new object[] { Battle.SatchelHeld };
                case Ability.ShieldWall: return new object[] { Battle.ShieldWallCut };
                case Ability.Bolt: return new object[] { u.Bane };
                case Ability.Bell: return new object[] { u.Has(Ability.LongBell) ? Battle.LongBellRange : Battle.BellRange };
                case Ability.LongBell: return new object[] { Battle.LongBellRange };
                case Ability.Chain: return new object[] { Battle.ChainReach(u) };
                case Ability.LongChain: return new object[] { Battle.ChainRange + 1 };
                case Ability.Cover: return new object[] { Battle.CoverBonus };
                case Ability.LongMend: return new object[] { Battle.MendRange(u) };
                case Ability.Lamp: return new object[] { Battle.LampRadius, Battle.LampsHeld };
                case Ability.Mound: return new object[] { Battle.MoundsHeld };
                case Ability.Spite: return new object[] { Battle.SpiteDamage };
            }
            return new object[0];
        }

        static Skill Trait(string id, string icon, params object[] args) =>
            new Skill { Icon = icon, Name = Loc.T("detail.trait." + id), Desc = Loc.T("detail.trait." + id + ".desc", args) };

        static void AddTraits(DetailModel m, Unit u)
        {
            switch (u.Role)
            {
                case Role.Minion:
                    m.Skills.Add(Trait("minion", Kit.Icon.Skulls));
                    break;
                case Role.Vampire:
                    m.Skills.Add(Trait("coffin", Kit.Icon.Turn, Rules.MoonWake));
                    m.Skills.Add(Trait("feed", Kit.Icon.Target, Rules.MoonMax, u.Heal));
                    m.Skills.Add(Trait("turn", Kit.Icon.Fang));
                    break;
                default:
                    m.Skills.Add(Trait("origin", Kit.Icon.Fang, u.Origin));
                    m.Skills.Add(Trait("turn", Kit.Icon.Fang));
                    break;
            }
        }
    }
}
