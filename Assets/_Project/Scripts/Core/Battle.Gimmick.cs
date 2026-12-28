using System;
using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Core
{
    // docs/systems/boss-gimmicks.md.
    public sealed partial class Battle
    {
        public const int GraveCut = 2, VeilReach = 3, ProxyReach = 2;

        public Gimmick Gimmick => Vampire is Unit v && Stage.Boss.Bars.Length > 0 ? Stage.Boss.Bars[v.Bar] : Gimmick.None;

        // The one being emptied included.
        public int BarsLeft => Vampire is Unit v ? Math.Max(1, Stage.Boss.Bars.Length) - v.Bar : 0;
        public Hex? NextPerch => Vampire is Unit v && v.Bar < Stage.Boss.Perches.Length ? Stage.Boss.Perches[v.Bar] : (Hex?)null;

        public bool GraveShut(Hex h) => UnitAt(h) != null || Board.At(h) == Terrain.Mound;

        int GravesCut() => Gimmick == Gimmick.Graves ? GraveCut * Stage.Boss.Graves.Count(h => !GraveShut(h)) : 0;

        bool Veiled(Unit att, Unit def) => Gimmick == Gimmick.Veil && Hex.Distance(att.Pos, def.Pos) >= VeilReach && !Board.Lit(def.Pos);

        // Who an attack on def lands on: def, or the minion that takes it in the boss's place.
        public Unit Struck(Unit def) => bolt || def.Role != Role.Vampire || Gimmick != Gimmick.Proxy ? def
            : units.Where(u => u.Role == Role.Minion && !Perched(u) && Hex.Distance(u.Pos, def.Pos) <= ProxyReach).OrderBy(u => Hex.Distance(u.Pos, def.Pos)).FirstOrDefault() ?? def;

        // The ally the boss trades places with once an attack hits it; null when it will not.
        public Unit DancePartner => Vampire is Unit v && Gimmick == Gimmick.Dance && !v.Asleep && !v.Danced
            ? Allies.OrderByDescending(a => Hex.Distance(a.Pos, v.Pos)).FirstOrDefault() : null;

        void Dance(Unit v)
        {
            if (!(DancePartner is Unit far)) return;
            v.Danced = true;
            (far.Pos, v.Pos) = (v.Pos, far.Pos);
            Emit(BattleEvent.Blinked(v.Id, v.Pos));
            Emit(BattleEvent.Blinked(far.Id, far.Pos));
            Say(new Message("log.dance", v.Name, far.Name), "k");
        }

        public const int RallyReach = 3;

        // Whether the next perch is the one the boss makes its stand at.
        public bool StandNext => Stage.Boss.Stands && Vampire is Unit v && v.Bar == Stage.Boss.Perches.Length - 1;

        // docs/systems/boss-gimmicks.md 1-1 6: the guards the boss wakes when it next falls back.
        public List<Unit> Roost()
        {
            if (!(NextPerch is Hex to)) return new List<Unit>();
            var guards = units.Where(u => u.Role == Role.Minion && u.Stance == Stance.Guard && u.Hp > 0).ToList();
            var near = guards.Where(u => Hex.Distance(u.Pos, to) <= RallyReach).ToList();
            return guards.Where(u => near.Contains(u) || u.Group != null && near.Any(n => n.Group == u.Group)).ToList();
        }

        public const int PostReach = 3;

        // docs/systems/boss-gimmicks.md 1-1 7: in a last stand it fights only within three hexes of its post.
        internal static bool Keeps(Unit e, Hex to) => !(e.Post is Hex post) || Hex.Distance(to, post) <= PostReach;

        // Whether it could strike at from its post were no one in the way: a crowd at the door does not draw it out, a shot across a rail does.
        bool Answers(Unit e, Hex at) => Board.Reachable(e.Pos, e.Mov, e.Side, new Occupant[Board.Cols * Board.Rows]).Any(r => Keeps(e, r.hex) && InRange(e, r.hex, at));

        // The pack in a last stand comes out as one while any of it could strike an ally, and goes back as one.
        bool Drawn() => units.Any(u => u.Post != null && units.Any(a => a.Side == Side.Ally && Answers(u, a.Pos)));

        void BreakBar(Unit v)
        {
            var perch = NextPerch;
            var (roost, stand) = (Roost(), StandNext);
            v.Bar++;
            v.Reeling = true;
            v.Hp = v.MaxHp = Stage.Boss.Hp;
            Emit(BattleEvent.BarBroken(v.Id, BarsLeft));
            Emit(BattleEvent.HpChanged(v.Id, v.Hp));
            Emit(BattleEvent.Popup(v.Id, PopupKind.BarBroken, new Message("popup.barBroken")));
            Say(new Message("log.barBroken", v.Name), "h");
            var from = v.Pos;
            if (perch is Hex to)
            {
                // Its own hex counts as empty: it has already scattered.
                v.Pos = Board.Cells.Where(h => Board.Walkable(h) && (h == from || OccupantAt(h) == Occupant.Empty)).OrderBy(h => Hex.Distance(h, to)).First();
                Emit(BattleEvent.Blinked(v.Id, v.Pos, far: true));
                Say(new Message("log.scatter", v.Name), "k");
            }
            if (roost.Count > 0)
            {
                Emit(BattleEvent.Rallied(v.Id, roost.Select(u => u.Pos).ToArray(), stand));
                Say(new Message("log.rally", v.Name), "h");
                foreach (var u in roost) Wake(u);
            }
            if (stand)
            {
                Say(new Message("log.stand", v.Name), "h");
                foreach (var u in roost.Append(v)) u.Post = u.Pos;
            }
            // Facing is a hex next to it, so it means nothing once it has moved.
            if (v.Pos != from || Gimmick != Gimmick.Shield) v.Facing = null;
        }
    }
}
