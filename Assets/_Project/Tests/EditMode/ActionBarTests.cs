using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;
using VampireSpawn.Game;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    // docs/ui/battle-hud.md 3-4: the action bar slots and their keys.
    public class ActionBarTests : RuleTest
    {
        static readonly string[] Open = Enumerable.Repeat(".......", 7).ToArray();

        static BattleSession Field(params Placement[] more)
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), Open, new[] { new Placement(EnemyType.Vampire, 6, 6) }, new Placement[0]);
            var b = new Battle(stage, null, new[] { new Placement("doctor", 1, 1), new Placement("shield", 3, 1), new Placement("gravedigger", 5, 1) }.Concat(more).ToArray());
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
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, doc.Select(x => x.Key), "move, attack, strike ally, wait, then the skill (#180)");
            Assert.IsTrue(doc[0].Ready, "can still move");
            Assert.IsFalse(doc.Any(x => x.On), "a new pick starts with no slot on");
            Assert.IsFalse(doc[1].Ready, "no foe it can reach");
            Assert.IsFalse(doc[2].Ready, "no ally in range");
            Assert.AreEqual(Loc.T("hud.mend"), doc[4].Label);

            s.Toggle(SelectMode.Mend);
            Assert.IsTrue(BattleScreen.Slots(s, a)[4].On);
            s.ClearMode();
            Assert.AreEqual(SelectMode.None, s.Mode);

            var to = s.Battle.Reach(s.SelectedUnit).OrderByDescending(r => r.Value).Select(r => r.Key).First(h => s.Battle.UnitAt(h) == null);
            s.Order(to);
            Assert.IsFalse(BattleScreen.Slots(s, a)[0].Ready, "moved already");

            s.Click(new Hex(3, 1));
            var shield = BattleScreen.Slots(s, a);
            Assert.IsFalse(shield.Any(x => x.Key == 5));
            Assert.IsFalse(shield.Any(x => x.Key == 0), "skills that work by themselves are not action cells (#153)");
            CollectionAssert.Contains(BattleScreen.Passives(s.SelectedUnit), Ability.ShieldWall, "the shield wall shows on the picked unit's paper");

            s.Click(new Hex(5, 1));
            var digger = BattleScreen.Slots(s, a).First(x => x.Key == 5);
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
            Assert.AreEqual("3/3", BattleScreen.Slots(s, a).First(x => x.Key == 5).Count);
            Assert.IsTrue(s.Battle.SetTrap(scout.Id, new Hex(1, 4)).Ok);
            s.Battle.EndTurn();
            s.Click(new Hex(1, 3));
            var trap = BattleScreen.Slots(s, a).First(x => x.Key == 5);
            Assert.AreEqual("2/3", trap.Count);
            Assert.IsTrue(trap.Ready);
        }

        // battle-hud.md 3-4 10 (#202); what a click does with it is in SilverTests.
        [Test]
        public void OnlyTheSilverSlotStaysLitAfterTheAction()
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 2, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0),
                new Boss(30, 1, 0, 0, 0), Open, new[] { new Placement(EnemyType.Vampire, 6, 6) }, new Placement[0]);
            var b = new Battle(stage, null, new[] { new Placement("bell", 1, 1), new Placement("knight", 1, 2) });
            b.Start();
            var s = new BattleSession(b);
            var a = new BattleActions();
            ActionSlot Slot() => BattleScreen.Slots(s, a).First(x => x.Key == 5);

            s.Click(new Hex(1, 1));
            Assert.AreEqual((BattleScreen.SkillName(Ability.Bell), "1", false), (Slot().Label, Slot().Count, Slot().Ready), "2 less the ringer's own; nobody has moved yet");
            Assert.IsEmpty(BattleScreen.Passives(s.SelectedUnit), "an action, not a skill that works by itself");
            b.Wait(b.UnitAt(new Hex(1, 2)).Id);
            s.Wait();
            CollectionAssert.AreEqual(new[] { 5 }, BattleScreen.Slots(s, a).Where(x => x.Ready).Select(x => x.Key));
            s.Toggle(SelectMode.Silver);
            Assert.IsTrue(Slot().On);
            s.Click(new Hex(1, 2));
            Assert.IsEmpty(BattleScreen.Slots(s, a), "the silver is gone");
        }

        [Test]
        public void RightActsWithNoSlotOnAndOnlyTheStrikeAllySlotHitsAllies()
        {
            var s = Field(new Placement("knight", 1, 2));
            var knight = s.Battle.UnitAt(new Hex(1, 2));
            var doctor = s.Battle.UnitAt(new Hex(1, 1));
            Assume.That(Hex.Distance(knight.Pos, doctor.Pos), Is.EqualTo(1));
            s.Click(knight.Pos);
            Assert.AreEqual(knight.Id, s.Selected);

            s.Toggle(SelectMode.Attack);
            s.Click(doctor.Pos);
            Assert.AreEqual(doctor.Id, s.Selected, "an ally that is not the mode's target takes the pick");
            Assert.AreEqual(SelectMode.None, s.Mode, "a new pick starts with no slot on");

            s.Click(knight.Pos);
            var (k0, d0) = (knight.Pos, doctor.Pos);
            s.Order(d0);
            Assert.AreEqual((d0, k0), (knight.Pos, doctor.Pos), "a right click on a fresh neighbour swaps");

            s.Order(s.Battle.Vampire.Pos);
            Assert.AreEqual("reason.cannotAttack", s.Flash.Key, "an enemy out of reach says why");
            Assert.IsFalse(knight.Acted);

            var hp = doctor.Hp;
            s.Toggle(SelectMode.StrikeAlly);
            s.Order(doctor.Pos);
            Assert.AreEqual(SelectMode.None, s.Mode, "a right click only turns the slot off");
            Assert.AreEqual(hp, doctor.Hp);

            s.Toggle(SelectMode.StrikeAlly);
            s.Click(new Hex(0, 6));
            Assert.AreEqual(((int?)knight.Id, SelectMode.StrikeAlly), (s.Selected, s.Mode), "a stray left click on an empty hex keeps the pick and the mode");
            CollectionAssert.Contains(s.Overlay(), new MarkedHex(Mark.Exec, doctor.Pos));
            s.Click(doctor.Pos);
            Assert.IsTrue(knight.Acted, "the strike-ally slot takes the ally under the left click");
            Assert.Less(doctor.Hp, hp);
            Assert.AreEqual(SelectMode.None, s.Mode, "back to no slot after a blow");
        }

        static readonly Hex Me = new Hex(3, 3), Hurt = new Hex(3, 2), Foe = new Hex(2, 3), Body = new Hex(4, 3), Tile = new Hex(3, 4);

        // The picked ally at Me with a hurt ally, a foe, a body and one hex of the given terrain around it.
        static BattleSession Around(string kind, char tile)
        {
            var map = (string[])Open.Clone();
            map[Tile.Row] = "..." + tile + "...";
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), map,
                new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", Foe.Col, Foe.Row), new Placement(EnemyType.Corpse, Body.Col, Body.Row) }, new Placement[0]);
            var b = new Battle(stage, null, new[] { new Placement(kind, Me.Col, Me.Row), new Placement("knight", Hurt.Col, Hurt.Row), new Placement("pspear", 3, 1) });
            b.Start();
            Assert.IsTrue(b.Execute(b.UnitAt(new Hex(3, 1)).Id, b.UnitAt(Hurt).Id).Ok);
            Assert.Less(b.UnitAt(Hurt).Hp, b.UnitAt(Hurt).MaxHp);
            var s = new BattleSession(b);
            s.Click(Me);
            return s;
        }

        // docs/ui/battle-hud.md 3-4 5
        [TestCase("knight", SelectMode.Move, "Move")]
        [TestCase("knight", SelectMode.Attack, "Attack")]
        [TestCase("knight", SelectMode.StrikeAlly, "Execute")]
        [TestCase("gravedigger", SelectMode.Bury, "Bury")]
        [TestCase("gravedigger", SelectMode.Mound, "HeapMound")]
        [TestCase("doctor", SelectMode.Mend, "Mend")]
        [TestCase("scout", SelectMode.Trap, "SetTrap")]
        [TestCase("lamp", SelectMode.Lamp, "SetLamp")]
        public void EverySlotTakesItsTargetWithTheLeftButton(string kind, SelectMode mode, string order)
        {
            var s = Around(kind, '.');
            var at = mode == SelectMode.Attack ? Foe : mode == SelectMode.Bury ? Body : mode is SelectMode.StrikeAlly or SelectMode.Mend ? Hurt : Tile;
            var (id, before) = (s.Selected, s.Battle.Orders.Count);
            s.Toggle(mode);
            s.Order(at);
            Assert.AreEqual((SelectMode.None, before), (s.Mode, s.Battle.Orders.Count), "the right button only turns the slot off");
            s.Toggle(mode);
            s.Click(at);
            Assert.AreEqual(before + 1, s.Battle.Orders.Count);
            StringAssert.StartsWith(order + " " + id + " ", s.Battle.Orders.Last());
        }

        [TestCase("an open hex", '.', "Move")]
        [TestCase("a brazier", 'B', "Use")]
        [TestCase("a boulder", 'O', "Use")]
        [TestCase("an oil keg", 'P', "Use")]
        [TestCase("a fence", '=', "Use")]
        [TestCase("a foe", '.', "Attack")]
        [TestCase("a body", '.', "Bury")]
        [TestCase("an ally", '.', "Swap")]
        public void WithOnlyAnAllyPickedTheRightButtonDoesWhatTheHexCallsFor(string what, char tile, string order)
        {
            var s = Around("gravedigger", tile);
            var at = what == "a foe" ? Foe : what == "a body" ? Body : what == "an ally" ? Hurt : Tile;
            var (id, before) = (s.Selected, s.Battle.Orders.Count);
            s.Click(at);
            Assert.AreEqual(before, s.Battle.Orders.Count, "the left button only picks and looks");
            s.Click(Me);
            s.Order(at);
            Assert.AreEqual(before + 1, s.Battle.Orders.Count);
            StringAssert.StartsWith(order + " " + id + " ", s.Battle.Orders.Last());
        }

        [Test]
        public void MoveAndAttackSlotsTakeTheLeftClick()
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0),
                new Boss(30, 1, 0, 0, 0), Open, new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 2) }, new Placement[0]);
            var b = new Battle(stage, null, new[] { new Placement("knight", 3, 5), new Placement("knight", 0, 6) });
            b.Start();
            var s = new BattleSession(b);
            var skeleton = b.UnitAt(new Hex(3, 2));
            var hp = skeleton.Hp;

            s.Click(new Hex(0, 6));
            s.Toggle(SelectMode.Move);
            Assert.IsFalse(s.Overlay().Any(m => m.Mark == Mark.Atk), "the move slot shows no foes");
            s.Click(new Hex(0, 5));
            Assert.AreEqual(new Hex(0, 5), s.SelectedUnit.Pos, "the move slot walks on a left click");
            Assert.AreEqual(SelectMode.None, s.Mode);

            s.Click(new Hex(3, 5));
            var knight = s.SelectedUnit;
            s.Toggle(SelectMode.Attack);
            Assert.IsFalse(s.Overlay().Any(m => m.Mark == Mark.Move), "the attack slot shows no move cells");
            CollectionAssert.Contains(s.Overlay(), new MarkedHex(Mark.Atk, skeleton.Pos));
            Assert.IsNull(s.MovePath(new Hex(3, 4)), "no walk to a plain hex in attack mode");
            Assert.IsNotNull(s.MovePath(skeleton.Pos), "but the walk up to a foe still shows");
            s.Click(skeleton.Pos);
            Assert.IsTrue(knight.Acted, "the attack slot walks up and strikes on a left click");
            Assert.Less(skeleton.Hp, hp);
            Assert.AreEqual(SelectMode.None, s.Mode);
        }

        [Test]
        public void RightClickOnAnEnemyStrikesWithNoSlotOn()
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
