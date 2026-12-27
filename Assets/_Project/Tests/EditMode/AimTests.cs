using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/art/ui-style.md 8-6: the aim arrow from a selected ranged ally to the hovered enemy.
    public class AimTests : RuleTest
    {
        static BattleSession Field(string ally, bool wall = false)
        {
            var map = Enumerable.Repeat(".......", 7).ToArray();
            if (wall) map[2] = "...#...";
            var enemies = new[] { new Placement(EnemyType.Vampire, 4, 1), new Placement("skeleton", 3, 3), new Placement("skeleton", 3, 6) };
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), map, enemies, new Placement[0]);
            var b = new Battle(stage, null, new[] { new Placement(ally, 3, 1) });
            b.Start();
            return new BattleSession(b);
        }

        static readonly Hex Shooter = new Hex(3, 1), Near = new Hex(3, 3), Far = new Hex(3, 6), Sleeper = new Hex(4, 1);

        [Test]
        public void ArrowSaysWhyTheShotCannotBeTaken()
        {
            var s = Field("archer");
            Assert.IsNull(s.AimAt(Near), "nothing selected");
            s.Click(Shooter);
            Assume.That(s.SelectedUnit.Rng, Is.InRange(2, 4));
            Assert.AreEqual((Shooter, Near, AimBlock.None, (Hex?)null), s.AimAt(Near), "with no slot on it aims, a right click shoots (#180)");
            s.Toggle(SelectMode.Attack);

            Assert.AreEqual((Shooter, Near, AimBlock.None, (Hex?)null), s.AimAt(Near));
            Assert.AreEqual((Shooter, Far, AimBlock.Range, (Hex?)null), s.AimAt(Far), "out of range");
            Assert.AreEqual((Shooter, Sleeper, AimBlock.Asleep, (Hex?)null), s.AimAt(Sleeper), "asleep, though next to it");
            Assert.IsNull(s.AimAt(new Hex(0, 0)), "empty cell");
            Assert.IsNull(s.AimAt(null));

            var walled = Field("archer", wall: true);
            walled.Click(Shooter);
            walled.Toggle(SelectMode.Attack);
            Assert.AreEqual((Shooter, Near, AimBlock.Wall, (Hex?)new Hex(3, 2)), walled.AimAt(Near), "a wall blocks the line, and it is the one in between");
        }

        [Test]
        public void RangeOutlineCoversEveryCellInReachWallsIncluded()
        {
            var s = Field("archer", wall: true);
            CollectionAssert.IsEmpty(s.RangeCells(), "nothing selected");
            s.Click(Shooter);
            var rng = s.SelectedUnit.Rng;
            var cells = s.RangeCells().ToList();
            CollectionAssert.AreEquivalent(s.Battle.Board.Cells.Where(h => Hex.Distance(Shooter, h) <= rng), cells);
            CollectionAssert.Contains(cells, new Hex(3, 2), "the wall is inside the range");
            s.Toggle(SelectMode.Attack);
            CollectionAssert.AreEquivalent(cells, s.RangeCells(), "attack mode too");
            s.Toggle(SelectMode.Mend);
            CollectionAssert.IsEmpty(s.RangeCells(), "other modes");

            var healer = Field("doctor");
            healer.Click(Shooter);
            healer.Toggle(SelectMode.Mend);
            var reach = Battle.MendRange(healer.SelectedUnit);
            CollectionAssert.AreEquivalent(healer.Battle.Board.Cells.Where(h => Hex.Distance(Shooter, h) <= reach), healer.RangeCells(), "how far the healing goes");

            var melee = Field("knight");
            melee.Click(Shooter);
            CollectionAssert.IsEmpty(melee.RangeCells(), "melee units draw no range");
        }

        [Test]
        public void NoArrowForMeleeOrSpentOrOtherModes()
        {
            var melee = Field("knight");
            melee.Click(Shooter);
            melee.Toggle(SelectMode.Attack);
            Assert.IsNull(melee.AimAt(Near), "melee units do not aim");

            var s = Field("archer");
            s.Click(Shooter);
            s.Toggle(SelectMode.Mend);
            Assert.IsNull(s.AimAt(Near), "other modes do not aim");
            s.ClearMode();
            s.Order(Near);
            Assert.IsNull(s.AimAt(Near), "already shot");
        }
    }
}
