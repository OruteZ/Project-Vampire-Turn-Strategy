using System;
using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Core
{
    public sealed partial class Battle
    {
        static readonly Role[] ActingOrder = { Role.Minion, Role.Spawn, Role.Vampire };

        // docs/systems/full-moon.md 3: on the coming enemy phase the vampire marks an ally or bites the marked one.
        public bool MoonNext()
        {
            var v = Vampire;
            return v != null && !v.Asleep && (EatTarget.HasValue || Moon >= Rules.MoonMax);
        }

        // docs/systems/waves.md 2-3: due reinforcements appear before anyone acts and wait one phase.
        void Arrive()
        {
            Fire(t => t.Kind == TriggerKind.Turn && t.Value <= Turn);
            foreach (var d in Stage.Doors)
            {
                if (!fired.Contains(d.Trigger)) continue;
                foreach (var h in d.Hexes.Where(h => Board.At(h) == Terrain.Rock))
                {
                    Board.Open(h);
                    Emit(BattleEvent.Opened(h));
                }
            }
            foreach (var p in pending.Where(p => p.Wave != null ? fired.Contains(p.Wave) : p.Arrive <= Turn).ToList())
            {
                var at = ArrivalHex(new Hex(p.Col, p.Row));
                if (at == null) continue;
                pending.Remove(p);
                var e = Placed(p, at.Value);
                e.JustArrived = true;
                units.Add(e);
                Emit(BattleEvent.Arrived(e.Id, at.Value));
                Say(new Message("log.arrive", e.Name), "k");
            }
        }

        Hex? ArrivalHex(Hex h)
        {
            var near = Board.Neighbors(h);
            foreach (var c in new[] { h }.Concat(near).Concat(near.SelectMany(Board.Neighbors)).Distinct().OrderBy(c => Hex.Distance(h, c)))
                if (Board.Walkable(c) && OccupantAt(c) == Occupant.Empty) return c;
            return null;
        }

        void EnemyPhase()
        {
            Phase = Phase.Enemy;
            Say(new Message("log.enemyTurn", Turn), "t");
            Emit(BattleEvent.Banner(BannerKind.EnemyTurn, new Message("banner.enemyTurn", Turn)));
            Arrive();
            foreach (var c in corpses.ToList()) Rise(c);

            var v = Vampire;
            var full = v != null && EatTarget.HasValue;
            if (full) Say(new Message("log.fullMoon"), "k");
            if (v != null && v.Asleep && (Moon >= Rules.MoonWake || units.All(u => u == v || u.Side != Side.Enemy)))
            {
                v.Asleep = false;
                v.JustWoke = true;
                Emit(BattleEvent.Woke(v.Id));
                Say(new Message("log.woke", v.Name), "k");
                Emit(BattleEvent.Banner(BannerKind.Coffin, new Message("banner.coffin")));
            }
            if (full)
            {
                FullMoonAct(v);
                if (CheckEnd()) return;
            }

            foreach (var kind in ActingOrder)
            {
                foreach (var e in units.Where(x => x.Role == kind).ToList())
                {
                    if (!units.Contains(e) || !CanAct(e)) continue;
                    if (kind == Role.Vampire && full) continue;
                    MeleeAct(e);
                    if (CheckEnd()) return;
                }
            }

            foreach (var u in units)
            {
                if (u.Side == Side.Enemy) { u.JustRisen = false; u.JustWoke = false; u.JustArrived = false; u.Pinned = false; u.Branded = false; }
                else { u.Moved = false; u.Acted = false; u.MovedDist = 0; u.ActedAgain = false; u.Swapped = false; }
            }
            if (CheckEnd(dawn: true)) return;
            Turn++;
            Phase = Phase.Player;
            Say(new Message("log.playerTurn", Turn), "t");
            Emit(BattleEvent.Banner(BannerKind.PlayerTurn, new Message("banner.playerTurn", Turn)));
            OpenReinforcements();
        }

        void Rise(Corpse c)
        {
            corpses.Remove(c);
            var spawn = new Unit
            {
                Id = nextId++, Role = Role.Spawn, Type = c.Type, Name = new Message("name.spawn", c.Name), Glyph = c.Glyph,
                Pos = c.Pos, Hp = c.MaxHp, MaxHp = c.MaxHp, Atk = c.Atk, Def = 0, Mov = c.Mov, Rng = 1,
                JustRisen = true, Origin = c.Name,
            };
            units.Add(spawn);
            Emit(BattleEvent.Rose(spawn.Id, c.Id, spawn.Pos));
            Stats.Risen++;
            Say(new Message("log.rose", c.Name), "s");
        }

        // docs/systems/full-moon.md 4: at full moon the vampire marks an ally in place of its attack; lit and warded ones last.
        bool MarkPrey(Unit e)
        {
            if (e.Role != Role.Vampire || EatTarget.HasValue || Moon < Rules.MoonMax) return false;
            var t = Prey(e.Pos);
            if (t == null) return false;
            EatTarget = t.Id;
            Emit(BattleEvent.PreyMarked(t.Id, e.Id));
            Say(new Message("log.moonTarget", e.Name, t.Name), "k");
            return true;
        }

        Unit Prey(Hex from) => Targets.OrderBy(u => Board.Lit(u.Pos) || u.Has(Ability.Ward))
            .ThenBy(u => Hex.Distance(from, u.Pos) * 100 - (u.Has(Ability.Offering) ? 99 : Pop(u))).FirstOrDefault();

        // docs/ui/battle-hud.md 3-7 11: who the vampire would mark next enemy phase, on this board with it moving alone.
        public Unit Watched()
        {
            var v = Vampire;
            if (v == null || v.Asleep || EatTarget.HasValue || Moon < Rules.MoonMax - 1 || !Targets.Any()) return null;
            var at = WaitingForAlert(v) ? v.Pos : Destination(v);
            if (at != v.Pos && TrapOnPath(v, at) != null) return null;
            return Prey(at);
        }

        void FullMoonAct(Unit v)
        {
            var t = Find(EatTarget.Value);
            Emit(BattleEvent.Banner(BannerKind.FullMoon, new Message("banner.fullMoon")));
            if (t == null)
            {
                Say(new Message("log.drainFailed", v.Name), "h");
                Emit(BattleEvent.Popup(v.Id, PopupKind.DrainFailed, new Message("popup.drainFailed")));
            }
            else
            {
                Say(new Message("log.drained", v.Name, t.Name), "k");
                Emit(BattleEvent.Popup(t.Id, PopupKind.Drain, new Message("popup.drain")));
                Emit(BattleEvent.Hit(t.Id, v.Id));
                Stats.Drained++;
                Kill(t, v, DeathCause.Drain);
                if (v.Branded) Say(new Message("log.brandedFeed", v.Name), "h");
                else
                {
                    v.Hp += v.Heal;
                    v.MaxHp = Math.Max(v.MaxHp, v.Hp);
                    Emit(BattleEvent.HpChanged(v.Id, v.Hp));
                    Emit(BattleEvent.Popup(v.Id, PopupKind.Feed, new Message("popup.heal", v.Heal)));
                }
                Spite(t, v);
            }
            Moon = 0;
            EatTarget = null;
            Say(new Message("log.moonSet"), "sys");
        }

        double TargetScore(Unit att, Unit t)
        {
            var d = Damage(att, t);
            return (d >= t.Hp ? 100 : 0) + Pop(t) * 3 - t.Hp * 0.5 + d;
        }

        // docs/systems/goals.md 4-3: the escort is a target like any ally, worth no population.
        IEnumerable<Unit> Targets => units.Where(u => u.Side == Side.Ally);

        static int Pop(Unit u) => u.Role == Role.Ally ? GameData.Type(u.Type).Pop : 0;

        Unit PickTarget(Unit att, List<Unit> list)
        {
            // docs/content/units.md 3-3 도발: an enemy that can reach a taunting unit strikes it and nothing else.
            foreach (var t in list)
                if (t.Has(Ability.Taunt)) { list = list.FindAll(x => x.Has(Ability.Taunt)); break; }
            var best = list[0];
            if (list.Count == 1) return best;
            var top = TargetScore(att, best);
            for (var i = 1; i < list.Count; i++)
            {
                var s = TargetScore(att, list[i]);
                if (s > top) (best, top) = (list[i], s);
            }
            return best;
        }

        void HitBest(Unit e, List<Unit> adj)
        {
            var t = PickTarget(e, adj);
            ApplyHit(e, t, quiet ? default : Why(e, adj, t));
        }

        // docs/systems/ai.md 6: why t was picked, for the log line only. It never feeds back into PickTarget.
        Message Why(Unit att, List<Unit> list, Unit t)
        {
            if (list.Count < 2) return default;
            var wall = list.Where(x => x.Has(Ability.Taunt)).ToList();
            if (wall.Count > 0 && wall.Count < list.Count) return new Message("tag.taunt");
            var others = list.Where(x => x != t).ToList();
            if (Damage(att, t) >= t.Hp) return new Message("tag.lethal");
            if (others.All(x => Pop(x) < Pop(t))) return new Message("tag.highValue");
            if (others.All(x => x.Hp > t.Hp)) return new Message("tag.wounded");
            return default;
        }

        // docs/systems/ai.md 2: allies within range and in line of sight.
        List<Unit> AlliesInReach(Unit e, Hex h, List<Unit> list = null)
        {
            if (list == null) list = new List<Unit>(); else list.Clear();
            foreach (var a in units) if (a.Side == Side.Ally && InRange(e, h, a.Pos)) list.Add(a);
            return list;
        }

        internal static bool CanAct(Unit e) => !e.Asleep && !e.JustWoke && !e.JustArrived;

        bool DetectsAlly(Unit e) { foreach (var a in units) if (a.Side == Side.Ally && Hex.Distance(a.Pos, e.Pos) <= e.Alert) return true; return false; }

        // A group member acting later cannot wake this guard in time for its turn.
        internal bool WaitingForAlert(Unit e)
        {
            if (e.Stance != Stance.Guard || DetectsAlly(e)) return false;
            return e.Group == null || !ActingOrder.SelectMany(kind => units.Where(u => u.Role == kind))
                .TakeWhile(u => u != e).Any(u => u.Stance == Stance.Guard && u.Group == e.Group && CanAct(u) && DetectsAlly(u));
        }

        void MeleeAct(Unit e)
        {
            if (First(Role.Ally) == null && First(Role.Escort) == null) return;
            // docs/systems/triggers.md 2: a guard wakes for good once an ally comes within its alert range.
            if (e.Stance == Stance.Guard)
            {
                if (!DetectsAlly(e)) { MarkPrey(e); return; }
                Wake(e);
            }
            if (e.Pinned) Say(new Message("log.pinned", e.Name), "h");
            var to = Destination(e);
            if (to != e.Pos && (MoveEnemy(e, to) || !units.Contains(e))) return;
            if (MarkPrey(e)) return;
            var adj = AlliesInReach(e, e.Pos);
            if (adj.Count > 0) HitBest(e, adj);
        }

        // docs/systems/ai.md 3: where e walks this phase (its own hex when it stays). Changes nothing, so the gaze preview can share it.
        Hex Destination(Unit e)
        {
            if (e.Pinned || e.Stance == Stance.Hold) return e.Pos;
            var grid = Occupants();
            var reach = Board.Reachable(e.Pos, e.Mov, e.Side, grid);
            // docs/systems/goals.md 4-1: on a defence stage an enemy first takes a defended hex it can reach.
            var spot = Stage.Goal != Goal.Defense ? null : reach.Where(r => Stage.Spots.Contains(r.hex) && UnitAt(r.hex) == null)
                .OrderBy(r => r.steps).Select(r => (Hex?)r.hex).FirstOrDefault();
            if (spot.HasValue) return spot.Value;
            if (AlliesInReach(e, e.Pos).Count > 0) return e.Pos;
            Hex? best = null;
            var bestScore = -1e9;
            var near = new List<Unit>();
            foreach (var (h, steps) in reach)
            {
                if (AlliesInReach(e, h, near).Count == 0) continue;
                var s = TargetScore(e, PickTarget(e, near)) * 10 - steps;
                if (s > bestScore) { bestScore = s; best = h; }
            }
            if (best.HasValue) return best.Value;
            var goals = new List<int>();
            void Aim(int i) { if (i >= 0 && grid[i] == Occupant.Empty && Board.Walkable(Board.HexAt(i))) goals.Add(i); }
            foreach (var a in units)
                if (a.Side == Side.Ally) foreach (var n in Board.Near(Board.Index(a.Pos))) Aim(n);
            if (Stage.Goal == Goal.Defense) foreach (var h in Stage.Spots) Aim(Board.Index(h));
            var field = Board.DistGrid(goals, Side.Enemy, grid, reach);
            var bestDist = field[Board.Index(e.Pos)];
            var bestSteps = 0;
            foreach (var (h, steps) in reach)
            {
                var d = field[Board.Index(h)];
                if (d == Board.Far) continue;
                if (d < bestDist || (d == bestDist && steps < bestSteps)) { bestDist = d; bestSteps = steps; best = h; }
            }
            return best ?? e.Pos;
        }

        internal Trap TrapOnPath(Unit e, Hex to) => traps.Count == 0 ? null :
            Board.PathTo(e.Pos, to, e.Side, Occupants()).Where(h => h != e.Pos && UnitAt(h) == null).Select(TrapAt).FirstOrDefault(t => t != null);

        // True when a trap on the way stopped it (it then does not attack this phase).
        bool MoveEnemy(Unit e, Hex to)
        {
            var trap = TrapOnPath(e, to);
            Walk(e, trap != null ? trap.Pos : to);
            if (trap != null) Spring(trap, e);
            // docs/content/units.md 3-3 창벽: pike walls do not stack.
            var pike = Allies.FirstOrDefault(a => a.Has(Ability.Pike) && Hex.Distance(a.Pos, e.Pos) == 1);
            if (pike != null && units.Contains(e))
            {
                Hurt(e, 1, null);
                Say(new Message("log.pike", pike.Name, e.Name), "h");
                if (e.Hp <= 0) Kill(e, pike, DeathCause.Blow);
            }
            return trap != null;
        }
    }
}
