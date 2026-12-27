using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    // docs/ui/battle-hud.md 3-10: the hover card's rows for one cell.
    public class TileTermsTests
    {
        static Battle Field()
        {
            var map = new[] { "T......", ".......", ".,#_.#.", ".......", ".......", ".......", "ddddddd" };
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 9, 0, 0, Goal.Defense, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), map,
                new[] { new Placement(EnemyType.Vampire, 6, 0), new Placement("skeleton", 5, 1, wave: "gate") }, new Placement[0],
                spots: new[] { new Hex(3, 5) }, hold: 5,
                triggers: new[] { new Trigger("gate", TriggerKind.Reach, 0, new[] { new Hex(4, 4) }) },
                doors: new[] { new Door(new[] { new Hex(5, 2) }, "gate") },
                reinforcements: new[] { new Reinforcement("gate", 2, 0, new[] { new Hex(0, 5) }) });
            var b = new Battle(stage, null, new[] { new Placement("pspear", 1, 6) });
            b.Start();
            return b;
        }

        static string[] Ids(Battle b, int col, int row) => BattleScreen.TileTerms(b, new Hex(col, row)).Select(t => t.Id).ToArray();

        [Test]
        public void CemeteryWallsEndAtTheFence()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s5"));
            CollectionAssert.AreEqual(new[] { "wall" }, Ids(b, 11, 15));
            CollectionAssert.AreEqual(new[] { "wall" }, Ids(b, 15, 11));
            CollectionAssert.IsEmpty(Ids(b, 12, 15));
            CollectionAssert.IsEmpty(Ids(b, 15, 12));
            CollectionAssert.IsEmpty(Ids(b, 17, 19));
        }

        [Test]
        public void SceneryIsOffBoardAndCannotBeShotAcross()
        {
            var board = new Board(new[] { ".", "X", "." });
            var a = new Hex(0, 0);
            var outside = new Hex(0, 1);
            var b = new Hex(0, 2);
            Assert.AreEqual(Terrain.Outside, board.At(outside));
            Assert.IsFalse(board.InBounds(outside));
            Assert.IsFalse(board.Walkable(outside));
            CollectionAssert.AreEqual(new[] { a, b }, board.Cells);
            CollectionAssert.IsEmpty(board.Neighbors(a));
            Assert.IsFalse(board.Sees(a, b));
        }

        [Test]
        public void PropCardsShowTheCurrentEffectAndDisappearAfterUse()
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 9, 0, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0),
                new[] { "dO.....", ".......", "d.P....", "d=....." }, new[] { new Placement(EnemyType.Vampire, 6, 0) }, new Placement[0]);
            var b = new Battle(stage);
            var rock = new Hex(1, 0);
            var barrel = new Hex(2, 2);
            var fence = new Hex(1, 3);
            var barrier = BattleScreen.TileTerms(b, fence).Single();
            Assert.AreEqual("fence", barrier.Id);
            Assert.AreEqual("방책", barrier.Name);
            StringAssert.Contains("6/6", barrier.Desc);
            var push = BattleScreen.TileTerms(b, rock).Single();
            Assert.AreEqual("boulder", push.Id);
            StringAssert.Contains(Battle.BoulderRoll.ToString(), push.Desc);
            StringAssert.Contains(Battle.BoulderDamage.ToString(), push.Desc);
            Assert.IsTrue(b.Place("pspear", new Hex(0, 0)).Ok);
            Assert.IsTrue(b.Place("archer", new Hex(0, 2)).Ok);
            Assert.IsTrue(b.Place("pspear", new Hex(0, 3)).Ok);
            Assert.IsTrue(b.Start().Ok);
            var burst = BattleScreen.TileTerms(b, barrel).Single();
            Assert.AreEqual("keg", burst.Id);
            StringAssert.Contains(Battle.KegDamage.ToString(), burst.Desc);

            var session = new BattleSession(b);
            session.Click(new Hex(0, 0));
            Assert.IsTrue(session.Order(rock).Ok);
            CollectionAssert.IsEmpty(BattleScreen.TileTerms(b, rock));
            session.Click(new Hex(0, 2));
            Assert.IsTrue(session.Order(barrel).Ok);
            CollectionAssert.IsEmpty(BattleScreen.TileTerms(b, barrel));
            CollectionAssert.AreEqual(new[] { "fence" }, Ids(b, 1, 3));
            session.Click(new Hex(0, 3));
            Assert.IsTrue(session.Order(fence).Ok);
            StringAssert.Contains("3/6", BattleScreen.TileTerms(b, fence).Single().Desc);
        }

        [Test]
        public void EachSpecialCellExplainsItself()
        {
            var b = Field();
            CollectionAssert.AreEqual(new[] { "light" }, Ids(b, 0, 0), "torch");
            CollectionAssert.AreEqual(new[] { "rough" }, Ids(b, 1, 2));
            CollectionAssert.AreEqual(new[] { "wall" }, Ids(b, 2, 2));
            CollectionAssert.AreEqual(new[] { "gap" }, Ids(b, 3, 2));
            CollectionAssert.AreEqual(new[] { "door" }, Ids(b, 5, 2), "a closed door is not also listed as a wall");
            CollectionAssert.AreEqual(new[] { "trigger" }, Ids(b, 4, 4));
            CollectionAssert.AreEqual(new[] { "hold" }, Ids(b, 3, 5));
            CollectionAssert.IsEmpty(Ids(b, 3, 3), "plain ground");
            CollectionAssert.IsEmpty(Ids(b, 1, 6), "deploy zone");
            CollectionAssert.IsEmpty(Ids(b, 20, 20), "off the board");

            var trigger = BattleScreen.TileTerms(b, new Hex(4, 4)).Single();
            StringAssert.Contains("2", trigger.Desc, "the ally reinforcement's population");
            StringAssert.Contains("1", trigger.Desc, "one enemy behind the door");
            Assert.IsTrue(BattleScreen.TileTerms(b, new Hex(3, 5)).Single().Desc.Contains("5"), "turns to hold");
        }
    }
}
