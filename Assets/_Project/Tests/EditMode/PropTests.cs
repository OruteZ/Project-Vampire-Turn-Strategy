using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/systems/props.md
    public class PropTests : RuleTest
    {
        static Stage Field(string[] map, params Placement[] enemies) =>
            new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), map, enemies, new Placement[0]);

        static Placement Held(string kind, int col, int row) => new Placement(kind, col, row, stance: Stance.Hold);

        static Battle Started(string[] map, Placement[] enemies, params (string kind, int col, int row)[] allies)
        {
            var b = new Battle(Field(map, enemies));
            foreach (var (kind, col, row) in allies) Assert.IsTrue(b.Place(kind, new Hex(col, row)).Ok, kind);
            Assert.IsTrue(b.Start().Ok);
            return b;
        }

        [Test]
        public void KegPreviewIncludesTheWholeChainWithoutDetonatingIt()
        {
            var b = Started(new[] { "d......", ".PP....", "......." }, new[] { Held("vampire", 6, 0) }, ("archer", 0, 0));
            var s = new BattleSession(b);
            var left = new Hex(1, 1);
            var right = new Hex(2, 1);
            var expected = b.Board.Neighbors(left).Union(b.Board.Neighbors(right));
            CollectionAssert.AreEquivalent(expected, s.PropRange(left));
            CollectionAssert.AreEquivalent(expected, s.PropRange(right));
            Assert.AreEqual(Terrain.Keg, b.Board.At(right));
            Assert.IsTrue(b.Use(b.Allies.Single().Id, left).Ok);
            CollectionAssert.IsEmpty(s.PropRange(right));
        }

        [Test]
        public void BoulderPreviewFollowsThePushUntilABlockerAndLightUsesItsOwnRadius()
        {
            var b = Started(new[] { "dO..B..", "...#...", "......." }, new[] { Held("vampire", 6, 0) }, ("pspear", 0, 0));
            var s = new BattleSession(b);
            s.Click(new Hex(0, 0));
            CollectionAssert.AreEqual(new[] { new Hex(2, 1) }, s.PropRange(new Hex(1, 0)));
            var brazier = new Hex(4, 0);
            CollectionAssert.AreEquivalent(b.Board.Neighbors(brazier).Where(b.Board.Walkable).Append(brazier), s.PropRange(brazier));
            var lamp = new Hex(4, 2);
            b.Board.SetLamp(lamp, 2);
            CollectionAssert.AreEquivalent(b.Board.Cells.Where(h => b.Board.Walkable(h) && Hex.Distance(h, lamp) <= 2), s.PropRange(lamp));
            CollectionAssert.IsEmpty(s.PropRange(null));
        }

        [Test]
        public void AGuardOnATowerCannotRevealItsRangeThroughThePropPreview()
        {
            var b = Started(new[] { "dW..W..", "......." },
                new[] { Held("vampire", 6, 0), Held("skeletonArcher", 4, 0) }, ("archer", 0, 0));
            var s = new BattleSession(b);
            s.Click(new Hex(0, 0));
            CollectionAssert.IsEmpty(s.PropRange(new Hex(4, 0)));
            var tower = new Hex(1, 0);
            var archer = b.Allies.Single();
            CollectionAssert.AreEquivalent(b.Board.Cells.Where(h => h != tower && b.InRange(archer, tower, h)), s.PropRange(tower));
        }

        [Test]
        public void ATowerAddsOneToARangedUnitOnly()
        {
            var b = Started(new[] { "dW.....", "d......" }, new[] { Held("vampire", 6, 1) }, ("archer", 0, 0), ("sword", 0, 1));
            Unit archer = b.UnitAt(new Hex(0, 0)), sword = b.UnitAt(new Hex(0, 1));
            Assert.AreEqual(archer.Rng, b.Range(archer, archer.Pos));
            Assert.AreEqual(archer.Rng + Battle.TowerReach, b.Range(archer, new Hex(1, 0)));
            Assert.AreEqual(sword.Rng, b.Range(sword, new Hex(1, 0)));
        }

        [Test]
        public void ALitBrazierBecomesATorch()
        {
            var b = Started(new[] { "dB.....", "d......" }, new[] { Held("vampire", 6, 1) }, ("pspear", 0, 0));
            Assert.IsFalse(b.Board.Lit(new Hex(2, 0)));
            Assert.IsTrue(b.Use(b.UnitAt(new Hex(0, 0)).Id, new Hex(1, 0)).Ok);
            Assert.AreEqual(Terrain.Torch, b.Board.At(new Hex(1, 0)));
            Assert.IsTrue(b.Board.Lit(new Hex(2, 0)));
            Assert.IsTrue(b.UnitAt(new Hex(0, 0)).Acted);

            var held = Started(new[] { "dB.....", "d......" }, new[] { Held("vampire", 6, 1), Held("skeleton", 1, 0) }, ("pspear", 0, 0));
            Assert.IsFalse(held.Use(held.UnitAt(new Hex(0, 0)).Id, new Hex(1, 0)).Ok, "a foe stands on it");
        }

        [Test]
        public void APushedBoulderRollsAwayThroughEveryoneAndLeavesOpenGround()
        {
            // Pushed from 0,0 the boulder at 1,0 rolls over 2,1, 3,1 and 4,2.
            var foes = new[] { Held("vampire", 6, 0), Held("skeleton", 2, 1), Held("skeletonHeavy", 4, 2) };
            var b = Started(new[] { "dO.....", ".......", "......." }, foes, ("pspear", 0, 0));
            Assert.IsTrue(b.Use(b.UnitAt(new Hex(0, 0)).Id, new Hex(1, 0)).Ok);
            Assert.AreEqual(Terrain.Plain, b.Board.At(new Hex(1, 0)));
            Assert.AreEqual(1, b.MinionsKilled);
            var heavy = b.UnitAt(new Hex(4, 2));
            Assert.AreEqual(heavy.MaxHp - Battle.BoulderDamage, heavy.Hp);
        }

        [Test]
        public void AKegHurtsEveryNeighbourAllyIncluded()
        {
            var foes = new[] { Held("vampire", 6, 2), Held("skeletonHeavy", 3, 1) };
            var b = Started(new[] { "dd.....", "d.P....", "......." }, foes, ("archer", 0, 0), ("pspear", 1, 0));
            Unit archer = b.UnitAt(new Hex(0, 0)), spear = b.UnitAt(new Hex(1, 0));
            Assert.IsTrue(b.Move(spear.Id, new Hex(1, 1)).Ok);
            Assert.IsTrue(b.Use(archer.Id, new Hex(2, 1)).Ok);
            Assert.AreEqual(spear.MaxHp - Battle.KegDamage, spear.Hp);
            Assert.AreEqual(Terrain.Plain, b.Board.At(new Hex(2, 1)));
            Assert.IsTrue(b.Enemies.Any(e => e.Role == Role.Minion && e.Hp == e.MaxHp - Battle.KegDamage));
        }

        [TestCase("pspear", 1)]
        [TestCase("archer", 2)]
        public void AFenceBlocksWalkingUntilAnAllyBreaksIt(string kind, int col)
        {
            var b = Started(new[] { col == 1 ? "d=....." : "d.=....", "#######" }, new[] { Held("vampire", 6, 0) }, (kind, 0, 0));
            var attacker = b.UnitAt(new Hex(0, 0));
            var fence = new Hex(col, 0);
            Assert.IsFalse(b.Reach(attacker).ContainsKey(fence));
            var result = b.Use(attacker.Id, fence);
            Assert.IsTrue(result.Ok);
            var strike = result.Events.Single(e => e.Kind == BattleEventKind.PropUsed);
            Assert.AreEqual(attacker.Id, strike.UnitId);
            Assert.AreEqual(fence, strike.At);
            Assert.AreEqual((int)Terrain.Fence, strike.Value);
            Assert.IsTrue(b.Board.Walkable(fence));
        }

        // docs/ui/battle-hud.md 6-4: using a prop is kept as an order, so a loaded battle replays it (QuickSaveTests.EveryCommandIsReplayable covers the replay table).
        [Test]
        public void UsingAPropIsKeptAsAnOrder()
        {
            var b = Started(new[] { "dB.....", "d......" }, new[] { Held("vampire", 6, 1) }, ("pspear", 0, 0));
            var spear = b.UnitAt(new Hex(0, 0));
            Assert.IsTrue(b.Use(spear.Id, new Hex(1, 0)).Ok);
            Assert.AreEqual("Use " + spear.Id + " 1 0", b.Save().orders.Last());
        }
    }
}
