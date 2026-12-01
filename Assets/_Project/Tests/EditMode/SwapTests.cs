using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/systems/turn.md 1 (#121).
    public class SwapTests
    {
        static readonly string[] Open = Enumerable.Repeat(".......", 7).ToArray();

        static Battle Start(params Placement[] allies)
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), Open, new[] { new Placement(EnemyType.Vampire, 6, 0) }, new Placement[0]);
            var b = new Battle(stage, null, allies);
            b.Start();
            return b;
        }

        [Test]
        public void NeighboursTradeHexesAndEachSpendsOneStep()
        {
            var b = Start(new Placement("pspear", 3, 3), new Placement("knight", 3, 4));
            var spear = b.UnitAt(new Hex(3, 3));
            var knight = b.UnitAt(new Hex(3, 4));
            Assert.IsTrue(b.Swap(spear.Id, knight.Id).Ok);
            Assert.AreEqual(new Hex(3, 4), spear.Pos);
            Assert.AreEqual(new Hex(3, 3), knight.Pos);
            Assert.IsFalse(spear.Moved, "move 2: one step left");
            Assert.IsTrue(b.Reach(spear).Keys.All(h => Hex.Distance(h, spear.Pos) <= 1));
            Assert.IsFalse(spear.Acted, "can still attack");
            Assert.IsFalse(knight.Moved, "move 3: two steps left");
            Assert.IsTrue(b.Reach(knight).Keys.All(h => Hex.Distance(h, knight.Pos) <= 2));
            Assert.IsFalse(b.CanSwap(knight, spear), "once a turn");
        }

        [Test]
        public void OnlyUnmovedNeighboursSwap()
        {
            var b = Start(new Placement("pspear", 3, 3), new Placement("sword", 3, 5), new Placement("archer", 2, 3));
            var spear = b.UnitAt(new Hex(3, 3));
            Assert.IsFalse(b.CanSwap(spear, b.UnitAt(new Hex(3, 5))), "two hexes apart");
            var archer = b.UnitAt(new Hex(2, 3));
            var to = b.Reach(archer).Keys.First(h => h != archer.Pos && Hex.Distance(h, spear.Pos) == 1);
            Assert.IsTrue(b.Move(archer.Id, to).Ok);
            Assert.IsFalse(b.CanSwap(spear, archer), "the archer has moved");
        }

        [Test]
        public void UndoPutsBothBack()
        {
            var b = Start(new Placement("pspear", 3, 3), new Placement("sword", 3, 4));
            var spear = b.UnitAt(new Hex(3, 3));
            var sword = b.UnitAt(new Hex(3, 4));
            b.Swap(spear.Id, sword.Id);
            Assert.IsTrue(b.UndoMove().Ok);
            Assert.AreEqual(new Hex(3, 3), spear.Pos);
            Assert.AreEqual(new Hex(3, 4), sword.Pos);
            Assert.IsTrue(b.CanSwap(spear, sword), "nothing spent");
        }
    }
}
