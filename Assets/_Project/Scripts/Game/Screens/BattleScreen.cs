using System;
using System.Collections.Generic;
using System.Linq;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Screens
{
    public sealed class BattleActions
    {
        public Action Primary, Leave, Restart, BackToDeploy, Clear, Sample, Exec, Mend, Trap, Lamp, Mound, Wait, Aim, Retry, Redeploy, ToCamp, CloseOver, ToggleRules, ToggleLog, ToggleMenu, NextCard, CloseGuide, OpenSave, OpenLoad, CloseSlots;
        public Action<string> Pick, RecallKind;
        public Action<int> Recall, Detail, PressSlot;
        public Action<string> DetailKind;
    }

    public enum Arm { None, Leave, Restart, Redeploy, Slot }

    // battle-hud.md 6: leave and restart act on a second press inside the window; arming one disarms the other.
    public sealed class TwoPress
    {
        float until;
        public Arm Armed { get; private set; }
        // The save slot an Arm.Slot press is for (battle-hud.md 6-5 8); one armed row at a time.
        public int Slot { get; private set; } = -1;

        public bool Press(Arm which, float now, float seconds, int slot = -1)
        {
            if (Armed == which && Slot == slot && now <= until) { Armed = Arm.None; Slot = -1; return true; }
            Armed = which;
            Slot = slot;
            until = now + seconds;
            return false;
        }

        public bool Expire(float now)
        {
            if (Armed == Arm.None || now <= until) return false;
            Armed = Arm.None;
            Slot = -1;
            return true;
        }
    }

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
            return new OverInfo { Won = won, Camp = camp, Intro = intro, Stage = b.Stage, Line = b.EndLine, Stats = b.Stats, BonusOk = ok, Result = result };
        }

        public bool Won, Camp, Intro;
        public Stage Stage;
        public Message Line;
        public BattleStats Stats;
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
        // Uses left in this battle ("2/3"), for slots with a per-battle allowance.
        public string Count;
    }

    public enum WaveWhen { Soon, Turn, Reach, Kills }

    // docs/systems/waves.md 4, docs/art/ui-style.md 8-7: when one wave of reinforcements comes, as its cell badge and the brief's row show it.
    public sealed class Wave
    {
        // What "the same wave" means: one arrival turn, or one trigger.
        public string Key;
        public WaveWhen When;
        // Turn: ally turns left before it comes, this one included. Kills: Done of Need minions.
        public int Left, Need, Done;
        public readonly List<Placement> Who = new List<Placement>();

        // Soon, then the fewest turns left, then conditions.
        public int Order => When == WaveWhen.Turn ? 1000 + Left : (int)When * 100000;
    }

    public static class BattleScreen
    {
        public static Wave When(Battle b, string trigger, int arrive = 0)
        {
            if (trigger == null) return Turns(b, "turn " + arrive, arrive);
            var key = "wave " + trigger;
            if (b.Fired(trigger)) return new Wave { Key = key, When = WaveWhen.Soon, Left = 1 };
            var t = b.Stage.Triggers.FirstOrDefault(x => x.Id == trigger);
            if (t != null && t.Kind == TriggerKind.Turn) return Turns(b, key, t.Value);
            if (t != null && t.Kind == TriggerKind.Kills) return new Wave { Key = key, When = WaveWhen.Kills, Need = t.Value, Done = Math.Min(b.MinionsKilled, t.Value) };
            return new Wave { Key = key, When = WaveWhen.Reach };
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
                var w = When(b, p.Wave, p.Arrive);
                var same = list.FirstOrDefault(x => x.Key == w.Key);
                if (same == null) list.Add(same = w);
                same.Who.Add(p);
            }
            return list.OrderBy(w => w.Order).ToList();
        }

        // docs/systems/triggers.md 1-5.
        public static string WhenText(Wave w, bool ally = false)
        {
            switch (w.When)
            {
                case WaveWhen.Soon: return Loc.T(ally ? "trigger.soonAlly" : "trigger.soon");
                case WaveWhen.Turn: return Loc.T("battle.turnsLeft", w.Left);
                case WaveWhen.Kills: return Loc.T("trigger.kills", w.Need);
            }
            return Loc.T("trigger.reach");
        }

        public static string WaveTip(Wave w) => WhenText(w) + " · " + string.Join(" · ",
            GameData.Minions.Select(m => (m, n: w.Who.Count(p => p.Kind == m.Key))).Where(x => x.n > 0).Select(x => Loc.Text(x.m.Name) + " " + x.n));

        public static List<ActionSlot> Slots(BattleSession s, BattleActions a)
        {
            var list = new List<ActionSlot>();
            var u = s.SelectedUnit;
            if (u == null || u.Acted || s.Battle.Phase != Phase.Player) return list;
            var marks = s.Overlay();
            var exec = s.Mode == SelectMode.Execute;
            var mend = s.Mode == SelectMode.Mend;
            var trap = s.Mode == SelectMode.Trap;
            var lamp = s.Mode == SelectMode.Lamp;
            var mound = s.Mode == SelectMode.Mound;
            void Add(int key, string icon, UnityEngine.Color c, string label, Action act, bool ready, bool on = false) =>
                list.Add(new ActionSlot { Key = key, Icon = icon, Color = c, Label = label, Act = act, Ready = ready, On = on });
            Add(1, Kit.Icon.Mov, Ui.Steel, Loc.T("hud.act.move"), a.Aim, !u.Moved);
            Add(2, Kit.Icon.Atk, Ui.Steel, Loc.T("hud.act.attack"), a.Aim, marks.Any(m => m.Mark == Mark.Atk));
            Add(3, Kit.Icon.Wait, Ui.Steel, Loc.T("unit.card.wait"), a.Wait, true);
            if (u.Role != Role.Escort) Add(4, Kit.Icon.Dead, Ui.Blood, Loc.T(exec ? "unit.card.cancelExec" : "unit.card.exec"), a.Exec, true, exec);
            if (u.Has(Ability.Mend)) Add(5, Kit.Icon.Heal, Ui.Steel, Loc.T(mend ? "hud.cancelMend" : "hud.mend"), a.Mend, true, mend);
            else if (u.Has(Ability.Trap))
            {
                var left = s.Battle.TrapsLeft(u);
                Add(5, Kit.Icon.Trap, Ui.Steel, Loc.T(trap ? "hud.cancelTrap" : "hud.trap"), a.Trap, left > 0, trap);
                list[list.Count - 1].Count = left + "/" + Battle.TrapsCarried(u);
            }
            else if (u.Has(Ability.Lamp))
            {
                var left = s.Battle.LampsLeft(u);
                Add(5, Kit.Icon.Lamp, Ui.Candle, Loc.T(lamp ? "hud.cancelLamp" : "hud.lamp"), a.Lamp, left > 0, lamp);
                list[list.Count - 1].Count = left + "/" + Battle.LampsCarried(u);
            }
            else if (u.Has(Ability.Bury)) Add(5, Kit.Icon.Fang, Ui.Spawn, SkillName(Ability.Bury), a.Aim, marks.Any(m => m.Mark == Mark.Bury));
            if (u.Has(Ability.Mound))
            {
                var left = s.Battle.MoundsLeft(u);
                Add(6, Kit.Icon.Mound, Ui.Steel, Loc.T(mound ? "hud.cancelMound" : "hud.mound"), a.Mound, left > 0, mound);
                list[list.Count - 1].Count = left + "/" + Battle.MoundsHeld;
            }
            return list;
        }

        // battle-hud.md 3-4 8: skills that work by themselves are not actions; the unit block shows them as small rounds.
        public static IEnumerable<string> Passives(Unit u) =>
            u.Abil.Where(k => k != Ability.Mend && k != Ability.Bury && k != Ability.Trap && k != Ability.Lamp && k != Ability.Mound && k != Ability.None).Distinct().Select(SkillName);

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
            foreach (var t in s.Triggers.Where(t => t.Kind == TriggerKind.Reach && !b.Fired(t.Id) && t.Hexes.Contains(h)))
            {
                var fx = new List<string>();
                if (s.Doors.Any(d => d.Trigger == t.Id)) fx.Add(Loc.T("tile.fx.door"));
                var foes = b.Pending.Count(p => p.Wave == t.Id);
                if (foes > 0) fx.Add(Loc.T("tile.fx.foes", foes));
                foreach (var r in b.Upcoming.Where(r => r.Trigger == t.Id)) fx.Add(Loc.T("tile.fx.allies", r.Pop));
                Add("trigger", Kit.Icon.Star, Ui.Candle, Loc.T("tile.trigger"), Loc.T("tile.trigger.desc", string.Join(" · ", fx)));
            }
            var trap = b.Traps.FirstOrDefault(x => x.Pos == h);
            if (trap != null) Add("trap", Kit.Icon.Trap, Ui.Steel, Loc.T("tile.trap"), Loc.T("tile.trap.desc", trap.Damage));
            if (board.Lamps.ContainsKey(h)) Add("lamp", Kit.Icon.Lamp, Ui.Candle, Loc.T("tile.lamp"), Loc.T("rules.term.light.desc"));
            var ground = board.At(h);
            if (board.Lit(h) && !board.Lamps.ContainsKey(h))
                Add("light", Kit.Icon.Star, Ui.Candle, Loc.T(ground == Terrain.Torch ? "tile.torch" : ground == Terrain.Sun ? "tile.sun" : "tile.lit"), Loc.T("rules.term.light.desc"));
            if (ground == Terrain.Rough) Add("rough", Kit.Icon.Mov, Ui.Muted, Loc.T("terrain.rough"), Loc.T("terrain.rough.note"));
            if (ground == Terrain.Rock && !closed) Add("wall", Kit.Icon.Def, Ui.Muted, Loc.T("tile.wall"), Loc.T("tile.wall.desc"));
            if (ground == Terrain.Gap) Add("gap", Kit.Icon.Rng, Ui.Muted, Loc.T("tile.gap"), Loc.T("tile.gap.desc"));
            return list;
        }

        public static string Subtitle(Stage s, bool demo) => demo ? Loc.T("battle.demo") : Loc.T("battle.campaignSub", s.Label);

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
        public static bool ShowsHint(BattleSession s, bool enemyPlaying) => !enemyPlaying && (s.Battle.Phase == Phase.Deploy || s.Mode != SelectMode.Act || !s.Flash.IsEmpty);

        public static string Hint(BattleSession s, bool enemyPlaying) => Loc.Text(enemyPlaying ? new Message("hint.enemyActing") : s.Hint);

        public static string SkillName(Ability a) => Loc.T("skill." + char.ToLowerInvariant(a.ToString()[0]) + a.ToString().Substring(1));

        public static string Atk(Unit u) => u.Atk + (u.Bane > 0 ? "+" + u.Bane : "");

        public static string Skills(Unit o) => o.Abil.Count == 0 ? null : Loc.T("unit.card.skills", string.Join(", ", o.Abil.Select(SkillName)));

        public static string Note(Unit o)
        {
            switch (o.Role)
            {
                case Role.Ally: return Loc.Text(GameData.Type(o.Type).Desc);
                case Role.Minion: return Loc.Text(GameData.Minion(o.Minion).Note);
                case Role.Vampire: return Loc.T("unit.card.vampireNote", Rules.MoonWake, Rules.MoonMax, Rules.EatRange, o.Heal);
                case Role.Escort: return Loc.T("unit.card.escortNote");
            }
            return Loc.T("unit.card.spawnNote", o.Origin);
        }

        // battle-hud.md 6-1: the rules window as terms, the same name·colour·description shape as the detail window's states.
        public static List<DetailModel.State> RuleTerms => new List<DetailModel.State>
        {
            Term("turn", Kit.Icon.Fang, Ui.Spawn),
            Term("corpse", Kit.Icon.Skulls, Ui.Spawn),
            Term("coffin", Kit.Icon.Boss, Ui.Candle, Rules.MoonWake),
            Term("moon", Kit.Icon.Turn, Ui.Sun, Rules.MoonMax),
            Term("target", Kit.Icon.Target, Ui.Blood, Rules.EatRange),
            Term("drain", Kit.Icon.Hp, Ui.Blood, Rules.EatRange),
            Term("exec", Kit.Icon.Dead, Ui.Blood),
            Term("light", Kit.Icon.Star, Ui.Candle),
            Term("spawn", Kit.Icon.Pop, Ui.Spawn),
            Term("damage", Kit.Icon.Atk, Ui.Steel),
        };

        public sealed class RuleCard { public string Icon, Name, Line; public UnityEngine.Color Color; }

        // docs/ui/rule-cards.md 3: a card id is "<kind>:<key>" (Campaign.NewRules); rules reuse their term from the rules window.
        public static RuleCard Card(string id)
        {
            var at = id.IndexOf(':');
            var kind = id.Substring(0, at);
            var key = id.Substring(at + 1);
            switch (kind)
            {
                case "rule":
                    var t = RuleTerms.First(x => x.Id == key);
                    return new RuleCard { Icon = t.Icon, Color = t.Color, Name = t.Name, Line = t.Desc };
                case "unit":
                    return new RuleCard { Icon = key, Color = Ui.Steel, Name = Loc.Text(GameData.Type(key).Name), Line = Loc.T("card.unit." + key) };
                case "foe":
                    return new RuleCard { Icon = key, Color = Ui.Blood, Name = Loc.Text(GameData.Minion(key).Name), Line = Loc.T("card.foe." + key) };
            }
            return new RuleCard { Icon = Kit.Icon.Flag, Color = Ui.Steel, Name = Loc.T("card.goal." + key + ".name"), Line = Loc.T("card.goal." + key) };
        }

        static readonly Dictionary<string, string> GuideTerm = new Dictionary<string, string>
            { { "corpse", "corpse" }, { "spawn", "spawn" }, { "moon", "moon" }, { "wake", "coffin" }, { "target", "target" }, { "light", "light" }, { "exec", "exec" } };
        static readonly Dictionary<string, string> GuideIcon = new Dictionary<string, string>
            { { "place", Kit.Icon.Pop }, { "select", Kit.Icon.Up }, { "move", Kit.Icon.Mov }, { "attack", Kit.Icon.Atk }, { "end", Kit.Icon.Turn } };

        // docs/ui/tutorial.md 1: a rule moment reads as its term in the rules window, so the two never drift apart.
        public static DetailModel.State GuideCard(string id)
        {
            if (!GuideTerm.TryGetValue(id, out var term))
                return new DetailModel.State { Id = id, Icon = GuideIcon[id], Color = Ui.Steel, Name = Loc.T("guide." + id), Desc = Loc.T("guide." + id + ".desc") };
            var t = RuleTerms.First(x => x.Id == term);
            t.Id = id;
            return t;
        }

        public static DetailModel.State Term(string id, string icon, UnityEngine.Color c, params object[] args) =>
            new DetailModel.State { Id = id, Icon = icon, Color = c, Name = Loc.T("rules.term." + id), Desc = Loc.T("rules.term." + id + ".desc", args) };
    }
}
