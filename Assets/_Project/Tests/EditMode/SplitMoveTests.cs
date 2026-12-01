using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/systems/turn.md 2 (#163).
    public class SplitMoveTests
    {
        static Battle Start(string[] map, params Placement[] allies)
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), map, new[] { new Placement(EnemyType.Vampire, 6, 0) }, new Placement[0]);
            var b = new Battle(stage, null, allies);
            b.Start();
            return b;
        }

        static readonly string[] Open = Enumerable.Repeat(".......", 7).ToArray();

        [Test]
        public void AMoveOfThreeIsSpentAsTwoThenOne()
        {
            var b = Start(Open, new Placement("scout", 3, 5));
            var scout = b.Allies.Single();
            Assert.AreEqual(3, scout.Mov, "the scout moves 3");
            Assert.IsTrue(b.Move(scout.Id, new Hex(3, 3)).Ok, "two steps");
            Assert.IsFalse(scout.Moved, "one step left");
            Assert.IsTrue(b.Reach(scout).Keys.All(h => Hex.Distance(h, scout.Pos) <= 1), "only the step that is left");
            Assert.IsTrue(b.Move(scout.Id, new Hex(3, 2)).Ok, "the last step");
            Assert.IsTrue(scout.Moved);
            Assert.IsFalse(scout.Acted, "it can still act");
            Assert.IsFalse(b.Move(scout.Id, new Hex(3, 1)).Ok, "nothing left");
        }

        [Test]
        public void ActingEndsTheMoveEvenWithStepsLeft()
        {
            var b = Start(Open, new Placement("scout", 3, 5), new Placement("pspear", 3, 3));
            var scout = b.Allies.First(u => u.Kind == "scout");
            var spear = b.Allies.First(u => u.Kind == "pspear");
            Assert.IsTrue(b.Move(scout.Id, new Hex(3, 4)).Ok);
            Assert.IsTrue(b.Execute(scout.Id, spear.Id).Ok, "an action");
            Assert.AreEqual(1, scout.MovedDist, "two steps were left");
            Assert.IsFalse(b.Move(scout.Id, new Hex(3, 5)).Ok, "no move after acting");
        }

        [Test]
        public void EachPartIsUndoneOnItsOwn()
        {
            var b = Start(Open, new Placement("scout", 3, 5));
            var scout = b.Allies.Single();
            b.Move(scout.Id, new Hex(3, 4));
            b.Move(scout.Id, new Hex(3, 2));
            Assert.IsTrue(b.UndoMove().Ok);
            Assert.AreEqual(new Hex(3, 4), scout.Pos);
            Assert.AreEqual(1, scout.MovedDist);
            Assert.IsFalse(scout.Moved);
            Assert.IsTrue(b.UndoMove().Ok);
            Assert.AreEqual(new Hex(3, 5), scout.Pos);
            Assert.AreEqual(0, scout.MovedDist);
        }

        [Test]
        public void HoveringAMoveCellShowsTheWayThere()
        {
            var s = new BattleSession(Start(Open, new Placement("scout", 3, 5), new Placement("pspear", 3, 6)));
            Assert.IsNull(s.MovePath(new Hex(3, 3)), "nothing selected");
            s.Click(new Hex(3, 5));
            CollectionAssert.AreEqual(new[] { new Hex(3, 5), new Hex(3, 4), new Hex(3, 3) }, s.MovePath(new Hex(3, 3)));
            Assert.IsNull(s.MovePath(new Hex(3, 6)), "an ally stands there");
            Assert.IsNull(s.MovePath(new Hex(3, 0)), "too far");
            Assert.IsNull(s.MovePath(null));
            s.Click(new Hex(3, 3));
            CollectionAssert.AreEqual(new[] { new Hex(3, 3), new Hex(3, 2) }, s.MovePath(new Hex(3, 2)), "from where it stands now");
            Assert.IsNull(s.MovePath(new Hex(3, 1)), "one step left");
            s.Toggle(SelectMode.Execute);
            Assert.IsNull(s.MovePath(new Hex(3, 2)), "execute mode");
        }

        [Test]
        public void RoughGroundIsFreeOnlyAsTheFirstStepOfTheTurn()
        {
            var map = Open.ToArray();
            map[1] = "...,...";
            var b = Start(map, new Placement("knight", 3, 3), new Placement("pspear", 3, 0));
            var knight = b.Allies.First(u => u.Kind == "knight");
            var spear = b.Allies.First(u => u.Kind == "pspear");
            Assert.IsTrue(b.Reach(spear).ContainsKey(new Hex(3, 1)), "a move of 1 still steps onto rough ground");
            Assert.IsFalse(b.Reach(knight).ContainsKey(new Hex(3, 1)), "1 + 2 is more than a move of 2");
            Assert.IsTrue(b.Move(knight.Id, new Hex(3, 2)).Ok);
            Assert.IsFalse(b.Reach(knight).ContainsKey(new Hex(3, 1)), "splitting the move does not make it free");
        }
    }
}
