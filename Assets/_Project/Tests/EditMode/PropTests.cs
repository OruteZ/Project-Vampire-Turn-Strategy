using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/systems/props.md
    public class PropTests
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
