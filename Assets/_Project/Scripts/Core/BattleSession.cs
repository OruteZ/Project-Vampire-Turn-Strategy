using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Core
{
    public enum SelectMode { None, Move, Attack, StrikeAlly, Bury, Mend, Trap, Lamp, Mound, Silver }

    public enum Mark { Deploy, Move, Atk, Exec, Sel, Bury, Mend, MendNo, Hold, Goal, Arrive, Trigger, Reinforce, TrapSpot, Silver }

    public enum AimBlock { None, Wall, Range, Asleep, Perched }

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
    }

    public sealed class EnemyPreview
    {
        public readonly List<Hex> Moves = new List<Hex>();
        public readonly List<Hex> Attacks = new List<Hex>();
        public readonly List<Hex> Alert = new List<Hex>();
    }

    // docs/ui/battle-hud.md 3-11 5: where each ally sent together would stop, and the watched hexes that turned one of them aside.
    public sealed class GroupPreview
    {
        public List<(Unit Unit, Hex To)> Stops;
        public List<Hex> Alert;
    }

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
            DeployType = battle.Kinds[0];
        }

        // docs/ui/battle-hud.md 3-11: allies picked together. Selected is null while there are any.
        readonly List<int> group = new List<int>();
        public IReadOnlyList<int> Group => group;

        public Unit SelectedUnit => Selected is int id ? Battle.Find(id) : null;

        public Message Hint => Flash.IsEmpty ? HintText() : Flash;

        public void ClearFlash() => Flash = default;
        public void Tell(Message text) => Flash = text;

        void Inspect(Unit u) { InspectUnit = u?.Id; InspectCorpse = null; }

        void Deselect() { Selected = null; group.Clear(); Inspect(null); Mode = SelectMode.None; }

        public CommandResult Gather(IEnumerable<int> ids)
        {
            var able = ids.Where(id => Battle.CanMarch(Battle.Find(id))).ToList();
            if (Battle.Phase != Phase.Player || Mode != SelectMode.None || able.Count == 0) return Nothing;
            if (able.Count == 1) return Click(Battle.Find(able[0]).Pos);
            Flash = default;
            Deselect();
            group.AddRange(able);
            return Nothing;
        }

        public GroupPreview GroupPath(Hex? hover)
        {
            if (group.Count == 0 || !(hover is Hex h) || Battle.Phase != Phase.Player) return null;
            var watched = Battle.Enemies.Where(Battle.WaitingForAlert)
                .Select(e => EnemyRange(e.Pos)?.Alert).Where(a => a != null).ToList();
            var stops = Battle.GroupPlan(group, h, new HashSet<Hex>(watched.SelectMany(w => w)));
            var turned = watched.Count == 0 ? new List<Hex>() : Battle.GroupPlan(group, h, new Hex[0]).Except(stops).Select(s => s.to).ToList();
            return new GroupPreview { Stops = stops, Alert = watched.Where(w => w.Any(turned.Contains)).SelectMany(w => w).Distinct().ToList() };
        }

        // docs/systems/turn.md 3-9: one Move each, so triggers, saves and replays see nothing new.
        CommandResult March(Hex h)
        {
            if (Battle.UnitAt(h) is Unit foe && foe.Side == Side.Enemy) return Refuse("hint.groupMoveOnly");
            if (!Battle.Board.Walkable(h)) return Nothing;
            var stops = GroupPath(h).Stops;
            if (stops.Count == 0) return Refuse("reason.groupStuck");
            var walks = new List<BattleEvent>();
            var rest = new List<BattleEvent>();
            foreach (var (unit, to) in stops)
            {
                if (Battle.Phase != Phase.Player) break;
                foreach (var e in Battle.Move(unit.Id, to).Events)
                    if (e.Kind == BattleEventKind.Walk) walks.Add(BattleEvent.Walk(e.UnitId, e.Path, e.At, abreast: true));
                    else rest.Add(e);
            }
            Deselect();
            walks.AddRange(rest);
            return After(CommandResult.Done(walks));
        }

        CommandResult Refuse(string why)
        {
            Flash = new Message(why);
            return CommandResult.Rejected(Flash);
        }

        CommandResult After(CommandResult r)
        {
            if (Selected is int id && Battle.Find(id) == null) Selected = null;
            foreach (var e in r.Events) if (e.Kind == BattleEventKind.Hint) Flash = e.Text;
            return r;
        }

        // The one silver skill a unit has, None for most (docs/content/units.md 3-4).
        public static Ability SilverSkill(Unit u) => u == null ? Ability.None : u.Abil.FirstOrDefault(a => a is Ability.Bolt or Ability.Bell or Ability.Chain);

        // battle-hud.md 3-4 10: a bell and a chain may follow the unit's action, so it stays pickable while this holds.
        public bool CanSilver(Unit u) => Battle.Units.Any(t => Battle.CanSilver(u, t));

        public bool Bolting => Mode == SelectMode.Silver && SilverSkill(SelectedUnit) == Ability.Bolt;

        // docs/ui/battle-hud.md 3-4 5 (#180): with no slot on the left button picks and inspects; with one on it acts on that mode's target.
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
            if (Mode != SelectMode.None && sel != null && (!sel.Acted || Mode == SelectMode.Silver))
            {
                if (Aimed(sel, h, u, co) is CommandResult r) { if (r.Ok) Mode = SelectMode.None; return r; }
                if (u == null && co == null) return Nothing;
            }
            if (u != null && u.Side == Side.Ally && !u.Auto)
            {
                group.Clear();
                if (u.Acted && !CanSilver(u)) { Selected = null; Mode = SelectMode.None; }
                else if (Selected != u.Id) { Selected = u.Id; Mode = SelectMode.None; }
                Inspect(u);
            }
            else if (u != null) Inspect(u);
            else if (co != null) { InspectUnit = null; InspectCorpse = co.Id; }
            else Deselect();
            return Nothing;
        }

        // The slot mode's target under the left button, or null when the hex is not one (then it is an ordinary pick).
        CommandResult? Aimed(Unit sel, Hex h, Unit u, Corpse co)
        {
            switch (Mode)
            {
                case SelectMode.Move:
                    if (Battle.CanSwap(sel, u)) return After(Battle.Swap(sel.Id, u.Id));
                    return !sel.Moved && u == null && co == null && Battle.Reach(sel).ContainsKey(h) ? After(Battle.Move(sel.Id, h)) : null;
                case SelectMode.Attack:
                    if (u == null || u.Side != Side.Enemy) return null;
                    Inspect(u);
                    return Engage(sel, u);
                case SelectMode.StrikeAlly: return CanStrikeAlly(sel, u) ? After(Battle.Execute(sel.Id, u.Id)) : null;
                case SelectMode.Bury: return co != null && Battle.CanBury(sel, co) ? After(Battle.Bury(sel.Id, co.Id)) : null;
                case SelectMode.Mend: return Battle.CanMend(sel, u) ? After(Battle.Mend(sel.Id, u.Id)) : null;
                case SelectMode.Trap: return Battle.CanTrap(sel, h) ? After(Battle.SetTrap(sel.Id, h)) : null;
                case SelectMode.Lamp: return Battle.CanLamp(sel, h) ? After(Battle.SetLamp(sel.Id, h)) : null;
                case SelectMode.Mound: return Battle.CanMound(sel, h) ? After(Battle.HeapMound(sel.Id, h)) : null;
                case SelectMode.Silver: return Battle.CanSilver(sel, u) ? After(Battle.UseSilver(sel.Id, u.Id)) : null;
            }
            return null;
        }

        // docs/ui/battle-hud.md 3-4 5 (#180): with no slot on, the right button does what the clicked thing calls for; with one on, it only turns it off.
        public CommandResult Order(Hex h)
        {
            Flash = default;
            if (Battle.Phase == Phase.Player && group.Count > 0) return March(h);
            var sel = SelectedUnit;
            if (Battle.Phase != Phase.Player || sel == null) return Nothing;
            if (Mode != SelectMode.None) { Mode = SelectMode.None; return Nothing; }
            if (sel.Acted) return Nothing;
            var u = Battle.UnitAt(h);
            var co = Battle.CorpseAt(h);
            if (co != null && Battle.CanBury(sel, co)) return After(Battle.Bury(sel.Id, co.Id));
            if (Battle.CanUse(sel, h)) return After(Battle.Use(sel.Id, h));
            if (Battle.CanSwap(sel, u)) return After(Battle.Swap(sel.Id, u.Id));
            if (!sel.Moved && u == null && co == null && Battle.Reach(sel).ContainsKey(h)) return After(Battle.Move(sel.Id, h));
            if (u != null && u.Side == Side.Enemy) return Engage(sel, u);
            return Nothing;
        }

        // docs/ui/battle-hud.md 3-4 5: the nearest hex a melee ally can still walk to and strike the foe from, one behind a shield first. Ranged allies never step in by themselves.
        public Hex? Approach(Unit sel, Unit foe)
        {
            if (sel == null || foe == null || foe.Side != Side.Enemy || foe.Asleep || sel.Rng > 1 || sel.Moved || sel.Acted || Battle.InRange(sel, sel.Pos, foe.Pos)) return null;
            return Battle.Reach(sel).Where(r => r.Key != sel.Pos && Battle.OccupantAt(r.Key) == Occupant.Empty && Battle.InRange(sel, r.Key, foe.Pos))
                .OrderBy(r => Battle.Fends(foe, r.Key)).ThenBy(r => r.Value).Select(r => (Hex?)r.Key).FirstOrDefault();
        }

        CommandResult Engage(Unit sel, Unit foe)
        {
            if (!(Approach(sel, foe) is Hex step)) return Strike(sel, foe);
            var moved = Battle.Move(sel.Id, step);
            if (!moved.Ok || Battle.Phase != Phase.Player || Battle.Find(sel.Id) == null) return After(moved);
            var hit = Battle.Attack(sel.Id, foe.Id);
            if (!hit.Ok) Flash = hit.Reason;
            return After(CommandResult.Done(moved.Events.Concat(hit.Events).ToList()));
        }

        CommandResult Strike(Unit sel, Unit foe)
        {
            var r = Battle.Attack(sel.Id, foe.Id);
            if (!r.Ok) Flash = r.Reason;
            return After(r);
        }

        public bool CanEngage(Unit sel, Unit foe) => foe != null && foe.Side == Side.Enemy && !foe.Asleep && (Battle.InRange(sel, sel.Pos, foe.Pos) || Approach(sel, foe) != null);

        // docs/systems/spawn.md 2: an ally attack is the same blow as on an enemy. Not oneself, not the escort, never by the escort.
        public bool CanStrikeAlly(Unit sel, Unit t) =>
            sel != null && t != null && sel.Role != Role.Escort && t.Role == Role.Ally && t != sel && Battle.InRange(sel, sel.Pos, t.Pos);

        public void Escape()
        {
            if (Battle.Phase != Phase.Player) return;
            Flash = default;
            Deselect();
        }

        public void Pick(string kind) { Flash = default; DeployType = kind; }

        public void Toggle(SelectMode mode)
        {
            if (mode == SelectMode.StrikeAlly && SelectedUnit?.Role == Role.Escort) return;
            Flash = default;
            Mode = Mode == mode ? SelectMode.None : mode;
        }

        public void ClearMode() { Flash = default; Mode = SelectMode.None; }

        public CommandResult Wait()
        {
            Flash = default;
            var s = SelectedUnit;
            if (s == null) return Nothing;
            var r = Battle.Wait(s.Id);
            if (!CanSilver(s)) Selected = null;
            Mode = SelectMode.None;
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
                case Phase.Deploy: return new Message(Battle.Used(t => t.Pop) < Battle.PopCap ? "hint.deploy" : "hint.deployed");
                case Phase.Enemy: return new Message("hint.enemyActing");
                case Phase.Over: return new Message("hint.over");
            }
            var sel = SelectedUnit;
            if (group.Count > 0) return new Message("hint.group");
            if (sel == null) return new Message("hint.select");
            if (Mode == SelectMode.Move) return new Message("hint.moveMode");
            if (Mode == SelectMode.Attack) return new Message("hint.attackMode");
            if (Mode == SelectMode.StrikeAlly) return new Message("hint.strikeMode");
            if (Mode == SelectMode.Bury) return new Message("hint.buryMode");
            if (Mode == SelectMode.Mend) return new Message("hint.mend");
            if (Mode == SelectMode.Trap) return new Message("hint.trap");
            if (Mode == SelectMode.Lamp) return new Message("hint.lamp");
            if (Mode == SelectMode.Mound) return new Message("hint.mound");
            if (Mode == SelectMode.Silver) return new Message("hint." + SilverSkill(sel).ToString().ToLowerInvariant());
            if (sel.Acted) return new Message("hint.acted");
            return new Message(sel.Moved ? "hint.attack" : "hint.moveAttack");
        }

        public List<MarkedHex> Overlay()
        {
            var o = new List<MarkedHex>();
            var b = Battle;
            o.AddRange(b.Stage.Spots.Select(h => new MarkedHex(b.Stage.Goal == Goal.Defense ? Mark.Hold : Mark.Goal, h)));
            o.AddRange(b.Pending.Select(p => new MarkedHex(Mark.Arrive, new Hex(p.Col, p.Row))));
            if (!b.Reinforcing) o.AddRange(b.Upcoming.SelectMany(r => r.Hexes).Where(h => b.Phase != Phase.Deploy || !b.InDeploy(h)).Select(h => new MarkedHex(Mark.Reinforce, h)));
            o.AddRange(b.Stage.Triggers.Where(t => t.Kind == TriggerKind.Reach && !b.Fired(t.Id)).SelectMany(t => t.Hexes).Where(h => !b.Upcoming.Any(r => r.Hexes.Contains(h))).Select(h => new MarkedHex(Mark.Trigger, h)));
            o.AddRange(b.Stage.Doors.SelectMany(d => d.Hexes).Where(h => b.Board.At(h) == Terrain.Rock).Select(h => new MarkedHex(Mark.Arrive, h)));
            if (b.Phase == Phase.Deploy) o.AddRange(b.Board.Cells.Where(b.InDeploy).Select(h => new MarkedHex(Mark.Deploy, h)));
            var sel = SelectedUnit;
            if (b.Phase == Phase.Player) o.AddRange(b.Units.Where(u => group.Contains(u.Id)).Select(u => new MarkedHex(Mark.Sel, u.Pos)));
            if (sel != null && b.Phase == Phase.Player)
            {
                if (!sel.Acted)
                {
                    var none = Mode == SelectMode.None;
                    if (none || Mode == SelectMode.Move)
                    {
                        if (!sel.Moved) o.AddRange(b.Reach(sel).Keys.Where(h => h != sel.Pos).Select(h => new MarkedHex(Mark.Move, h)));
                        o.AddRange(b.Allies.Where(a => b.CanSwap(sel, a)).Select(a => new MarkedHex(Mark.Move, a.Pos)));
                    }
                    if (none || Mode == SelectMode.Attack) o.AddRange(b.Enemies.Where(e => CanEngage(sel, e)).Select(e => new MarkedHex(Mark.Atk, e.Pos)));
                    if (none || Mode == SelectMode.Bury) o.AddRange(b.Corpses.Where(c => b.CanBury(sel, c)).Select(c => new MarkedHex(Mark.Bury, c.Pos)));
                    if (none) o.AddRange(b.Board.Cells.Where(h => b.CanUse(sel, h)).Select(h => new MarkedHex(Mark.TrapSpot, h)));
                    if (Mode == SelectMode.StrikeAlly)
                        o.AddRange(b.Allies.Where(a => CanStrikeAlly(sel, a)).Select(a => new MarkedHex(Mark.Exec, a.Pos)));
                    else if (Mode == SelectMode.Trap)
                        o.AddRange(b.Board.Neighbors(sel.Pos).Where(h => b.CanTrap(sel, h)).Select(h => new MarkedHex(Mark.TrapSpot, h)));
                    else if (Mode == SelectMode.Lamp)
                        o.AddRange(b.Board.Neighbors(sel.Pos).Where(h => b.CanLamp(sel, h)).Select(h => new MarkedHex(Mark.TrapSpot, h)));
                    else if (Mode == SelectMode.Mound)
                        o.AddRange(b.Board.Neighbors(sel.Pos).Where(h => b.CanMound(sel, h)).Select(h => new MarkedHex(Mark.TrapSpot, h)));
                    else if (Mode == SelectMode.Mend)
                        o.AddRange(b.Units.Where(a => a != sel && a.Side == Side.Ally && Hex.Distance(sel.Pos, a.Pos) <= Battle.MendRange(sel)).Select(a => new MarkedHex(b.CanMend(sel, a) ? Mark.Mend : Mark.MendNo, a.Pos)));
                }
                if (Mode == SelectMode.Silver) o.AddRange(b.Units.Where(t => b.CanSilver(sel, t)).Select(t => new MarkedHex(Mark.Silver, t.Pos)));
                o.Add(new MarkedHex(Mark.Sel, sel.Pos));
            }
            return o;
        }

        bool Aiming => Mode == SelectMode.None || Mode == SelectMode.Attack || Bolting;

        // One push direction when the pusher is known, all possible approach sides otherwise.
        public IEnumerable<Hex> PropRange(Hex? hover)
        {
            var b = Battle;
            var board = b.Board;
            if (!(hover is Hex h) || !board.InBounds(h) || b.Phase is not (Phase.Deploy or Phase.Player))
                return Enumerable.Empty<Hex>();
            var sel = SelectedUnit;
            var cells = new HashSet<Hex>();
            void Blast(Hex keg)
            {
                if (!cells.Add(keg)) return;
                foreach (var n in board.Neighbors(keg))
                {
                    if (board.At(n) == Terrain.Keg) Blast(n);
                    else cells.Add(n);
                }
            }
            switch (board.At(h))
            {
                case Terrain.Keg:
                    Blast(h);
                    break;
                case Terrain.Boulder:
                    if (b.CanUse(sel, h)) return b.RollPath(sel.Pos, h);
                    foreach (var from in board.Neighbors(h).Where(board.Walkable))
                        cells.UnionWith(b.RollPath(from, h));
                    break;
                case Terrain.Brazier:
                case Terrain.Torch:
                    cells.Add(h);
                    cells.UnionWith(board.Neighbors(h).Where(board.Walkable));
                    break;
                case Terrain.Tower:
                    var shooter = b.UnitAt(h) ?? sel;
                    if (shooter?.Side == Side.Ally && shooter.Rng >= 2)
                        cells.UnionWith(board.Cells.Where(to => to != h && board.Walkable(to) && b.InRange(shooter, h, to)));
                    break;
            }
            if (!board.Lamps.TryGetValue(h, out var radius) && Mode == SelectMode.Lamp && b.CanLamp(sel, h))
                radius = Battle.LampRadius;
            if (radius > 0)
                cells.UnionWith(board.Cells.Where(to => board.Walkable(to) && Hex.Distance(h, to) <= radius));
            return cells;
        }

        // Show possible destinations and shots on this board, without choosing an AI target or waking a guard.
        public EnemyPreview EnemyRange(Hex? hover)
        {
            var b = Battle;
            if (!(hover is Hex h) || b.Phase is not (Phase.Deploy or Phase.Player)) return null;
            var e = b.UnitAt(h);
            if (e == null || e.Side != Side.Enemy || !Battle.CanAct(e)) return null;
            var moon = e.Role == Role.Vampire && b.MoonNext();
            if (moon && b.Marks.Count > 0)
            {
                if (b.MoonActs) return null;
                moon = false;
            }
            var preview = new EnemyPreview();
            if (b.WaitingForAlert(e))
            {
                preview.Alert.AddRange(b.Board.Cells.Where(c => b.Board.Walkable(c) && Hex.Distance(h, c) <= e.Alert && b.Board.Sees(h, c)));
                return preview;
            }

            if (b.Signals(e)) return preview;
            var origins = new List<Hex> { h };
            if (e.Stance != Stance.Hold)
                foreach (var to in b.Reach(e).Keys)
                {
                    if (to == h || !Battle.Keeps(e, to)) continue;
                    var trap = b.TrapOnPath(e, to);
                    if (trap != null && trap.Pos != to) continue;
                    preview.Moves.Add(to);
                    if (trap == null) origins.Add(to);
                }
            if (moon) return preview;
            foreach (var target in b.Board.Cells)
            {
                if (!b.Board.Walkable(target)) continue;
                foreach (var from in origins)
                {
                    if (from == target || !b.InRange(e, from, target)) continue;
                    if (b.OccupantAt(target) is Occupant.Empty or Occupant.Ally) preview.Attacks.Add(target);
                    break;
                }
            }
            return preview;
        }

        // docs/art/ui-style.md 8-6: Why says why the shot cannot be taken from where the unit stands; Wall is the wall that stops it.
        public (Hex From, Hex To, AimBlock Why, Hex? Wall)? AimAt(Hex? hover)
        {
            var sel = SelectedUnit;
            if (!(hover is Hex h) || sel == null || sel.Acted || !Aiming || Battle.Phase != Phase.Player) return null;
            var t = Battle.UnitAt(h);
            if (t == null || t.Side != Side.Enemy || Bolting && !t.IsUndead) return null;
            if (sel.Rng < 2) return Battle.Perched(t) ? (sel.Pos, h, AimBlock.Perched, null) : ((Hex, Hex, AimBlock, Hex?)?)null;
            if (t.Asleep) return (sel.Pos, h, AimBlock.Asleep, null);
            if (Hex.Distance(sel.Pos, h) > Battle.Range(sel, sel.Pos)) return (sel.Pos, h, AimBlock.Range, null);
            var wall = Battle.Board.Blocker(sel.Pos, h);
            return (sel.Pos, h, wall == null ? AimBlock.None : AimBlock.Wall, wall);
        }

        // docs/content/units.md 3-4: the two hexes a silver chain thrown at the hovered foe would trade.
        public (Hex Here, Hex There)? TradeAt(Hex? hover) => Mode == SelectMode.Silver && SilverSkill(SelectedUnit) == Ability.Chain && hover is Hex h
            && Battle.CanSilver(SelectedUnit, Battle.UnitAt(h)) ? (SelectedUnit.Pos, h) : ((Hex, Hex)?)null;

        // battle-hud.md 3-4 10: a walk cannot be taken back, so hovering a move cell shows the foes a chain would reach from it.
        public IEnumerable<Hex> ChainFrom(Hex? hover) => Battle.Silver > 0 && MovePath(hover)?.Last() is Hex to && to == hover
            ? Battle.Enemies.Where(e => Battle.Chains(SelectedUnit, to, e)).Select(e => e.Pos) : Enumerable.Empty<Hex>();

        // docs/art/ui-style.md 8-2: the hexes the selected ally would walk to the hovered move cell, its own first.
        public List<Hex> MovePath(Hex? hover)
        {
            var sel = SelectedUnit;
            if (!(hover is Hex h) || sel == null || sel.Moved || !(Aiming || Mode == SelectMode.Move) || Battle.Phase != Phase.Player) return null;
            if (Mode != SelectMode.Move && Approach(sel, Battle.UnitAt(h)) is Hex step) h = step;
            else if (Mode is SelectMode.Attack or SelectMode.Silver || h == sel.Pos || Battle.OccupantAt(h) != Occupant.Empty || !Battle.Reach(sel).ContainsKey(h)) return null;
            var path = Battle.Board.PathTo(sel.Pos, h, sel.Side, Battle.OccupantAt);
            path.Insert(0, sel.Pos);
            return path;
        }

        // docs/art/ui-style.md 8-6 6: every cell within the selected ranged ally's reach from where it stands, walls included.
        public IEnumerable<Hex> RangeCells()
        {
            var sel = SelectedUnit;
            if (sel == null || sel.Acted || Battle.Phase != Phase.Player) return Enumerable.Empty<Hex>();
            if (Mode == SelectMode.Mend && sel.Has(Ability.Mend)) return Battle.Board.Cells.Where(h => Hex.Distance(sel.Pos, h) <= Battle.MendRange(sel));
            if (sel.Rng < 2 || !Aiming) return Enumerable.Empty<Hex>();
            return Battle.Board.Cells.Where(h => Hex.Distance(sel.Pos, h) <= Battle.Range(sel, sel.Pos));
        }

        public MoonMark Moon()
        {
            var b = Battle;
            var v = b.Vampire;
            if (v == null || !b.MoonNext() || b.Phase != Phase.Player) return null;
            var t = b.EatTarget is int id ? b.Find(id) : null;
            // battle-hud.md 3-7 2: a trap on its way or every ally in light means no mark next phase, so no "marking" line.
            var label = t != null ? new Message("moon.nextTurn") : b.EatTarget.HasValue ? new Message("moon.starving")
                : b.Watched().Count > 0 ? new Message("moon.marking") : default;
            return new MoonMark { Vampire = v.Pos, Target = t?.Pos, VampireLabel = label };
        }
    }
}
