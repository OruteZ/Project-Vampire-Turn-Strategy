using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/content/units.md 3-4: the purse and the three skills that spend it.
    public class SilverTests : RuleTest
    {
        static readonly Hex Home = new Hex(4, 4);
        static readonly string[] Open = Enumerable.Repeat(".........", 11).ToArray();

        static Placement P(string kind, int col, int row, Stance stance = Stance.Charge) => new Placement(kind, col, row, stance: stance);
        static Unit On(Battle b, int col, int row) => b.UnitAt(new Hex(col, row));
        static Boss Boss(int hp = 60, int mov = 0, Gimmick[] bars = null, Hex[] perches = null, Hex[] graves = null) => new Boss(hp, 1, 0, mov, 5, bars, perches, graves);
        static int Health(Battle b) => b.Allies.Sum(u => u.Hp);

        // The boss at 4,4. Waking takes one enemy phase, and it wakes alone only when no other enemy is on the board.
        static Battle Fight(Placement[] allies, Placement[] foes = null, Boss boss = null, int silver = 9, bool wake = true, string[] map = null, string[] upgrades = null)
        {
            var b = new Battle(new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, silver, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0),
                boss ?? Boss(), map ?? Open, (foes ?? new Placement[0]).Append(P(EnemyType.Vampire, 4, 4)).ToArray(), new Placement[0]), upgrades, allies);
            Assert.IsTrue(b.Start().Ok);
            if (wake) { b.EndTurn(); Assert.IsFalse(b.Vampire.Asleep); }
            return b;
        }

        static void FullMoonAtOnce()
        {
            var d = GameData.Current;
            GameData.Use(new DataSet(new RuleSet(d.Rules.DrainHeal, 0, 0, d.Rules.MendRange), d.Types, d.Upgrades, d.Minions, d.Stages));
        }

        [Test]
        public void WhatDeploymentLeavesOfTheSilverPaysForTheShots()
        {
            var b = Fight(new[] { P("crossbow", 4, 6), P("bell", 8, 10) }, silver: 2, wake: false);
            var (x, v) = (On(b, 4, 6), b.Vampire);
            Assert.AreEqual(1, b.Silver, "2, less 1 for the ringer");
            Assert.AreEqual("reason.cannotSilver", b.UseSilver(x.Id, v.Id).Reason.Key, "the boss sleeps");
            b.EndTurn();
            Assert.AreEqual(3, b.Damage(x, v), "a plain shot carries no silver");
            Assert.IsTrue(b.UseSilver(x.Id, v.Id).Ok);
            Assert.AreEqual((60 - 8, 0, true), (v.Hp, b.Silver, x.Acted), "3 + 5, for one silver and the action");
            b.EndTurn();
            Assert.AreEqual("reason.noSilver", b.UseSilver(x.Id, v.Id).Reason.Key);
        }

        [TestCase(Gimmick.Proxy)]
        [TestCase(Gimmick.Graves)]
        [TestCase(Gimmick.Shield)]
        [TestCase(Gimmick.Veil)]
        public void ABoltPassesWhateverGuardsTheBoss(Gimmick gimmick)
        {
            // Three hexes off, so that the veil counts; a tower gives the crossbow that reach.
            var map = Open.ToArray();
            map[7] = "....W....";
            var graves = gimmick == Gimmick.Graves ? new[] { new Hex(0, 0), new Hex(8, 0) } : null;
            var b = Fight(new[] { P("crossbow", 4, 7) }, new[] { new Placement("skeletonHeavy", 3, 4, 2, stance: Stance.Hold) }, Boss(bars: new[] { gimmick }, graves: graves), map: map);
            b.EndTurn();
            var (x, v) = (On(b, 4, 7), b.Vampire);
            Assert.Less(b.Struck(v) == v ? b.Damage(x, v) : 0, x.Atk, "a plain shot does not");
            Assert.AreEqual(8, b.BoltParts(x, v).damage, "the preview");
            Assert.IsTrue(b.UseSilver(x.Id, v.Id).Ok);
            Assert.AreEqual(60 - 8, v.Hp);
            Assert.Less(b.Struck(v) == v ? b.Damage(x, v) : 0, x.Atk, "the next plain shot is stopped again");
        }

        [Test]
        public void ABoltEmptiesOneBarAndDoesOneToAReelingBoss()
        {
            var b = Fight(new[] { P("crossbow", 4, 6), P("crossbow", 2, 5) }, boss: Boss(6, bars: new[] { Gimmick.None, Gimmick.None }));
            Assert.IsTrue(b.UseSilver(On(b, 4, 6).Id, b.Vampire.Id).Ok);
            Assert.AreEqual((6, 1), (b.Vampire.Hp, b.BarsLeft), "nothing spills into the next bar");
            Assert.IsTrue(b.UseSilver(On(b, 2, 5).Id, b.Vampire.Id).Ok);
            Assert.AreEqual(5, b.Vampire.Hp);
        }

        [Test]
        public void ABoltIsForTheUndeadAndLosesHalfNextToTheTarget()
        {
            var b = Fight(new[] { P("crossbow", 4, 5), P("crossbow", 4, 7) }, new[] { P(EnemyType.Spawn, 5, 6, Stance.Hold), P("skeleton", 3, 6, Stance.Hold) }, wake: false);
            var far = On(b, 4, 7);
            Assert.AreEqual((true, false), (b.CanSilver(far, On(b, 5, 6)), b.CanSilver(far, On(b, 3, 6))), "a spawn, not a skeleton");
            int Close(params string[] up)
            {
                var c = Fight(new[] { P("crossbow", 4, 5) }, upgrades: up);
                c.UseSilver(On(c, 4, 5).Id, c.Vampire.Id);
                return 60 - c.Vampire.Hp;
            }
            Assert.AreEqual((4, 8, 10), (Close(), Close("crossbow_reload"), Close("crossbow_reload", "crossbow_rng")));
        }

        [Test]
        public void ABellGivesOneAllyTheWholeTurnAgain()
        {
            var b = Fight(new[] { P("knight", 4, 5), P("archer", 6, 5), P("bell", 4, 6), P("bell", 5, 6), P("bell", 0, 10) });
            var (k, archer, ringer, other, v) = (On(b, 4, 5), On(b, 6, 5), On(b, 4, 6), On(b, 5, 6), b.Vampire);
            Assert.IsFalse(b.CanSilver(ringer, k), "it has done nothing yet");
            Assert.IsTrue(b.Attack(k.Id, v.Id).Ok);
            Assert.IsFalse(b.CanSilver(On(b, 0, 10), k), "out of hearing");
            var silver = b.Silver;
            Assert.IsTrue(b.UseSilver(ringer.Id, k.Id).Ok);
            Assert.AreEqual((false, k.Mov, silver - 1), (k.Acted, k.MovLeft, b.Silver));
            Assert.IsTrue(b.Attack(k.Id, v.Id).Ok);
            Assert.AreEqual(60 - 2 * k.Atk, v.Hp);
            Assert.IsFalse(b.CanSilver(other, k), "one bell a turn for the same ally");

            Assert.IsTrue(b.Attack(ringer.Id, v.Id).Ok, "ringing leaves its own action");
            Assert.IsTrue(b.Move(archer.Id, new Hex(6, 6)).Ok);
            Assert.IsTrue(b.UseSilver(ringer.Id, archer.Id).Ok, "a step is enough to be called back, and a ringer that has shot still rings");
            Assert.AreEqual(archer.Mov, archer.MovLeft);
            b.EndTurn();
            Assert.IsFalse(k.Rung);
        }

        [Test]
        public void ABellReachesAnAllyThatStruckInPlaceAndMayStrikeAgain()
        {
            var b = Fight(new[] { P("sword", 0, 0), P("bell", 0, 2) }, new[] { P("skeleton", 0, 1, Stance.Hold) }, upgrades: new[] { "sword_cleave" }, wake: false);
            var (sword, ringer) = (On(b, 0, 0), On(b, 0, 2));
            Assert.IsFalse(b.CanSilver(ringer, sword));
            Assert.IsTrue(b.Attack(sword.Id, On(b, 0, 1).Id).Ok);
            Assert.AreEqual((0, false, 0), (sword.MovedDist, sword.Acted, sword.MovLeft), "it struck where it stood and has one more strike, but no step");
            Assert.IsTrue(b.UseSilver(ringer.Id, sword.Id).Ok);
            Assert.AreEqual(sword.Mov, sword.MovLeft);
        }

        [Test]
        public void ABellIsHeardThreeHexesAwayOrFive()
        {
            Battle Rang(int row, params string[] up)
            {
                var b = Fight(new[] { P("sword", 0, 0), P("bell", 0, row) }, upgrades: up);
                Assert.IsTrue(b.Wait(On(b, 0, 0).Id).Ok);
                return b;
            }
            bool Heard(Battle b, int row) => b.CanSilver(On(b, 0, row), On(b, 0, 0));
            Assert.AreEqual((true, false), (Heard(Rang(3), 3), Heard(Rang(4), 4)));
            Assert.AreEqual((true, false), (Heard(Rang(5, "bell_far"), 5), Heard(Rang(6, "bell_far"), 6)));
        }

        [Test]
        public void ABellRefillsNothingCarriedAndDoesNotCallTheEscort()
        {
            var s = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 9, 0, Goal.Escort, new Bonus(BonusType.NoEat, 0, 0), Boss(), Open,
                new[] { P("skeleton", 0, 0, Stance.Hold) }, new Placement[0], new[] { new Hex(8, 0) }, escort: new EscortStats(9, 0, 3, new Hex(4, 8)));
            var b = new Battle(s, null, new[] { P("lamp", 5, 9), P("bell", 4, 9) });
            Assert.IsTrue(b.Start().Ok);
            var (lamp, ringer) = (On(b, 5, 9), On(b, 4, 9));
            Assert.IsTrue(b.Move(b.Escort.Id, new Hex(4, 7)).Ok);
            Assert.IsFalse(b.CanSilver(ringer, b.Escort));
            Assert.IsTrue(b.SetLamp(lamp.Id, new Hex(5, 8)).Ok);
            Assert.IsTrue(b.UseSilver(ringer.Id, lamp.Id).Ok);
            Assert.AreEqual((false, 0), (lamp.Acted, b.LampsLeft(lamp)));
        }

        [Test]
        public void AChainHoldsEveryFoeAroundThroughOneEnemyPhase()
        {
            var b = Fight(new[] { P("inquisitor", 4, 5), P("archer", 4, 7) }, new[] { P("skeleton", 3, 5), P("skeletonArcher", 5, 5), P("skeleton", 5, 4), P("skeleton", 1, 1) }, wake: false);
            var (q, around, far) = (On(b, 4, 5), new[] { On(b, 3, 5), On(b, 5, 5), On(b, 5, 4) }, On(b, 1, 1));
            Assert.AreEqual((false, false), (b.CanSilver(q, far), b.CanSilver(q, b.Vampire)), "too far, and a sleeping boss");
            var (at, foes, silver) = (around.Select(e => e.Pos).ToArray(), around.Sum(e => e.Hp), b.Silver);
            Assert.IsTrue(b.UseSilver(q.Id, around[0].Id).Ok);
            Assert.IsTrue(around.All(e => e.Chained) && !far.Chained && !b.Vampire.Chained);
            Assert.AreEqual((foes, false, silver - 1), (around.Sum(e => e.Hp), q.Acted, b.Silver), "no damage, no action, one silver for all three");
            var health = Health(b);
            b.EndTurn();
            CollectionAssert.AreEqual(at, around.Select(e => e.Pos));
            Assert.AreEqual(health, Health(b));
            Assert.IsFalse(around.Any(e => e.Chained || b.CanSilver(q, e)), "over with the enemy phase, and once a battle for each");
            b.EndTurn();
            Assert.Less(Health(b), health);
        }

        [Test]
        public void AChainedBossStaysAndStrikesNobodyUntilItIsFree()
        {
            var b = Fight(new[] { P("inquisitor", 0, 0), P("archer", 4, 7) }, boss: Boss(mov: 3));
            var (q, v) = (b.Allies.First(u => u.Type == "inquisitor"), b.Vampire);
            Assert.IsTrue(b.Move(q.Id, b.Reach(q).Keys.OrderBy(h => Hex.Distance(h, v.Pos)).First()).Ok);
            while (!b.CanSilver(q, v)) { b.EndTurn(); b.Move(q.Id, b.Reach(q).Keys.OrderBy(h => Hex.Distance(h, v.Pos)).First()); }
            Assert.IsTrue(b.Attack(q.Id, v.Id).Ok);
            Assert.IsTrue(b.UseSilver(q.Id, v.Id).Ok, "after its blow as well");
            Assert.IsFalse(b.Attack(q.Id, v.Id).Ok, "and it buys no second one");
            var (at, health) = (v.Pos, Health(b));
            b.EndTurn();
            Assert.AreEqual((at, health), (v.Pos, Health(b)));
            b.EndTurn();
            Assert.Less(Health(b), health);
        }

        [Test]
        public void ALongChainReachesTwoHexes()
        {
            bool Reaches(params string[] up)
            {
                var b = Fight(new[] { P("inquisitor", 4, 6) }, upgrades: up);
                return b.CanSilver(On(b, 4, 6), b.Vampire);
            }
            Assert.AreEqual((false, true), (Reaches(), Reaches("inquisitor_ward")));
        }

        [Test]
        public void ABossThatFleesInChainsIsStillHeldWhereItLands()
        {
            var b = Fight(new[] { P("inquisitor", 4, 5), P("sword", 4, 3), P("knight", 4, 10) }, boss: Boss(5, 3, new[] { Gimmick.Bats, Gimmick.Bats }, new[] { new Hex(4, 9) }));
            var v = b.Vampire;
            if (Hex.Distance(On(b, 4, 5).Pos, v.Pos) > 1) b.Move(On(b, 4, 5).Id, b.Reach(On(b, 4, 5)).Keys.First(h => Hex.Distance(h, v.Pos) == 1));
            Assert.IsTrue(b.UseSilver(b.Allies.First(u => u.Type == "inquisitor").Id, v.Id).Ok);
            Assert.IsTrue(b.Attack(b.Allies.First(u => u.Type == "sword").Id, v.Id).Ok);
            Assert.AreEqual((new Hex(4, 9), 1, true), (v.Pos, b.BarsLeft, v.Chained));
            var health = Health(b);
            b.EndTurn();
            Assert.AreEqual((new Hex(4, 9), health), (v.Pos, Health(b)));
        }

        // docs/systems/full-moon.md: the mark and the bite are neither a walk nor a blow.
        [TestCase(false)]
        [TestCase(true)]
        public void AChainedVampireMarksAndBites(bool marked)
        {
            FullMoonAtOnce();
            var b = Fight(new[] { P("inquisitor", 4, 5), P("sword", 0, 9) });
            var (q, v) = (On(b, 4, 5), b.Vampire);
            if (marked) b.EndTurn();
            Assert.AreEqual(marked ? 1 : 0, b.Marks.Count);
            Assert.IsTrue(b.UseSilver(q.Id, v.Id).Ok);
            var drained = b.Stats.Drained;
            b.EndTurn();
            Assert.AreEqual(marked ? (0, drained + 1) : (1, drained), (b.Marks.Count, b.Stats.Drained));
        }

        [Test]
        public void AChainWakesTheGroupAndLowersTheHorn()
        {
            var b = Fight(new[] { P("inquisitor", 4, 8) }, new[]
            {
                new Placement("skeleton", 4, 6, stance: Stance.Guard, alert: 2, group: "a", horn: "b"),
                new Placement("skeleton", 8, 0, stance: Stance.Guard, alert: 1, group: "b"),
                new Placement("skeleton", 5, 9, stance: Stance.Guard, alert: 0, group: "c"),
                new Placement("skeleton", 0, 0, stance: Stance.Guard, alert: 0, group: "c"),
            }, wake: false, upgrades: new[] { "inquisitor_ward" });
            var (q, horn, called, near, mate) = (On(b, 4, 8), On(b, 4, 6), On(b, 8, 0), On(b, 5, 9), On(b, 0, 0));
            b.EndTurn();
            Assert.IsTrue(horn.Blowing);
            Assert.IsTrue(b.UseSilver(q.Id, horn.Id).Ok);
            Assert.AreEqual((false, Stance.Charge, Stance.Charge), (horn.Blowing, near.Stance, mate.Stance));
            b.EndTurn();
            Assert.AreEqual((false, Stance.Guard), (horn.Blowing, called.Stance), "held, it does not raise the horn again");
        }

        [Test]
        public void SilverGoesIntoForksAndSaves()
        {
            string Shot(Battle x) => x.Snapshot(m => m.ToString());
            var b = Fight(new[] { P("inquisitor", 4, 5), P("sword", 4, 6), P("bell", 4, 7) });
            b.UseSilver(On(b, 4, 5).Id, b.Vampire.Id);
            b.Wait(On(b, 4, 6).Id);
            b.UseSilver(On(b, 4, 7).Id, On(b, 4, 6).Id);
            var fork = b.Fork();
            Assert.AreEqual(Shot(b), Shot(fork));
            b.EndTurn();
            fork.EndTurn();
            Assert.AreEqual(Shot(b), Shot(fork));

            b = new Battle(GameData.Stages.First(s => s.Id == "demo"));
            b.Start();
            Unit Of(string type) => b.Allies.First(u => u.Type == type);
            Assert.IsTrue(b.Wait(Of("knight").Id).Ok);
            Assert.IsTrue(b.UseSilver(Of("bell").Id, Of("knight").Id).Ok);
            Assert.AreEqual(Shot(b), Shot(Battle.Load(b.Save())));
        }

        // docs/ui/battle-hud.md 3-4 9
        [Test]
        public void ARingerKeepsThePickWhileItCanStillRing()
        {
            var b = Fight(new[] { P("bell", 4, 8), P("knight", 4, 9), P("knight", 6, 8) }, silver: 3, wake: false);
            var s = new BattleSession(b);
            var (bell, one, two) = (On(b, 4, 8), On(b, 4, 9), On(b, 6, 8));
            s.Click(bell.Pos);
            b.Wait(one.Id);
            b.Wait(two.Id);
            s.Wait();
            Assert.AreEqual(bell.Id, s.Selected);

            s.Toggle(SelectMode.Silver);
            Assert.AreEqual("hint.bell", s.Hint.Key);
            CollectionAssert.AreEquivalent(new[] { new MarkedHex(Mark.Silver, one.Pos), new MarkedHex(Mark.Silver, two.Pos), new MarkedHex(Mark.Sel, bell.Pos) }, s.Overlay());
            s.Order(one.Pos);
            Assert.AreEqual((SelectMode.None, 2), (s.Mode, b.Silver), "a right click only turns the slot off");
            s.Toggle(SelectMode.Silver);
            s.Click(one.Pos);
            Assert.AreEqual((false, 1, SelectMode.None), (one.Acted, b.Silver, s.Mode));

            s.Click(two.Pos);
            Assert.IsNull(s.Selected, "an acted ally with no silver skill cannot be picked");
            s.Click(bell.Pos);
            Assert.AreEqual(bell.Id, s.Selected, "the ringer can: one ally still has to hear it");
            s.Toggle(SelectMode.Silver);
            s.Click(two.Pos);
            s.Click(bell.Pos);
            Assert.AreEqual((0, (int?)null), (b.Silver, s.Selected), "no silver left");
        }

        // docs/ui/battle-hud.md 3-4 9: the bolt aims as a shot does, only at vampires and spawn, and never walks.
        [Test]
        public void ABoltIsAimedAtTheUndeadAlone()
        {
            var b = Fight(new[] { P("crossbow", 4, 6) }, new[] { P("skeleton", 6, 6, Stance.Hold) }, wake: false);
            var s = new BattleSession(b);
            var skeleton = On(b, 6, 6);
            s.Click(new Hex(4, 6));
            Assert.IsNotNull(s.AimAt(skeleton.Pos), "a plain shot can take it");
            s.Toggle(SelectMode.Silver);
            Assert.IsTrue(s.Bolting);
            Assert.IsNull(s.AimAt(skeleton.Pos), "a bolt cannot");
            Assert.AreEqual(AimBlock.Asleep, s.AimAt(b.Vampire.Pos)?.Why);
            Assert.IsNull(s.MovePath(new Hex(4, 7)));
            Assert.IsNotEmpty(s.RangeCells());
        }

        // docs/ui/battle-hud.md 3-7 15
        [Test]
        public void AChainedFoeShowsNoRange()
        {
            var b = Fight(new[] { P("inquisitor", 4, 9) }, new[] { P("skeleton", 4, 8) }, wake: false);
            var s = new BattleSession(b);
            var foe = On(b, 4, 8);
            Assert.IsNotNull(s.EnemyRange(foe.Pos));
            Assert.IsTrue(b.UseSilver(On(b, 4, 9).Id, foe.Id).Ok);
            Assert.IsNull(s.EnemyRange(foe.Pos));
        }
    }
}
