using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/systems/turn.md 3, docs/ui/battle-hud.md 3-11 (#211).
    public class GroupMoveTests
    {
        static BattleSession Field(string[] map, Placement[] foes, params Placement[] allies)
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), map, new[] { new Placement(EnemyType.Vampire, 8, 0) }.Concat(foes).ToArray(), new Placement[0]);
            var b = new Battle(stage, null, allies);
            Assert.IsTrue(b.Start().Ok);
            return new BattleSession(b);
        }

        static readonly string[] Open = Enumerable.Repeat(".........", 10).ToArray();
        static readonly Placement[] NoFoes = new Placement[0];

        static Placement[] Knights(params (int c, int r)[] at) => at.Select(p => new Placement("knight", p.c, p.r)).ToArray();
        static int[] All(BattleSession s) => s.Battle.Allies.Select(u => u.Id).ToArray();
        static Hex[] Where(BattleSession s) => s.Battle.Allies.Select(u => u.Pos).ToArray();

        [Test]
        public void EachWalksItsOwnMoveAndNobodySharesAHex()
        {
            var s = Field(Open, NoFoes, new Placement("scout", 3, 8), new Placement("knight", 5, 8), new Placement("pspear", 4, 9));
            var left = s.Battle.Allies.ToDictionary(u => u, u => u.MovLeft);
            Assert.Greater(left.Values.Distinct().Count(), 1);
            s.Gather(All(s));
            Assert.IsTrue(s.Order(new Hex(4, 1)).Ok);
            foreach (var u in left.Keys) Assert.AreEqual(left[u], u.MovedDist, u.Kind);
            Assert.AreEqual(3, Where(s).Distinct().Count());
            CollectionAssert.IsEmpty(s.Group, "let go after the walk");
        }

        [Test]
        public void TheFirstThereTakesTheHexAndTheRestStandAroundIt()
        {
            var s = Field(Open, NoFoes, Knights((4, 5), (3, 6), (5, 6)));
            var goal = new Hex(4, 4);
            s.Gather(All(s));
            Assert.IsTrue(s.Order(goal).Ok);
            CollectionAssert.AreEquivalent(new[] { 0, 1, 1 }, Where(s).Select(h => Hex.Distance(h, goal)));
        }

        [Test]
        public void PickingTogether()
        {
            var s = Field(Open, NoFoes, Knights((2, 8), (4, 8), (6, 8)));
            var ids = All(s);
            s.Gather(ids.Take(1));
            Assert.AreEqual(ids[0], s.Selected, "one alone is an ordinary pick");
            CollectionAssert.IsEmpty(s.Group);
            s.Gather(ids);
            Assert.IsNull(s.Selected);
            Assert.AreEqual("hint.group", s.Hint.Key);
            CollectionAssert.AreEquivalent(Where(s), s.Overlay().Where(m => m.Mark == Mark.Sel).Select(m => m.Hex));
            Assert.IsFalse(s.Overlay().Any(m => m.Mark is Mark.Move or Mark.Atk));
            s.Click(s.Battle.Find(ids[1]).Pos);
            Assert.AreEqual(ids[1], s.Selected);
            CollectionAssert.IsEmpty(s.Group, "a click picks just that one");
            s.Gather(ids);
            s.Escape();
            CollectionAssert.IsEmpty(s.Group, "Esc");
            s.Gather(ids);
            s.Click(new Hex(0, 0));
            CollectionAssert.IsEmpty(s.Group, "an empty hex");
            while (s.Battle.Find(ids[0]).MovLeft > 0) Assert.IsTrue(s.Battle.Move(ids[0], s.Battle.Reach(s.Battle.Find(ids[0])).Keys.First(h => h != s.Battle.Find(ids[0]).Pos)).Ok);
            s.Gather(ids);
            CollectionAssert.AreEqual(ids.Skip(1), s.Group, "one that is done moving stays out");
            s.EndTurn();
            CollectionAssert.IsEmpty(s.Group, "end of turn");
        }

        [Test]
        public void WhatTheGroupWillNotDo()
        {
            var walled = Open.ToArray();
            walled[0] = "..#......";
            walled[1] = "###......";
            var s = Field(walled, new[] { new Placement("skeleton", 7, 2) }, Knights((3, 8), (5, 8)));
            var before = Where(s);
            s.Gather(All(s));
            Assert.AreEqual("hint.groupMoveOnly", s.Order(new Hex(7, 2)).Reason.Key);
            Assert.IsTrue(s.Order(new Hex(0, 1)).Ok, "a wall is no order at all");
            Assert.AreEqual("hint.group", s.Hint.Key);
            Assert.AreEqual("reason.groupStuck", s.Order(new Hex(0, 0)).Reason.Key, "walled off");
            CollectionAssert.AreEqual(before, Where(s));
            Assert.AreEqual(2, s.Group.Count, "still picked");
        }

        [Test]
        public void TheWholeGroupWalksAtOnceEvenIntoHexesItLeaves()
        {
            var s = Field(Open, NoFoes, Knights((4, 6), (4, 7), (4, 8)));
            s.Gather(All(s));
            var events = s.Order(new Hex(4, 1)).Events;
            Assert.AreEqual(3, events.Count(e => e.Kind == BattleEventKind.Walk));
            Assert.AreEqual(3, BattleEvent.WalkRun(events, 0));
        }

        [Test]
        public void NobodyStopsWhereAGuardWouldNoticeAndThePreviewSaysWhichGuard()
        {
            var s = Field(Open, new[] { new Placement("skeleton", 4, 2, stance: Stance.Guard, alert: 3) }, Knights((4, 7), (5, 7)));
            var guard = s.Battle.Enemies.Single(e => e.Stance == Stance.Guard);
            s.Gather(All(s));
            var toward = s.GroupPath(new Hex(4, 4));
            CollectionAssert.IsNotEmpty(toward.Alert);
            Assert.IsTrue(toward.Stops.All(x => Hex.Distance(x.To, guard.Pos) > guard.Alert));
            CollectionAssert.IsEmpty(s.GroupPath(new Hex(4, 9)).Alert, "walking away turns nobody aside");
        }

        [Test]
        public void EveryStageMarchesByTheRulesAndExactlyAsPreviewed()
        {
            var marched = 0;
            foreach (var stage in GameData.Stages)
            {
                var b = new Battle(stage);
                if (!b.Start().Ok) continue;
                var s = new BattleSession(b);
                var goals = b.Board.Cells.Where(h => b.Board.Walkable(h) && b.OccupantAt(h) != Occupant.Enemy).ToList();
                for (var n = 0; n < goals.Count; n += 7)
                {
                    var goal = goals[n];
                    if (b.Phase != Phase.Player || b.OccupantAt(goal) == Occupant.Enemy) break;
                    var movers = b.Units.Where(Battle.CanMarch).ToList();
                    if (movers.Count < 2) { s.EndTurn(); continue; }
                    s.Gather(movers.Select(u => u.Id));
                    var field = b.Board.DistField(new[] { goal }, Side.Ally, b.OccupantAt);
                    int Left(Hex h) => field.TryGetValue(h, out var d) ? d : int.MaxValue;
                    var was = movers.ToDictionary(u => u, u => (u.Pos, u.MovedDist, u.MovLeft, Left: Left(u.Pos)));
                    var watched = b.Enemies.SelectMany(e => s.EnemyRange(e.Pos)?.Alert ?? new List<Hex>()).ToHashSet();
                    var stops = s.GroupPath(goal).Stops;
                    var orders = b.Orders.Count;
                    var at = $"{stage.Id} to {goal}, turn {b.Turn}";
                    Assert.AreEqual(stops.Count > 0, s.Order(goal).Ok, at);
                    if (stops.Count == 0) { s.EndTurn(); continue; }
                    marched++;
                    Assert.AreEqual(orders + stops.Count, b.Orders.Count, at);
                    foreach (var u in movers)
                    {
                        var to = stops.Where(x => x.Unit == u).Select(x => x.To).DefaultIfEmpty(was[u].Pos).Single();
                        Assert.AreEqual(to, u.Pos, at + ": " + u.Kind);
                        Assert.LessOrEqual(u.MovedDist - was[u].MovedDist, was[u].MovLeft, at);
                        if (to == was[u].Pos) continue;
                        Assert.IsFalse(watched.Contains(to), at + " woke a guard");
                        Assert.Less(Left(to), was[u].Left, at + ": walked away from it");
                    }
                    Assert.AreEqual(b.Units.Count, b.Units.Select(u => u.Pos).Distinct().Count(), at + ": shared hex");
                }
            }
            Assert.Greater(marched, 60);
        }
    }
}
