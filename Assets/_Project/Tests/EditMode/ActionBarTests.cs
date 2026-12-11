using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;
using VampireSpawn.Game;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    // docs/ui/battle-hud.md 3-4: the action bar slots and their keys.
    public class ActionBarTests
    {
        static readonly string[] Open = Enumerable.Repeat(".......", 7).ToArray();

        static BattleSession Field(params Placement[] more)
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), Open, new[] { new Placement(EnemyType.Vampire, 6, 6) }, new Placement[0]);
            var b = new Battle(stage, null, new[] { new Placement("doctor", 1, 1), new Placement("hunter", 3, 1), new Placement("gravedigger", 5, 1) }.Concat(more).ToArray());
            b.Start();
            return new BattleSession(b);
        }

        [Test]
        public void SlotsFollowTheUnitAndItsState()
        {
            var s = Field();
            var a = new BattleActions();
            Assert.IsEmpty(BattleScreen.Slots(s, a), "nothing selected, no bar");

            s.Click(new Hex(1, 1));
            var doc = BattleScreen.Slots(s, a);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, doc.Select(x => x.Key), "the second cell is strike-ally mode; enemies are struck by a right click (#180)");
            Assert.IsTrue(doc[0].Ready, "can still move");
            Assert.IsTrue(doc[0].On, "a new pick starts in move mode");
            Assert.IsFalse(doc[1].Ready, "no ally in range");
            Assert.AreEqual(Loc.T("hud.mend"), doc[3].Label);

            s.Toggle(SelectMode.Mend);
            Assert.IsTrue(BattleScreen.Slots(s, a)[3].On);
            s.ClearMode();
            Assert.AreEqual(SelectMode.Move, s.Mode);

            var to = s.Battle.Reach(s.SelectedUnit).OrderByDescending(r => r.Value).Select(r => r.Key).First(h => s.Battle.UnitAt(h) == null);
            s.Order(to);
            Assert.IsFalse(BattleScreen.Slots(s, a)[0].Ready, "moved already");

            s.Click(new Hex(3, 1));
            var hunter = BattleScreen.Slots(s, a);
            Assert.IsFalse(hunter.Any(x => x.Key == 4));
            Assert.IsFalse(hunter.Any(x => x.Key == 0), "skills that work by themselves are not action cells (#153)");
            CollectionAssert.Contains(BattleScreen.Passives(s.SelectedUnit), BattleScreen.SkillName(Ability.Splash), "splash shows in the unit block");

            s.Click(new Hex(5, 1));
            var digger = BattleScreen.Slots(s, a).First(x => x.Key == 4);
            Assert.AreEqual(BattleScreen.SkillName(Ability.Bury), digger.Label);
            Assert.IsFalse(digger.Ready, "no corpse next to it");
        }

        [Test]
        public void TrapSlotCountsTheScoutsTrapsLeft()
        {
            var s = Field(new Placement("scout", 1, 3));
            var a = new BattleActions();
            s.Click(new Hex(1, 3));
            var scout = s.SelectedUnit;
            Assert.AreEqual("3/3", BattleScreen.Slots(s, a).First(x => x.Key == 4).Count);
            Assert.IsTrue(s.Battle.SetTrap(scout.Id, new Hex(1, 4)).Ok);
            s.Battle.EndTurn();
            s.Click(new Hex(1, 3));
            var trap = BattleScreen.Slots(s, a).First(x => x.Key == 4);
            Assert.AreEqual("2/3", trap.Count);
            Assert.IsTrue(trap.Ready);
        }

        [Test]
        public void LeftPicksRightActsAndOnlyStrikeAllyModeHitsAllies()
        {
            var s = Field(new Placement("knight", 1, 2));
            var knight = s.Battle.UnitAt(new Hex(1, 2));
            var doctor = s.Battle.UnitAt(new Hex(1, 1));
            Assume.That(Hex.Distance(knight.Pos, doctor.Pos), Is.EqualTo(1));
            s.Click(knight.Pos);
            Assert.AreEqual(knight.Id, s.Selected);

            s.Toggle(SelectMode.StrikeAlly);
            s.Click(doctor.Pos);
            Assert.AreEqual(doctor.Id, s.Selected, "a left click hands over, even in strike-ally mode");
            Assert.AreEqual(SelectMode.Move, s.Mode, "a new pick starts in move mode");

            s.Click(knight.Pos);
            var (k0, d0) = (knight.Pos, doctor.Pos);
            s.Order(d0);
            Assert.AreEqual((d0, k0), (knight.Pos, doctor.Pos), "in move mode a right click on a fresh neighbour swaps");

            s.Order(s.Battle.Vampire.Pos);
            Assert.AreEqual("reason.cannotAttack", s.Flash.Key, "an enemy out of reach says why");
            Assert.IsFalse(knight.Acted);

            s.Toggle(SelectMode.StrikeAlly);
            CollectionAssert.Contains(s.Overlay(), new MarkedHex(Mark.Exec, doctor.Pos));
            var hp = doctor.Hp;
            s.Order(doctor.Pos);
            Assert.IsTrue(knight.Acted, "strike-ally mode strikes an ally");
            Assert.Less(doctor.Hp, hp);
            Assert.AreEqual(SelectMode.Move, s.Mode, "back to move mode after a blow");
        }

        [Test]
        public void RightClickOnAnEnemyStrikesInMoveMode()
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0),
                new Boss(30, 1, 0, 0, 0), Open, new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 4) }, new Placement[0]);
            var b = new Battle(stage, null, new[] { new Placement("knight", 3, 5) });
            b.Start();
            var s = new BattleSession(b);
            var knight = b.UnitAt(new Hex(3, 5));
            var skeleton = b.UnitAt(new Hex(3, 4));
            s.Click(knight.Pos);
            var hp = skeleton.Hp;
            s.Order(skeleton.Pos);
            Assert.IsTrue(knight.Acted, "no mode to switch on first (#180)");
            Assert.Less(skeleton.Hp, hp);
        }

        [Test]
        public void MeleeWalksUpAndStrikesRangedDoesNot()
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0),
                new Boss(30, 1, 0, 0, 0), Open, new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 2) }, new Placement[0]);
            var b = new Battle(stage, null, new[] { new Placement("knight", 3, 5), new Placement("archer", 0, 6) });
            b.Start();
            var s = new BattleSession(b);
            var knight = b.UnitAt(new Hex(3, 5));
            var archer = b.UnitAt(new Hex(0, 6));
            var skeleton = b.UnitAt(new Hex(3, 2));

            s.Click(knight.Pos);
            Assume.That(b.InRange(knight, knight.Pos, skeleton.Pos), Is.False);
            CollectionAssert.Contains(s.Overlay(), new MarkedHex(Mark.Atk, skeleton.Pos), "a foe it can walk up to is marked");
            var path = s.MovePath(skeleton.Pos);
            Assert.AreEqual(knight.Pos, path[0]);
            Assert.AreEqual(1, Hex.Distance(path.Last(), skeleton.Pos), "hovering the foe shows the walk to the hex it strikes from");
            var hp = skeleton.Hp;
            s.Order(skeleton.Pos);
            Assert.AreEqual(path.Last(), knight.Pos, "walks there");
            Assert.IsTrue(knight.Acted, "and strikes in the same click");
            Assert.Less(skeleton.Hp, hp);

            s.Click(archer.Pos);
            var at = archer.Pos;
            s.Order(skeleton.Pos);
            Assert.AreEqual(at, archer.Pos, "a ranged ally never steps in by itself");
            Assert.AreEqual("reason.cannotAttack", s.Flash.Key);
        }
    }
}
