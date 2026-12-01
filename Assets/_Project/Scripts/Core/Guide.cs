using System;
using System.Linq;

namespace VampireSpawn.Core
{
    // docs/ui/tutorial.md 1: the moments a first-time player is told about, in the order they win when several hold at once.
    public static class Guide
    {
        // The prologue's stage id, and the seen id that says it was won or skipped.
        public const string Intro = "intro";
        public const string Seen = "guide:";

        public static readonly string[] Ids = { "place", "select", "move", "attack", "end", "corpse", "spawn", "moon", "wake", "target", "light", "exec" };

        // The first moment that holds and was not shown before, or null.
        public static string Next(BattleSession s, Func<string, bool> seen) => Ids.FirstOrDefault(id => !seen(Seen + id) && On(id, s));

        public static bool On(string id, BattleSession s)
        {
            var b = s.Battle;
            if (id == "place") return b.Phase == Phase.Deploy && !b.Reinforcing;
            if (b.Phase != Phase.Player) return false;
            var sel = s.SelectedUnit;
            var prey = s.Moon() is MoonMark m && m.Target.HasValue && !m.Safe;
            switch (id)
            {
                case "select": return sel == null && b.Allies.Any(u => !u.Acted);
                case "move": return sel != null && !sel.Moved && !sel.Acted;
                case "attack": return sel != null && !sel.Acted && b.Enemies.Any(e => !e.Asleep && b.InRange(sel, sel.Pos, e.Pos));
                case "end": return b.Allies.Any(u => u.Acted) && (sel == null || sel.Acted);
                case "corpse": return b.Corpses.Count > 0;
                case "spawn": return b.Units.Any(u => u.Role == Role.Spawn);
                case "moon": return b.Stage.HasBoss && b.Moon > 0;
                case "wake": return b.Vampire != null && !b.Vampire.Asleep;
                case "target":
                case "light": return prey;
                case "exec": return prey && b.Stats.Drained > 0;
            }
            return false;
        }

        // The cell the moment is about, ringed on the board; null when it is about the HUD.
        public static Hex? At(string id, BattleSession s)
        {
            var b = s.Battle;
            switch (id)
            {
                case "corpse": return b.Corpses.FirstOrDefault()?.Pos;
                case "spawn": return b.Units.FirstOrDefault(u => u.Role == Role.Spawn)?.Pos;
                case "wake": return b.Vampire?.Pos;
                case "target":
                case "exec": return s.Moon()?.Target;
            }
            return null;
        }
    }
}
