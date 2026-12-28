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
            return v != null && !v.Asleep && (marks.Count > 0 || Moon >= Rules.MoonMax);
        }

        // docs/systems/full-moon.md 7, 16: with any mark cut, the vampire acts as usual after the bite.
        public bool MoonActs => marks.Count > 0 && marks.All(id => Find(id) != null);

        // docs/systems/waves.md 8-9: minions a burrow is due to send and has not placed yet; they pile up while it is blocked.
        readonly List<Placement> owed = new List<Placement>();
        // docs/systems/spawn.md 7: allies that fell to the undead and rose this enemy phase; they act last, in this order.
        readonly List<Unit> risen = new List<Unit>();

        // docs/systems/waves.md 10: the enemy phase a burrow's next minion comes on; one it still owes comes on this one.
        public int NextArrival(Placement p) => p.Every <= 0 || Turn <= p.Arrive ? p.Arrive
            : owed.Contains(p) ? Turn : p.Arrive + (Turn - p.Arrive + p.Every - 1) / p.Every * p.Every;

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
            // A burrow stays in pending for the whole battle (waves.md 10).
            owed.AddRange(pending.Where(p => p.Every > 0 && Turn >= p.Arrive && (Turn - p.Arrive) % p.Every == 0
                && !(OnGrave(p) && GraveShut(new Hex(p.Col, p.Row)))));
            foreach (var p in pending.ToList())
            {
                var due = p.Every > 0 ? owed.Count(o => o.Equals(p)) : (p.Wave != null ? fired.Contains(p.Wave) : p.Arrive <= Turn) ? 1 : 0;
                for (; due > 0; due--)
                {
                    var at = ArrivalHex(new Hex(p.Col, p.Row));
                    if (at == null) break;
                    if (p.Every > 0) owed.Remove(p); else pending.Remove(p);
                    var e = Placed(p, at.Value);
                    e.JustArrived = true;
                    units.Add(e);
                    Emit(BattleEvent.Arrived(e.Id, at.Value));
                    Say(new Message("log.arrive", e.Name), "k");
                }
            }
            owed.RemoveAll(OnGrave);
        }

        // docs/systems/boss-gimmicks.md 4-3: a shut grave sends nothing, and what it held back is not owed.
        bool OnGrave(Placement p) => Stage.Boss.Graves.Contains(new Hex(p.Col, p.Row));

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
            risen.Clear();
            Arrive();
            foreach (var c in corpses.ToList()) Rise(c);

            var v = Vampire;
            var full = v != null && marks.Count > 0;
            var fed = MoonActs;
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
                foreach (var e in units.Where(x => x.Role == kind && !risen.Contains(x)).ToList())
                {
                    if (!units.Contains(e) || !CanAct(e)) continue;
                    if (kind == Role.Vampire && fed) continue;
                    MeleeAct(e);
                    if (CheckEnd()) return;
                }
            }
            // A spawn that kills here adds to risen, so a chain runs on within this phase.
            for (var i = 0; i < risen.Count; i++)
            {
                if (!units.Contains(risen[i])) continue;
                MeleeAct(risen[i]);
                if (CheckEnd()) return;
            }

            TurnShield(Vampire);
            foreach (var u in units)
            {
                if (u.Side == Side.Enemy) { u.JustRisen = false; u.JustWoke = false; u.JustArrived = false; u.Reeling = false; u.Danced = false; }
                else { u.Moved = false; u.Acted = false; u.MovedDist = 0; u.ActedAgain = false; u.Swapped = false; u.Rung = false; }
            }
            if (CheckEnd(dawn: true)) return;
            Turn++;
            AllyTurn(new Message("log.playerTurn", Turn));
            OpenReinforcements();
        }

        // docs/systems/spawn.md 7: an ally the undead fell rises where it fell, or lies there until the next enemy phase beside a gravedigger (7-1).
        void RiseNow(Unit dead)
        {
            var body = new Corpse
            {
                Id = dead.Id, Pos = dead.Pos, Name = dead.Name, Type = dead.Type, Glyph = dead.Glyph, MaxHp = dead.MaxHp, Atk = dead.Atk, Def = dead.Def, Mov = dead.Mov,
            };
            if (!Attended(dead.Pos)) { risen.Add(Rise(body)); return; }
            corpses.Add(body);
            Emit(BattleEvent.Laid(body.Id, body.Pos));
            Say(new Message("log.deathbed", dead.Name), "h");
        }

        bool Attended(Hex h) => Allies.Any(a => a.Has(Ability.Deathbed) && Hex.Distance(a.Pos, h) == 1);

        // The view finds the fallen model at the same hex when c.Id is not a corpse it shows.
        Unit Rise(Corpse c)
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
            return spawn;
        }

        // docs/systems/full-moon.md 4: at full moon the vampire marks an ally in place of its attack.
        bool MarkPrey(Unit e)
        {
            if (e.Role != Role.Vampire || marks.Count > 0 || Moon < Rules.MoonMax) return false;
            foreach (var t in Prey(e.Pos))
            {
                marks.Add(t.Id);
                Emit(BattleEvent.PreyMarked(t.Id, e.Id));
                Say(new Message(Stage.Demand > 0 ? "log.moonDemand" : "log.moonTarget", e.Name, t.Name), "k");
            }
            return marks.Count > 0;
        }

        // One ally, or with a demand as many as fill it (docs/systems/full-moon.md 13).
        List<Unit> Prey(Hex from)
        {
            var prey = new List<Unit>();
            var need = Demand;
            foreach (var u in Targets.Where(u => Stage.Demand == 0 || u.Role != Role.Escort)
                .OrderBy(u => Hex.Distance(from, u.Pos) * 100 - (u.Has(Ability.Offering) ? 99 : Pop(u))))
            {
                prey.Add(u);
                need -= Pop(u);
                if (need <= 0) break;
            }
            return prey;
        }

        // Good for one state of the battle: it is asked every frame and played out once an order.
        (int orders, List<Unit> prey) seen = (-1, null);

        // docs/ui/battle-hud.md 3-7 11: who the vampire marks if the turn ends now. The whole enemy phase is played on a copy, so it is always what happens.
        public IReadOnlyList<Unit> Watched()
        {
            if (Phase != Phase.Player || marks.Count > 0 || !(Vampire is Unit v) || v.Asleep) return Array.Empty<Unit>();
            if (seen.orders == orders.Count && !quiet) return seen.prey;
            var next = Fork();
            next.EndTurn();
            seen = (orders.Count, next.marks.Select(Find).Where(u => u != null).ToList());
            return seen.prey;
        }

        void FullMoonAct(Unit v)
        {
            var bitten = marks.Select(Find).Where(t => t != null).ToList();
            // Taken before anyone falls: a lamplighter is bitten in its own light (units.md 3-2).
            var lit = bitten.Where(t => Board.Lit(t.Pos)).ToList();
            Emit(BattleEvent.Banner(BannerKind.FullMoon, new Message("banner.fullMoon")));
            if (bitten.Count == 0)
            {
                Say(new Message("log.demandCut", v.Name), "h");
                Emit(BattleEvent.Popup(v.Id, PopupKind.DrainFailed, new Message("popup.drainFailed")));
            }
            else
            {
                foreach (var t in bitten)
                {
                    Say(new Message("log.drained", v.Name, t.Name), "k");
                    Emit(BattleEvent.Popup(t.Id, PopupKind.Drain, new Message("popup.drain")));
                    Emit(BattleEvent.Hit(t.Id, v.Id));
                    Stats.Drained++;
                    Kill(t, v, DeathCause.Drain);
                }
                v.Hp += v.Heal;
                v.MaxHp = Math.Max(v.MaxHp, v.Hp);
                Emit(BattleEvent.HpChanged(v.Id, v.Hp));
                Emit(BattleEvent.Popup(v.Id, PopupKind.Feed, new Message("popup.heal", v.Heal)));
                foreach (var t in bitten.Where(t => t.Role == Role.Ally))
                    if (lit.Contains(t)) Say(new Message("log.diedInLight", t.Name), "h"); else RiseNow(t);
            }
            Moon = 0;
            moons++;
            marks.Clear();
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

        // docs/systems/triggers.md 2: a guard does not see through walls (same line as a shot).
        bool DetectsAlly(Unit e)
        {
            foreach (var a in units) if (a.Side == Side.Ally && Hex.Distance(a.Pos, e.Pos) <= e.Alert && Board.Sees(e.Pos, a.Pos)) return true;
            return false;
        }

        // A group member acting later cannot wake this guard in time for its turn.
        internal bool WaitingForAlert(Unit e)
        {
            if (e.Stance != Stance.Guard || DetectsAlly(e)) return false;
            return e.Group == null || !ActingOrder.SelectMany(kind => units.Where(u => u.Role == kind))
                .TakeWhile(u => u != e).Any(u => u.Stance == Stance.Guard && u.Group == e.Group && CanAct(u) && DetectsAlly(u));
        }

        IEnumerable<Unit> Unwoken(string group) => units.Where(u => u.Stance == Stance.Guard && u.Group == group);

        // docs/systems/triggers.md 2-6: it still has a pack to wake, so it stands and sounds its horn instead of fighting.
        public bool Signals(Unit e) => e.Horn != null && Unwoken(e.Horn).Any(u => u.Horn == null);

        bool Sound(Unit e)
        {
            if (!Signals(e)) { e.Blowing = false; return false; }
            e.Blowing = !e.Blowing;
            Horn(e, e.Blowing ? "Up" : "Blown");
            if (e.Blowing) return true;
            // The called pack's own hornblower stays on guard, or the calls would run on where no one can reach (triggers.md 2-6).
            foreach (var u in Unwoken(e.Horn).Where(u => u.Horn == null).ToList())
            {
                u.Stance = Stance.Charge;
                u.JustWoke = true;
                Emit(BattleEvent.Roused(u.Id));
            }
            return true;
        }

        void Horn(Unit u, string what)
        {
            Emit(BattleEvent.Popup(u.Id, PopupKind.Horn, new Message("popup.horn" + what)));
            Say(new Message("log.horn" + what, u.Name), "k");
        }

        // docs/systems/boss-gimmicks.md 2-3: at the end of the enemy phase the shield turns to the nearest ally.
        void TurnShield(Unit v)
        {
            if (v == null || v.Asleep || Gimmick != Gimmick.Shield || !Targets.Any()) return;
            var near = Targets.OrderBy(u => Hex.Distance(v.Pos, u.Pos)).First().Pos;
            v.Facing = v.Pos.AllNeighbors().OrderByDescending(n => Hex.Dot(v.Pos, n, near)).First();
            Emit(BattleEvent.Faced(v.Id, v.Facing.Value));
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
            if (Sound(e)) return;
            var to = Destination(e);
            if (to != e.Pos && (MoveEnemy(e, to) || !units.Contains(e))) return;
            if (MarkPrey(e)) return;
            var adj = AlliesInReach(e, e.Pos);
            if (adj.Count > 0) HitBest(e, adj);
            else if (e.Stance != Stance.Hold && e.Post == null && Breach(e) is Hex wall) Batter(e, wall);
        }

        // docs/systems/ai.md 3-6: the fence or mound to strike next, null while any other way to an ally is open.
        Hex? Breach(Unit e)
        {
            if (!(ThroughWalls(e.Pos) is int[] field)) return null;
            var best = field[Board.Index(e.Pos)];
            Hex? wall = null;
            foreach (var n in Board.Neighbors(e.Pos))
                if (field[Board.Index(n)] < best) (best, wall) = (field[Board.Index(n)], Board.Breakable(n) ? n : (Hex?)null);
            return wall;
        }

        // Steps from every hex to the allies (and defended hexes) with fences and mounds out of the way, by Board.Index.
        // Null when from has another way there, crowded or not, or none even so.
        int[] ThroughWalls(Hex from)
        {
            if (!Board.Cells.Any(Board.Breakable)) return null;
            // Fellow enemies move on, so they do not count as in the way.
            var grid = (Occupant[])Occupants().Clone();
            for (var i = 0; i < grid.Length; i++) if (grid[i] == Occupant.Enemy) grid[i] = Occupant.Empty;
            int[] Field(Board on)
            {
                var goals = new List<int>();
                void Aim(int i) { if (i >= 0 && grid[i] == Occupant.Empty && on.Walkable(on.HexAt(i))) goals.Add(i); }
                foreach (var a in Targets) foreach (var n in on.Near(on.Index(a.Pos))) Aim(n);
                if (Stage.Goal == Goal.Defense) foreach (var h in Stage.Spots) Aim(on.Index(h));
                return on.DistGrid(goals, Side.Enemy, grid, null);
            }
            if (Field(Board)[Board.Index(from)] != Board.Far) return null;
            var field = Field(Board.Cleared());
            return field[Board.Index(from)] == Board.Far ? null : field;
        }

        // docs/systems/ai.md 3: where e walks this phase (its own hex when it stays). Changes nothing, so the gaze preview can share it.
        Hex Destination(Unit e)
        {
            if (e.Stance == Stance.Hold) return e.Pos;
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
                if (!Keeps(e, h) || AlliesInReach(e, h, near).Count == 0) continue;
                var s = TargetScore(e, PickTarget(e, near)) * 10 - steps;
                if (s > bestScore) { bestScore = s; best = h; }
            }
            if (best.HasValue) return best.Value;
            var goals = new List<int>();
            // One in a last stand closes up behind the friend that holds the way in.
            if (e.Post != null) grid = new Occupant[grid.Length];
            var home = e.Post != null && !(Keeps(e, e.Pos) && Drawn());
            void Aim(int i) { if (i >= 0 && grid[i] == Occupant.Empty && Board.Walkable(Board.HexAt(i))) goals.Add(i); }
            foreach (var a in units)
                if (a.Side == Side.Ally && !home) foreach (var n in Board.Near(Board.Index(a.Pos))) Aim(n);
            if (home) goals.Add(Board.Index(e.Post.Value));
            if (Stage.Goal == Goal.Defense) foreach (var h in Stage.Spots) Aim(Board.Index(h));
            var field = Board.DistGrid(goals, Side.Enemy, grid, reach);
            // The search stops at the nearest hex of reach, so its own hex being Far does not mean there is no way.
            if (e.Post == null && reach.All(r => field[Board.Index(r.hex)] == Board.Far) && (field = ThroughWalls(e.Pos)) == null) return e.Pos;
            var bestDist = field[Board.Index(e.Pos)];
            var bestSteps = 0;
            foreach (var (h, steps) in reach)
            {
                var d = field[Board.Index(h)];
                if (d == Board.Far || !home && !Keeps(e, h)) continue;
                if (d < bestDist || (d == bestDist && steps < bestSteps)) { bestDist = d; bestSteps = steps; best = h; }
            }
            return best ?? e.Pos;
        }

        internal Trap TrapOnPath(Unit e, Hex to) => traps.Count == 0 ? null :
            Board.PathTo(e.Pos, to, e.Side, Occupants()).Where(h => h != e.Pos && UnitAt(h) == null).Select(TrapAt).FirstOrDefault(t => t != null);

        // True when a trap on the way stopped it or it lost a bar (it then does not attack this phase).
        bool MoveEnemy(Unit e, Hex to)
        {
            var trap = TrapOnPath(e, to);
            var bar = e.Bar;
            Walk(e, trap != null ? trap.Pos : to);
            if (trap != null) Spring(trap, e);
            // docs/content/units.md 3-3 창벽: pike walls do not stack.
            var pike = Allies.FirstOrDefault(a => a.Has(Ability.Pike) && Hex.Distance(a.Pos, e.Pos) == 1);
            if (pike != null && units.Contains(e) && e.Bar == bar)
            {
                Hurt(e, 1, null);
                Say(new Message("log.pike", pike.Name, e.Name), "h");
                if (e.Hp <= 0) Kill(e, pike, DeathCause.Blow);
            }
            return trap != null || e.Bar != bar;
        }
    }
}
