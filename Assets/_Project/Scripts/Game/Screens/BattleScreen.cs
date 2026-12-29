using System;
using System.Collections.Generic;
using System.Linq;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Screens
{
    public sealed class BattleActions
    {
        public Action Primary, Clear, Sample, Move, Attack, StrikeAlly, Bury, Mend, Trap, Lamp, Mound, Silver, Wait, Retry, Redeploy, ToCamp, CloseOver, ToggleLog, OpenMenu, CloseWindow, SettingsChanged, NextCard, ReopenHowto, ConfirmAsk, CancelAsk, LookAtGoal;
        public Action<string> Pick, RecallKind;
        public Action<int> Detail, PressRow, PressSlot;
        public Action<string> DetailKind;
        // battle-hud.md 5-1: the battle behind the result, 0 as played to 1 cleared and moved aside.
        public Action<float> FadeBattle, StepAside;
    }

    // battle-hud.md 6-6: what the centre confirm dialog is asking about; Overwrite and Load also carry a save slot.
    public enum Ask { None, Restart, Redeploy, Leave, Overwrite, Load, EndTurn }

    public sealed class OverInfo
    {
        // Prototype finish(): a campaign win pays out and is saved by the caller; a demo win only reports the bonus.
        // The prologue (docs/ui/tutorial.md 3) pays nothing and clears nothing, like the demo, but leads on to the map.
        public static OverInfo From(Battle b, bool demo, Campaign c)
        {
            var won = b.Won == true;
            var ok = won && b.BonusMet;
            var intro = !demo && b.Stage.Id == Guide.Intro;
            var camp = !demo && !intro;
            var result = won && camp ? c.Finish(b.Stage, true, ok) : default;
            return new OverInfo { Won = won, Camp = camp, Intro = intro, Stage = b.Stage, Line = b.EndLine, Stats = b.Stats, Kills = b.MinionsKilled, BonusOk = ok, Result = result };
        }

        public bool Won, Camp, Intro;
        public Stage Stage;
        public Message Line;
        public BattleStats Stats;
        public int Kills;
        public bool BonusOk;
        public StageResult Result;
    }

    // docs/ui/battle-hud.md 3-4: one action bar slot; Key 0 is a passive skill that is only shown.
    public sealed class ActionSlot
    {
        public int Key;
        public string Icon, Label;
        public UnityEngine.Color Color;
        public Action Act;
        public bool Ready, On;
        // Uses left in this battle, for slots with a per-battle allowance.
        public string Count;
    }

    public enum WaveWhen { Soon, Turn, Called, Reach, Kills, Shut }

    // docs/systems/waves.md 4, docs/art/ui-style.md 8-7: when one wave of reinforcements comes, as its cell badge and the brief's row show it.
    public sealed class Wave
    {
        // What "the same wave" means: one arrival turn, or one trigger.
        public string Key;
        public WaveWhen When;
        // Turn: ally turns left before it comes, this one included. Kills: Done of Need minions.
        public int Left, Need, Done;
        // A burrow comes again every this many turns (docs/systems/waves.md 10); 0 = once.
        public int Every;
        public readonly List<Placement> Who = new List<Placement>();

        // Soon, then the fewest turns left, then conditions; burrows at the very end (battle-hud.md 2-4).
        public int Order => (Every > 0 ? 1000000 : 0) + (When == WaveWhen.Turn ? 1000 + Left : (int)When * 100000);
    }

    public static class BattleScreen
    {
        public static Wave When(Battle b, Placement p)
        {
            if (p.Every <= 0) return When(b, p.Wave, p.Arrive);
            var w = Turns(b, $"burrow {p.Col},{p.Row} {p.Arrive}/{p.Every}", b.NextArrival(p));
            w.Every = p.Every;
            // docs/systems/boss-gimmicks.md 4-3: nothing comes out of a shut grave.
            var at = new Hex(p.Col, p.Row);
            if (b.Stage.Boss.Graves.Contains(at) && b.GraveShut(at)) w.When = WaveWhen.Shut;
            return w;
        }

        public static Wave When(Battle b, string trigger, int arrive = 0)
        {
            if (trigger == null) return Turns(b, "turn " + arrive, arrive);
            var key = "wave " + trigger;
            if (b.Fired(trigger)) return new Wave { Key = key, When = WaveWhen.Soon, Left = 1 };
            var t = b.Stage.Triggers.FirstOrDefault(x => x.Id == trigger);
            if (t != null && t.Kind == TriggerKind.Turn) return Turns(b, key, t.Value);
            if (t != null && t.Kind == TriggerKind.Kills) return new Wave { Key = key, When = WaveWhen.Kills, Need = t.Value, Done = Math.Min(b.MinionsKilled, t.Value) };
            return new Wave { Key = key, When = t?.Kind == TriggerKind.Called ? WaveWhen.Called : WaveWhen.Reach };
        }

        // The enemy phase of turn n brings it, so on turn t the allies still move n - t + 1 times; a blocked arrival stays at 1.
        static Wave Turns(Battle b, string key, int turn)
        {
            var left = Math.Max(1, turn - b.Turn + 1);
            return new Wave { Key = key, When = left == 1 ? WaveWhen.Soon : WaveWhen.Turn, Left = left };
        }

        // Every enemy reinforcement not on the board yet, one entry per wave.
        public static List<Wave> Waves(Battle b)
        {
            var list = new List<Wave>();
            foreach (var p in b.Pending)
            {
                var w = When(b, p);
                var same = list.FirstOrDefault(x => x.Key == w.Key);
                if (same == null) list.Add(same = w);
                same.Who.Add(p);
            }
            return list.OrderBy(w => w.Order).ToList();
        }

        // docs/systems/triggers.md 1-5; a burrow adds how often it comes (waves.md 10).
        public static string WhenText(Wave w, bool ally = false)
        {
            var every = w.Every > 0 ? " · " + Loc.T("battle.every", w.Every) : "";
            switch (w.When)
            {
                case WaveWhen.Soon: return Loc.T(ally ? "trigger.soonAlly" : "trigger.soon") + every;
                case WaveWhen.Turn: return Loc.T("battle.turnsLeft", w.Left) + every;
                case WaveWhen.Shut: return Loc.T("trigger.shut") + every;
                case WaveWhen.Kills: return Loc.T("trigger.kills", w.Need);
                case WaveWhen.Called: return Loc.T("trigger.called");
            }
            return Loc.T(ally ? "trigger.camp" : "trigger.reach");
        }

        public static string WaveTip(Wave w) => WhenText(w) + " · " + string.Join(" · ",
            GameData.Minions.Select(m => (m, n: w.Who.Count(p => p.Kind == m.Key))).Where(x => x.n > 0).Select(x => Loc.Text(x.m.Name) + " " + x.n));

        public static List<ActionSlot> Slots(BattleSession s, BattleActions a)
        {
            var list = new List<ActionSlot>();
            var u = s.SelectedUnit;
            if (u == null || s.Battle.Phase != Phase.Player) return list;
            var silver = s.CanSilver(u);
            if (u.Acted && !silver) return list;
            var move = s.Mode == SelectMode.Move;
            var attack = s.Mode == SelectMode.Attack;
            var strike = s.Mode == SelectMode.StrikeAlly;
            var bury = s.Mode == SelectMode.Bury;
            var mend = s.Mode == SelectMode.Mend;
            var trap = s.Mode == SelectMode.Trap;
            var lamp = s.Mode == SelectMode.Lamp;
            var mound = s.Mode == SelectMode.Mound;
            void Add(int key, string icon, UnityEngine.Color c, string label, Action act, bool ready, bool on = false) =>
                list.Add(new ActionSlot { Key = key, Icon = icon, Color = c, Label = label, Act = act, Ready = ready && !u.Acted, On = on });
            Add(1, Kit.Icon.Mov, Ui.Steel, Loc.T(move ? "hud.cancelMove" : "hud.act.move"), a.Move, !u.Moved, move);
            Add(2, Kit.Icon.Atk, Ui.Steel, Loc.T(attack ? "hud.cancelAttack" : "hud.act.attack"), a.Attack,
                attack || s.Battle.Enemies.Any(e => s.CanEngage(u, e)), attack);
            Add(3, Kit.Icon.Dead, Ui.Blood, Loc.T(strike ? "hud.cancelStrike" : "hud.act.strikeAlly"), a.StrikeAlly,
                strike || s.Battle.Allies.Any(o => s.CanStrikeAlly(u, o)), strike);
            Add(4, Kit.Icon.Wait, Ui.Steel, Loc.T("unit.card.wait"), a.Wait, true);
            if (u.Has(Ability.Mend)) Add(5, Kit.Icon.Heal, Ui.Steel, Loc.T(mend ? "hud.cancelMend" : "hud.mend"), a.Mend, true, mend);
            else if (u.Has(Ability.Trap))
            {
                var left = s.Battle.TrapsLeft(u);
                Add(5, Kit.Icon.Trap, Ui.Steel, Loc.T(trap ? "hud.cancelTrap" : "hud.trap"), a.Trap, left > 0, trap);
                list[list.Count - 1].Count = left.ToString();
            }
            else if (u.Has(Ability.Lamp))
            {
                var left = s.Battle.LampsLeft(u);
                Add(5, Kit.Icon.Lamp, Ui.Candle, Loc.T(lamp ? "hud.cancelLamp" : "hud.lamp"), a.Lamp, left > 0, lamp);
                list[list.Count - 1].Count = left.ToString();
            }
            else if (u.Has(Ability.Bury)) Add(5, Kit.Icon.Fang, Ui.Spawn, bury ? Loc.T("hud.cancelBury") : SkillName(Ability.Bury), a.Bury, bury || s.Battle.Corpses.Any(c => s.Battle.CanBury(u, c)), bury);
            else if (BattleSession.SilverSkill(u) is var skill && skill != Ability.None)
            {
                var on = s.Mode == SelectMode.Silver;
                Add(5, SilverIcon(skill), Ui.Candle, on ? Loc.T("hud.cancelSilver", SkillName(skill)) : SkillName(skill), a.Silver, false, on);
                list[list.Count - 1].Ready = silver;
                list[list.Count - 1].Count = s.Battle.Silver.ToString();
            }
            if (u.Has(Ability.Mound))
            {
                var left = s.Battle.MoundsLeft(u);
                Add(6, Kit.Icon.Mound, Ui.Steel, Loc.T(mound ? "hud.cancelMound" : "hud.mound"), a.Mound, left > 0, mound);
                list[list.Count - 1].Count = left.ToString();
            }
            return list;
        }

        public static string SilverIcon(Ability a) => a == Ability.Bolt ? Kit.Icon.Bolt : a == Ability.Bell ? Kit.Icon.Bell : Kit.Icon.Chain;

        // battle-hud.md 3-4 8: skills that work by themselves are not actions; the picked paper shows them as small pictures.
        public static IEnumerable<Ability> Passives(Unit u) => u.Abil.Where(k => !(k is Ability.None or Ability.Mend or Ability.Bury or Ability.Trap or Ability.Lamp
            or Ability.Mound or Ability.Bolt or Ability.Bell or Ability.Chain)).Distinct();

        // battle-hud.md 3-7 5 (#156): why the hovered enemy cannot be shot from here, or null.
        public static string AimWhy(BattleSession s, Unit hover)
        {
            var aim = hover == null ? null : s.AimAt(hover.Pos);
            if (aim == null) return null;
            var (from, to, why, _) = aim.Value;
            switch (why)
            {
                case AimBlock.Wall: return Loc.T("aim.wall");
                case AimBlock.Range: return Loc.T("aim.range", Hex.Distance(from, to), s.SelectedUnit.Rng);
                case AimBlock.Perched: return Loc.T("aim.perched");
                case AimBlock.Asleep: return Loc.T("aim.asleep");
            }
            return null;
        }

        // battle-hud.md 3-10 (#156): what is special about a cell, one row each in the table's order; empty for a plain cell.
        public static List<DetailModel.State> TileTerms(Battle b, Hex h)
        {
            var list = new List<DetailModel.State>();
            var board = b.Board;
            if (!board.InBounds(h)) return list;
            void Add(string id, string icon, UnityEngine.Color c, string name, string desc) =>
                list.Add(new DetailModel.State { Id = id, Icon = icon, Color = c, Name = name, Desc = desc });
            var s = b.Stage;
            if (s.Spots.Contains(h))
            {
                if (s.Goal == Goal.Defense) Add("hold", Kit.Icon.Flag, Ui.Candle, Loc.T("tile.hold"), Loc.T("tile.hold.desc", s.Hold));
                else if (s.Goal == Goal.Escort) Add("goal", Kit.Icon.Flag, Ui.Steel, Loc.T("tile.goal"), Loc.T("tile.goal.desc", Loc.Text(s.EscortName)));
            }
            var door = s.Doors.FirstOrDefault(d => d.Hexes.Contains(h));
            var closed = door != null && board.At(h) == Terrain.Rock;
            if (closed) Add("door", Kit.Icon.Lock, Ui.Blood, Loc.T("tile.door"), Loc.T("tile.door.desc", WhenText(When(b, door.Trigger))));
            foreach (var t in s.Triggers.Where(t => t.Kind == TriggerKind.Reach && !b.Fired(t.Id) && t.Hexes.Contains(h) && !b.Upcoming.Any(r => r.Hexes.Contains(h))))
            {
                var fx = new List<string>();
                if (s.Doors.Any(d => d.Trigger == t.Id)) fx.Add(Loc.T("tile.fx.door"));
                var foes = b.Pending.Count(p => p.Wave == t.Id);
                if (foes > 0) fx.Add(Loc.T("tile.fx.foes", foes));
                foreach (var r in b.Upcoming.Where(r => r.Trigger == t.Id)) fx.Add(Loc.T("tile.fx.allies", r.Pop));
                Add("trigger", Kit.Icon.Star, Ui.Candle, Loc.T("tile.trigger"), Loc.T("tile.trigger.desc", string.Join(" · ", fx)));
            }
            if (b.Gimmick == Gimmick.Graves && s.Boss.Graves.Contains(h)) Add("grave", Kit.Icon.Dead, Ui.Blood, Loc.T("state.graves"), Loc.T("tile.grave.desc", Battle.GraveCut));
            if (b.NextPerch == h) Add("perch", Kit.Icon.Boss, Ui.Blood, Loc.T("tile.perch"), DetailModel.PerchText(b));
            var trap = b.Traps.FirstOrDefault(x => x.Pos == h);
            if (trap != null) Add("trap", Kit.Icon.Trap, Ui.Steel, Loc.T("tile.trap"), Loc.T("tile.trap.desc", trap.Damage));
            if (board.Lamps.ContainsKey(h)) Add("lamp", Kit.Icon.Lamp, Ui.Candle, Loc.T("tile.lamp"), Loc.T("rules.term.light.desc"));
            var ground = board.At(h);
            if (board.Lit(h) && !board.Lamps.ContainsKey(h))
                Add("light", Kit.Icon.Star, Ui.Candle, Loc.T(ground == Terrain.Torch ? "tile.torch" : ground == Terrain.Sun ? "tile.sun" : "tile.lit"), Loc.T("rules.term.light.desc"));
            if (ground == Terrain.Rough) Add("rough", Kit.Icon.Mov, Ui.Muted, Loc.T("terrain.rough"), Loc.T("terrain.rough.note"));
            if (ground == Terrain.Rock && !closed) Add("wall", Kit.Icon.Def, Ui.Muted, Loc.T("tile.wall"), Loc.T("tile.wall.desc"));
            if (ground == Terrain.Gap) Add("gap", Kit.Icon.Rng, Ui.Muted, Loc.T("tile.gap"), Loc.T("tile.gap.desc"));
            if (ground is Terrain.Tower or Terrain.Brazier or Terrain.Boulder or Terrain.Keg or Terrain.Fence) list.Add(PropTerm(ground.ToString().ToLowerInvariant(), board.HpAt(h)));
            if (ground == Terrain.Mound) Add("mound", Kit.Icon.Mound, Ui.Steel, Loc.T("tile.mound"), Loc.T("tile.mound.desc", board.HpAt(h), Battle.MoundHp));
            return list;
        }

        // The things on the board to use (docs/systems/props.md), the same words on the hover card and the first-meeting card.
        static DetailModel.State PropTerm(string id, int hp = Battle.FenceHp)
        {
            var (icon, color, args) = id switch
            {
                "tower" => (Kit.Icon.Rng, Ui.Steel, new object[] { Battle.TowerReach }),
                "brazier" => (Kit.Icon.Lamp, Ui.Candle, new object[0]),
                "boulder" => (Kit.Icon.Mound, Ui.Steel, new object[] { Battle.BoulderRoll, Battle.BoulderDamage }),
                "keg" => (Kit.Icon.Lamp, Ui.Candle, new object[] { Battle.KegDamage }),
                _ => (Kit.Icon.Def, Ui.Steel, new object[] { hp, Battle.FenceHp }),
            };
            return new DetailModel.State { Id = id, Icon = icon, Color = color, Name = Loc.T("tile." + id), Desc = Loc.T("tile." + id + ".desc", args) };
        }

        public static string PrimaryLabel(Battle b, bool enemyPlaying, out bool enabled, float speed = 1f)
        {
            enabled = true;
            if (enemyPlaying) { enabled = false; return Loc.T("hud.enemyActingSpeed", speed); }
            switch (b.Phase)
            {
                case Phase.Deploy:
                    enabled = b.Reinforcing || b.Allies.Any();
                    return Loc.T(b.Reinforcing ? "battle.reinforceDone" : "battle.start");
                case Phase.Player: return Loc.T("battle.endTurn");
                case Phase.Enemy: enabled = false; return Loc.T("hud.enemyActingSpeed", speed);
            }
            return Loc.T("battle.results");
        }

        // ui-style.md 14-1-6: the guide line stays only where it is the sole feedback for a mode (placing units, execute).
        public static bool ShowsHint(BattleSession s, bool enemyPlaying) => !enemyPlaying && (s.Battle.Phase == Phase.Deploy || s.Mode != SelectMode.None || s.Group.Count > 0 || !s.Flash.IsEmpty);

        public static string Hint(BattleSession s, bool enemyPlaying) => Loc.Text(enemyPlaying ? new Message("hint.enemyActing") : s.Hint);

        public static string SkillName(Ability a) => Loc.T("skill." + char.ToLowerInvariant(a.ToString()[0]) + a.ToString().Substring(1));

        public static string Note(Unit o)
        {
            switch (o.Role)
            {
                case Role.Ally: return Loc.Text(GameData.Type(o.Type).Desc);
                case Role.Minion: return Loc.Text(GameData.Minion(o.Minion).Note);
                case Role.Vampire: return Loc.T("unit.card.vampireNote", Rules.MoonWake, Rules.MoonMax, o.Heal);
                case Role.Escort: return Loc.T(o.Auto ? "state.auto.desc" : "unit.card.escortNote");
            }
            return Loc.T("unit.card.spawnNote", o.Origin);
        }

        // battle-hud.md 6-1 5: the rules window's terms in their groups.
        public static (string Id, DetailModel.State[] Terms)[] RuleGroups => new[]
        {
            ("moon", new[]
            {
                Rule("moon", Kit.Icon.Moon, Rules.MoonMax),
                Rule("coffin", Kit.Icon.Boss, Rules.MoonWake),
                Rule("gaze", Kit.Icon.Gaze),
                Rule("target", Kit.Icon.Target, Rules.MoonMax),
                Rule("drain", Kit.Icon.Hp),
            }),
            ("turn", new[]
            {
                Rule("turn", Kit.Icon.Fang),
                Rule("corpse", Kit.Icon.Skulls),
                Rule("spawn", Kit.Icon.Pop),
                Rule("light", Kit.Icon.Star),
            }),
            ("battle", new[]
            {
                Rule("exec", Kit.Icon.Dead),
                Rule("damage", Kit.Icon.Atk),
                Rule("silver", Kit.Icon.Silver),
            }),
        };

        static DetailModel.State Rule(string id, string icon, params object[] args) => Term(id, icon, ReportPaper.Ink2, args);

        public sealed class RuleCard { public string Icon, Name, Line; public UnityEngine.Color Color = ReportPaper.Ink; }

        // docs/ui/rule-cards.md 3: a card id is "<kind>:<key>" (Campaign.NewRules); rules reuse their term from the rules window.
        public static RuleCard Card(string id)
        {
            var at = id.IndexOf(':');
            var kind = id.Substring(0, at);
            var key = id.Substring(at + 1);
            switch (kind)
            {
                case "rule":
                    var t = RuleGroups.SelectMany(x => x.Terms).First(x => x.Id == key);
                    return new RuleCard { Icon = t.Icon, Name = t.Name, Line = t.Desc };
                case "unit":
                    return new RuleCard { Icon = key, Name = Loc.Text(GameData.Type(key).Name), Line = Loc.T("card.unit." + key) };
                case "foe":
                    return new RuleCard { Icon = key, Color = ReportPaper.Doom, Name = Loc.Text(GameData.Minion(key).Name), Line = Loc.T("card.foe." + key) };
                case "state":
                    return new RuleCard { Icon = key == "horn" ? "skeleton" : Kit.Icon.Boss, Color = ReportPaper.Doom, Name = Loc.T(key == "horn" ? "hornblower.name" : "state." + key), Line = Loc.T("state." + key + ".desc") };
                case "tile":
                    var tile = PropTerm(key);
                    return new RuleCard { Icon = tile.Icon, Name = tile.Name, Line = tile.Desc };
            }
            return new RuleCard { Icon = Kit.Icon.Flag, Name = Loc.T("card.goal." + key + ".name"), Line = Loc.T("card.goal." + key) };
        }

        public static DetailModel.State Term(string id, string icon, UnityEngine.Color c, params object[] args) =>
            new DetailModel.State { Id = id, Icon = icon, Color = c, Name = Loc.T("rules.term." + id), Desc = Loc.T("rules.term." + id + ".desc", args) };
    }
}
