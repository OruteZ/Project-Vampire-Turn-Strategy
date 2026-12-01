using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Core
{
    public enum SelectMode { Act, Execute, Mend, Trap, Lamp, Mound }

    public enum Mark { Deploy, Move, Atk, Exec, Sel, MarkZone, Target, Bury, Mend, Hold, Goal, Arrive, Trigger, Reinforce, Trap, TrapSpot }

    public enum AimBlock { None, Wall, Range, Asleep }

    public readonly struct MarkedHex
    {
        public readonly Mark Mark;
        public readonly Hex Hex;
        public MarkedHex(Mark mark, Hex hex) { Mark = mark; Hex = hex; }
    }

    public sealed class MoonMark
    {
        public Hex Vampire;
        public Message VampireLabel;
        public Hex? Target;
        public Message TargetLabel;
        public bool Safe;
    }

    // Click and selection state of the battle screen. Threat cells are not drawn: docs/ui/battle-hud.md 1-4.
    public sealed class BattleSession
    {
        public readonly Battle Battle;
        public int? Selected { get; private set; }
        public int? InspectUnit { get; private set; }
        public int? InspectCorpse { get; private set; }
        public SelectMode Mode { get; private set; }
        public string DeployType { get; private set; }
        public Message Flash { get; private set; }

        static readonly CommandResult Nothing = CommandResult.Done(new List<BattleEvent>());

        public BattleSession(Battle battle)
        {
            Battle = battle;
            DeployType = battle.Stage.Units[0];
        }

        public Unit SelectedUnit => Selected is int id ? Battle.Find(id) : null;

        public Message Hint => Flash.IsEmpty ? HintText() : Flash;

        public void ClearFlash() => Flash = default;

        void Inspect(Unit u) { InspectUnit = u?.Id; InspectCorpse = null; }

        void Deselect() { Selected = null; Inspect(null); Mode = SelectMode.Act; }

        CommandResult After(CommandResult r)
        {
            if (Selected is int id && Battle.Find(id) == null) Selected = null;
            foreach (var e in r.Events) if (e.Kind == BattleEventKind.Hint) Flash = e.Text;
            return r;
        }

        public CommandResult Click(Hex h)
        {
            Flash = default;
            if (Battle.Phase == Phase.Enemy || Battle.Phase == Phase.Over) return Nothing;
            var u = Battle.UnitAt(h);
            var co = Battle.CorpseAt(h);
            if (Battle.Phase == Phase.Deploy)
            {
                if (u != null) { Inspect(u); return Nothing; }
                if (!Battle.InDeploy(h)) return Nothing;
                var placed = Battle.Place(DeployType, h);
                if (!placed.Ok) { Flash = placed.Reason; return placed; }
                Inspect(Battle.UnitAt(h));
                return placed;
            }
            var sel = SelectedUnit;
            if (sel != null && !sel.Acted)
            {
                if (Mode == SelectMode.Execute)
                {
                    if (u != null && u.Role == Role.Ally && u != sel && Battle.InRange(sel, sel.Pos, u.Pos)) return After(Battle.Execute(sel.Id, u.Id));
                    Mode = SelectMode.Act;
                    return Nothing;
                }
                if (Mode == SelectMode.Mend)
                {
                    Mode = SelectMode.Act;
                    return Battle.CanMend(sel, u) ? After(Battle.Mend(sel.Id, u.Id)) : Nothing;
                }
                if (Mode == SelectMode.Trap)
                {
                    Mode = SelectMode.Act;
                    return Battle.CanTrap(sel, h) ? After(Battle.SetTrap(sel.Id, h)) : Nothing;
                }
                if (Mode == SelectMode.Lamp)
                {
                    Mode = SelectMode.Act;
                    return Battle.CanLamp(sel, h) ? After(Battle.SetLamp(sel.Id, h)) : Nothing;
                }
                if (Mode == SelectMode.Mound)
                {
                    Mode = SelectMode.Act;
                    return Battle.CanMound(sel, h) ? After(Battle.HeapMound(sel.Id, h)) : Nothing;
                }
                if (co != null && Battle.CanBury(sel, co)) return After(Battle.Bury(sel.Id, co.Id));
                if (u != null && u.Side == Side.Enemy && !u.Asleep && Battle.InRange(sel, sel.Pos, u.Pos)) return After(Battle.Attack(sel.Id, u.Id));
                if (Battle.CanSwap(sel, u)) return After(Battle.Swap(sel.Id, u.Id));
                if (!sel.Moved && u == null && co == null && Battle.Reach(sel).ContainsKey(h)) return After(Battle.Move(sel.Id, h));
            }
            if (u != null && u.Side == Side.Ally) { Selected = u.Acted ? (int?)null : u.Id; Inspect(u); Mode = SelectMode.Act; }
            else if (u != null) Inspect(u);
            else if (co != null) { InspectUnit = null; InspectCorpse = co.Id; }
            else Deselect();
            return Nothing;
        }

        public void Escape()
        {
            if (Battle.Phase != Phase.Player) return;
            Flash = default;
            Deselect();
        }

        public void Pick(string kind) { Flash = default; DeployType = kind; }

        public void Toggle(SelectMode mode)
        {
            if (mode == SelectMode.Execute && SelectedUnit?.Role == Role.Escort) return;
            Flash = default;
            Mode = Mode == mode ? SelectMode.Act : mode;
        }

        public void ClearMode() { Flash = default; Mode = SelectMode.Act; }

        public CommandResult Wait()
        {
            Flash = default;
            var s = SelectedUnit;
            if (s == null) return Nothing;
            var r = Battle.Wait(s.Id);
            Selected = null;
            Mode = SelectMode.Act;
            return r;
        }

        public CommandResult Undo()
        {
            Flash = default;
            var id = Battle.UndoUnit;
            var r = Battle.UndoMove();
            if (r.Ok) { Selected = id; Inspect(Battle.Find(id.Value)); Mode = SelectMode.Act; }
            return r;
        }

        public CommandResult Start()
        {
            Flash = default;
            var r = Battle.Start();
            if (r.Ok) Inspect(null);
            return r;
        }

        public CommandResult EndTurn()
        {
            Flash = default;
            if (Battle.Phase != Phase.Player) return Nothing;
            Deselect();
            return After(Battle.EndTurn());
        }

        // A drop outside the board passes null and counts as a drop outside the deploy zone (recall).
        public CommandResult Drop(int id, Hex? to)
        {
            Flash = default;
            var r = After(Battle.Relocate(id, to ?? new Hex(-1, -1)));
            if (!r.Ok) return r;
            if (Battle.Find(id) == null) { if (InspectUnit == id) InspectUnit = null; }
            else Inspect(Battle.Find(id));
            return r;
        }

        public CommandResult Recall(int id)
        {
            Flash = default;
            var r = Battle.Recall(id);
            if (r.Ok) Inspect(null);
            return r;
        }

        public CommandResult ClearAllies(string kind = null)
        {
            Flash = default;
            var r = Battle.ClearAllies(kind);
            if (r.Ok) Inspect(null);
            return r;
        }

        public CommandResult UseSample() { Flash = default; return Battle.UseSample(); }

        Message HintText()
        {
            switch (Battle.Phase)
            {
                case Phase.Deploy: return new Message("hint.deploy", GameData.Type(DeployType).Name);
                case Phase.Enemy: return new Message("hint.enemyActing");
                case Phase.Over: return new Message("hint.over");
            }
            var sel = SelectedUnit;
            if (sel == null) return new Message("hint.select");
            if (Mode == SelectMode.Execute) return new Message("hint.execute");
            if (Mode == SelectMode.Mend) return new Message("hint.mend");
            if (Mode == SelectMode.Trap) return new Message("hint.trap");
            if (Mode == SelectMode.Lamp) return new Message("hint.lamp");
            if (Mode == SelectMode.Mound) return new Message("hint.mound");
            if (sel.Acted) return new Message("hint.acted");
            return new Message(sel.Moved ? "hint.attack" : "hint.moveAttack");
        }

        public List<MarkedHex> Overlay()
        {
            var o = new List<MarkedHex>();
            var b = Battle;
            o.AddRange(b.Stage.Spots.Select(h => new MarkedHex(b.Stage.Goal == Goal.Defense ? Mark.Hold : Mark.Goal, h)));
            o.AddRange(b.Pending.Select(p => new MarkedHex(Mark.Arrive, new Hex(p.Col, p.Row))));
            o.AddRange(b.Traps.Select(t => new MarkedHex(Mark.Trap, t.Pos)));
            if (!b.Reinforcing && b.Phase != Phase.Deploy) o.AddRange(b.Upcoming.SelectMany(r => r.Hexes).Select(h => new MarkedHex(Mark.Reinforce, h)));
            o.AddRange(b.Stage.Triggers.Where(t => t.Kind == TriggerKind.Reach && !b.Fired(t.Id)).SelectMany(t => t.Hexes).Select(h => new MarkedHex(Mark.Trigger, h)));
            o.AddRange(b.Stage.Doors.SelectMany(d => d.Hexes).Where(h => b.Board.At(h) == Terrain.Rock).Select(h => new MarkedHex(Mark.Arrive, h)));
            if (b.Phase == Phase.Deploy) o.AddRange(b.Board.Cells.Where(b.InDeploy).Select(h => new MarkedHex(Mark.Deploy, h)));
            var sel = SelectedUnit;
            if (sel != null && b.Phase == Phase.Player)
            {
                if (!sel.Moved && !sel.Acted)
                    o.AddRange(b.Reach(sel).Keys.Where(h => h != sel.Pos).Select(h => new MarkedHex(Mark.Move, h)));
                o.AddRange(b.Allies.Where(a => b.CanSwap(sel, a)).Select(a => new MarkedHex(Mark.Move, a.Pos)));
                if (!sel.Acted)
                {
                    if (Mode == SelectMode.Execute)
                        o.AddRange(b.Allies.Where(a => a != sel && b.InRange(sel, sel.Pos, a.Pos)).Select(a => new MarkedHex(Mark.Exec, a.Pos)));
                    else if (Mode == SelectMode.Trap)
                        o.AddRange(b.Board.Neighbors(sel.Pos).Where(h => b.CanTrap(sel, h)).Select(h => new MarkedHex(Mark.TrapSpot, h)));
                    else if (Mode == SelectMode.Lamp)
                        o.AddRange(b.Board.Neighbors(sel.Pos).Where(h => b.CanLamp(sel, h)).Select(h => new MarkedHex(Mark.TrapSpot, h)));
                    else if (Mode == SelectMode.Mound)
                        o.AddRange(b.Board.Neighbors(sel.Pos).Where(h => b.CanMound(sel, h)).Select(h => new MarkedHex(Mark.TrapSpot, h)));
                    else if (Mode == SelectMode.Mend)
                        o.AddRange(b.Units.Where(a => b.CanMend(sel, a)).Select(a => new MarkedHex(Mark.Mend, a.Pos)));
                    else
                    {
                        o.AddRange(b.Enemies.Where(e => !e.Asleep && b.InRange(sel, sel.Pos, e.Pos)).Select(e => new MarkedHex(Mark.Atk, e.Pos)));
                        o.AddRange(b.Corpses.Where(c => b.CanBury(sel, c)).Select(c => new MarkedHex(Mark.Bury, c.Pos)));
                    }
                }
                o.Add(new MarkedHex(Mark.Sel, sel.Pos));
            }
            var moon = Moon();
            if (moon != null)
            {
                var v = b.Vampire;
                o.AddRange(b.Board.Cells.Where(h => b.Board.Walkable(h) && Hex.Distance(v.Pos, h) <= Rules.EatRange && h != v.Pos).Select(h => new MarkedHex(Mark.MarkZone, h)));
                if (moon.Target is Hex t) o.Add(new MarkedHex(moon.TargetLabel.Key == "moon.target" ? Mark.Target : Mark.Exec, t));
            }
            return o;
        }

        // docs/art/ui-style.md 8-6: Why says why the shot cannot be taken from where the unit stands; Wall is the wall that stops it.
        public (Hex From, Hex To, AimBlock Why, Hex? Wall)? AimAt(Hex? hover)
        {
            var sel = SelectedUnit;
            if (!(hover is Hex h) || sel == null || sel.Rng < 2 || sel.Acted || Mode != SelectMode.Act || Battle.Phase != Phase.Player) return null;
            var t = Battle.UnitAt(h);
            if (t == null || t.Side != Side.Enemy) return null;
            if (t.Asleep) return (sel.Pos, h, AimBlock.Asleep, null);
            if (Hex.Distance(sel.Pos, h) > sel.Rng) return (sel.Pos, h, AimBlock.Range, null);
            var wall = Battle.Board.Blocker(sel.Pos, h);
            return (sel.Pos, h, wall == null ? AimBlock.None : AimBlock.Wall, wall);
        }

        // docs/art/ui-style.md 8-2: the hexes the selected ally would walk to the hovered move cell, its own first.
        public List<Hex> MovePath(Hex? hover)
        {
            var sel = SelectedUnit;
            if (!(hover is Hex h) || sel == null || sel.Moved || Mode != SelectMode.Act || Battle.Phase != Phase.Player) return null;
            if (h == sel.Pos || Battle.OccupantAt(h) != Occupant.Empty || !Battle.Reach(sel).ContainsKey(h)) return null;
            var path = Battle.Board.PathTo(sel.Pos, h, sel.Side, Battle.OccupantAt);
            path.Insert(0, sel.Pos);
            return path;
        }

        // docs/art/ui-style.md 8-6 6: every cell within the selected ranged ally's reach from where it stands, walls included.
        public IEnumerable<Hex> RangeCells()
        {
            var sel = SelectedUnit;
            if (sel == null || sel.Rng < 2 || sel.Acted || Mode != SelectMode.Act || Battle.Phase != Phase.Player) return Enumerable.Empty<Hex>();
            return Battle.Board.Cells.Where(h => Hex.Distance(sel.Pos, h) <= sel.Rng);
        }

        public MoonMark Moon()
        {
            var b = Battle;
            var v = b.Vampire;
            if (v == null || !b.MoonNext() || b.Phase != Phase.Player) return null;
            var m = new MoonMark { Vampire = v.Pos, VampireLabel = new Message(b.EatTarget.HasValue ? "moon.nextTurn" : "moon.starving") };
            var t = b.EatTarget is int id ? b.Find(id) : null;
            if (t != null)
            {
                var safe = Hex.Distance(v.Pos, t.Pos) > Rules.EatRange || b.Board.Lit(t.Pos);
                m.Target = t.Pos;
                m.Safe = safe;
                m.TargetLabel = new Message(safe ? "moon.safe" : "moon.target");
            }
            return m;
        }
    }
}
