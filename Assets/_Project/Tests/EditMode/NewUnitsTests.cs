using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // #159: docs/content/units.md 3.
    public class NewUnitsTests : RuleTest
    {
        static readonly string[] Open = Enumerable.Repeat(".......", 7).ToArray();

        static Stage Field(params Placement[] enemies) => new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
            new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 5), Open, enemies, new Placement[0]);

        static Placement P(string kind, int col, int row) => new Placement(kind, col, row);

        static Battle Start(Placement[] enemies, Placement[] allies, params string[] upgrades)
        {
            var b = new Battle(Field(enemies), upgrades, allies);
            b.Start();
            return b;
        }

        static Unit At(Battle b, int col, int row) => b.UnitAt(new Hex(col, row));

        [Test]
        public void StageInfoShowsOnlyTheUnlocksOfThatStage()
        {
            CollectionAssert.AreEquivalent(new[] { "pspear", "parcher" }, Campaign.UnlocksAt(0));
            CollectionAssert.IsEmpty(Campaign.UnlocksAt(1));
            CollectionAssert.AreEqual(new[] { "sword" }, Campaign.UnlocksAt(2));
        }

        [Test]
        public void CampaignStagesFieldEveryTypeUnlockedSoFar()
        {
            Shipped();
            string[] By(int n) => GameData.Types.Where(t => t.UnlockAt >= 1 && t.UnlockAt <= n).Select(t => t.Key).ToArray();
            var c = new Campaign();
            var s3 = Campaign.Stages[2];
            CollectionAssert.AreEquivalent(By(3), c.Roster(s3), "first visit: the types stage 3 and the ones before it unlock");
            CollectionAssert.AreEquivalent(By(3), new Battle(s3).Kinds, "tools and tests see the first-visit roster");

            foreach (var s in Campaign.Stages.Take(10)) c.Finish(s, true, false);
            CollectionAssert.AreEquivalent(By(11), c.Roster(s3), "back at stage 3 after reaching 11");
            var later = GameData.Types.First(t => t.UnlockAt > 3 && t.UnlockAt <= 11 && t.Silver == 0);
            var b = c.NewBattle(s3, new Placement[0]);
            Assert.IsTrue(b.Place(later.Key, b.Board.Cells.First(b.InDeploy)).Ok, later.Key + " unlocks after 3 and fields there");
            CollectionAssert.AreEquivalent(b.Kinds, Battle.Load(b.Save()).Kinds, "a save keeps the roster it was played with");

            var intro = Campaign.IntroStage;
            CollectionAssert.AreEqual(intro.Units, c.Roster(intro), "the prologue keeps its own list");
        }

        [Test]
        public void PierceIgnoresDefence()
        {
            var b = Start(new[] { P(EnemyType.Vampire, 6, 6), P("skeletonHeavy", 3, 1) }, new[] { P("crossbow", 3, 3), P("archer", 2, 3) });
            var heavy = b.Enemies.First(e => e.Kind == "skeletonHeavy");
            Assert.AreEqual(3, b.Damage(At(b, 3, 3), heavy), "crossbow 3, defence ignored");
            Assert.AreEqual(2, b.Damage(At(b, 2, 3), heavy), "archer 3 - defence 1");
        }

        [Test]
        public void ShieldWallBluntsShotsAtTheAllyBesideIt()
        {
            var near = new Board(Open).Neighbors(new Hex(3, 3)).First(h => h != new Hex(3, 2));
            var b = Start(new[] { P(EnemyType.Vampire, 6, 6), P("skeletonArcher", 3, 1) }, new[] { P("pspear", 3, 3), P("shield", near.Col, near.Row) });
            var archer = b.Enemies.First(e => e.Kind == "skeletonArcher");
            var parts = b.DamageParts(archer, At(b, 3, 3));
            Assert.AreEqual(1, parts.damage, "2 - shield 1");
            Assert.IsTrue(parts.tags.Any(t => t.Key == "tag.shield"));
            var lone = Start(new[] { P(EnemyType.Vampire, 6, 6), P("skeletonArcher", 3, 1) }, new[] { P("pspear", 3, 3) });
            Assert.AreEqual(2, lone.Damage(lone.Enemies.First(e => e.Kind == "skeletonArcher"), At(lone, 3, 3)));
        }

        [Test]
        public void HeadsmanFinishesAFoeAtTwoThirdsHealthAndAnAllyAtOnce()
        {
            var b = Start(new[] { P(EnemyType.Vampire, 6, 6), P("deathKnight", 3, 2) },
                new[] { P("sword", 2, 2), P("parcher", 3, 4), P("parcher", 5, 2), P("headsman", 4, 2), P("pspear", 4, 3) });
            var knight = b.Enemies.First(e => e.Kind == "deathKnight");
            Assert.IsFalse(b.DamageParts(At(b, 4, 2), knight).tags.Any(t => t.Key == "tag.behead"), "full health: an ordinary blow");
            Assert.IsTrue(b.Attack(At(b, 2, 2).Id, knight.Id).Ok && b.Attack(At(b, 3, 4).Id, knight.Id).Ok);
            Assert.AreEqual((13, 18), (knight.Hp, knight.MaxHp));
            Assert.IsFalse(b.DamageParts(At(b, 4, 2), knight).tags.Any(t => t.Key == "tag.behead"), "one above two thirds");
            Assert.IsTrue(b.Attack(At(b, 5, 2).Id, knight.Id).Ok);
            var parts = b.DamageParts(At(b, 4, 2), knight);
            Assert.AreEqual((12, 12), (knight.Hp, parts.damage));
            Assert.IsTrue(parts.tags.Any(t => t.Key == "tag.behead"));
            var spear = At(b, 4, 3);
            Assert.AreEqual(spear.Hp, b.Damage(At(b, 4, 2), spear), "an ally goes in one blow");
        }

        [Test]
        public void ASweepMissesAPerchedFoe()
        {
            SweepingKnight();
            var map = Open.ToArray();
            map[2] = "..._...";
            var b = new Battle(new Stage("demo", new[] { "knight" }, 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 5), map,
                new[] { P(EnemyType.Vampire, 6, 6), new Placement("skeletonArcher", 3, 2, stance: Stance.Hold), new Placement("deathKnight", 3, 4, stance: Stance.Hold), new Placement("deathKnight", 4, 3, stance: Stance.Hold) }, new Placement[0]), null, new[] { P("knight", 3, 3) });
            b.Start();
            CollectionAssert.AreEqual(new[] { At(b, 4, 3) }, b.AlsoHit(At(b, 3, 3), At(b, 3, 4)).Select(x => x.unit));
        }

        // #181: docs/content/units.md 3-1 이웃의 화살.
        [Test]
        public void NeighborsArrowHitsSpawnHarderOnly()
        {
            var b = Start(new[] { P(EnemyType.Vampire, 6, 6), P(EnemyType.Spawn, 3, 1), P("skeleton", 5, 1) }, new[] { P("parcher", 3, 3) }, "parcher_ambush");
            var archer = At(b, 3, 3);
            var parts = b.DamageParts(archer, b.Enemies.First(e => e.Role == Role.Spawn));
            Assert.AreEqual(archer.Atk + 1, parts.damage);
            Assert.IsTrue(parts.tags.Any(t => t.Key == "tag.kin"));
            Assert.AreEqual(archer.Atk, b.Damage(archer, b.Enemies.First(e => e.Kind == "skeleton")), "a minion takes the plain arrow");
        }

        [Test]
        public void ALampLightsItsHexAndTheRingAround()
        {
            var b = Start(new[] { P(EnemyType.Vampire, 6, 6) }, new[] { P("lamp", 3, 3) });
            var lamp = At(b, 3, 3);
            var spot = b.Board.Neighbors(lamp.Pos).First();
            var far = b.Board.Cells.First(h => Hex.Distance(h, spot) == 2);
            Assert.IsFalse(b.Board.Lit(spot, carried: false), "the lamplighter's own light aside");
            Assert.IsTrue(b.SetLamp(lamp.Id, spot).Ok);
            Assert.IsTrue(b.Board.Lit(spot, carried: false) && b.Board.Lit(lamp.Pos, carried: false));
            Assert.IsFalse(b.Board.Lit(far, carried: false), "radius 1");
            Assert.AreEqual(0, b.LampsLeft(lamp), "one lamp a battle");
            Assert.IsTrue(b.Board.Walkable(spot), "a lamp can be walked over");
        }

        [Test]
        public void AMoundBlocksWalkingButNotShots()
        {
            var b = Start(new[] { P(EnemyType.Vampire, 6, 6) }, new[] { P("gravedigger", 3, 3) });
            var g = At(b, 3, 3);
            var spot = b.Board.Neighbors(g.Pos).First();
            Assert.IsTrue(b.HeapMound(g.Id, spot).Ok);
            Assert.IsFalse(b.Board.Walkable(spot));
            Assert.AreEqual(Terrain.Gap, b.Board.At(spot));
            Assert.AreEqual(1, b.MoundsLeft(g), "two mounds a battle");
        }

        [Test]
        public void ABrandAddsToEveryAllysBlowUntilTheEnemyPhaseEnds()
        {
            var d = GameData.Current;
            GameData.Use(new DataSet(new RuleSet(d.Rules.DrainHeal, 9, 0, d.Rules.MendRange), d.Types, d.Upgrades, d.Minions, d.Stages));
            foreach (var (up, add) in new[] { (new string[0], Battle.BrandBonus), (new[] { "inquisitor_ward" }, Battle.SearingBonus) })
            {
                var b = Start(new[] { P(EnemyType.Vampire, 3, 1) }, new[] { P("inquisitor", 3, 2), P("archer", 3, 4) }, up);
                b.EndTurn();
                var (v, inq, archer) = (b.Vampire, At(b, 3, 2), At(b, 3, 4));
                var before = b.Damage(archer, v);
                Assert.IsTrue(b.Attack(inq.Id, v.Id).Ok);
                Assert.IsTrue(v.Branded);
                var parts = b.DamageParts(archer, v);
                Assert.AreEqual(before + add, parts.damage);
                Assert.IsTrue(parts.tags.Any(t => t.Key == "tag.brand"));
                b.EndTurn();
                Assert.IsFalse(v.Branded, "the brand lasts one enemy phase");
            }
        }

        [Test]
        public void ABrandMarksAMinionToo()
        {
            var b = Start(new[] { P(EnemyType.Vampire, 6, 6), P("deathKnight", 3, 1) }, new[] { P("inquisitor", 3, 2), P("archer", 3, 4) });
            var (foe, archer) = (At(b, 3, 1), At(b, 3, 4));
            var before = b.Damage(archer, foe);
            Assert.IsTrue(b.Attack(At(b, 3, 2).Id, foe.Id).Ok);
            Assert.AreEqual(before + Battle.BrandBonus, b.Damage(archer, foe));
        }

        [Test]
        public void ASplashHitsWhatStandsNextToTheTarget()
        {
            foreach (var (up, harm) in new[] { (new string[0], Battle.SplashDamage), (new[] { "hunter_bane" }, Battle.SplashDamage + Battle.BurstBonus) })
            {
                var b = Start(new[] { P(EnemyType.Vampire, 6, 6), P("deathKnight", 3, 1), P("deathKnight", 3, 0), P("deathKnight", 6, 0) }, new[] { P("hunter", 3, 3) }, up);
                var (hunter, near, far) = (At(b, 3, 3), At(b, 3, 0), At(b, 6, 0));
                CollectionAssert.AreEqual(new[] { (near, harm) }, b.AlsoHit(hunter, At(b, 3, 1)), "the preview tells");
                Assert.IsTrue(b.Attack(hunter.Id, At(b, 3, 1).Id).Ok);
                Assert.AreEqual(near.MaxHp - harm, near.Hp);
                Assert.AreEqual(far.MaxHp, far.Hp);
            }
        }

        [Test]
        public void ASweepHitsEveryEnemyNextToTheSweeperAndNoAlly()
        {
            SweepingKnight();
            var ring = new Hex(3, 3).AllNeighbors().ToArray();
            var b = Start(new[] { P(EnemyType.Vampire, 6, 6), P("deathKnight", ring[0].Col, ring[0].Row), P("skeleton", ring[1].Col, ring[1].Row), P("skeletonArcher", ring[3].Col, ring[3].Row), P("deathKnight", 0, 0) },
                new[] { P("knight", 3, 3), P("pspear", ring[2].Col, ring[2].Row) }, "knight_charge");
            var (knight, friend, foe, thin, archer, far) = (At(b, 3, 3), b.UnitAt(ring[2]), b.UnitAt(ring[0]), b.UnitAt(ring[1]), b.UnitAt(ring[3]), At(b, 0, 0));
            var harm = b.Damage(knight, foe);
            Assert.AreEqual(2, b.AlsoHit(knight, foe).Count);
            Assert.IsTrue(b.Attack(knight.Id, foe.Id).Ok);
            Assert.AreEqual(foe.MaxHp - harm, foe.Hp, "the target once");
            Assert.IsFalse(b.Units.Contains(thin) || b.Units.Contains(archer), "both others fall to the same swing");
            Assert.AreEqual((friend.MaxHp, far.MaxHp), (friend.Hp, far.Hp));
            Assert.AreEqual(2, b.Moon, "each death counts");
            Assert.IsTrue(knight.Acted, "one action");
        }

        [Test]
        public void CoverAddsToAShotAtAnEnemyBesideAnotherAlly()
        {
            var b = Start(new[] { P(EnemyType.Vampire, 6, 6), P("skeletonCaptain", 3, 1), P("skeleton", 5, 3) }, new[] { P("archer", 3, 3), P("pspear", 3, 0) }, "archer_rng");
            var archer = At(b, 3, 3);
            var parts = b.DamageParts(archer, At(b, 3, 1));
            Assert.AreEqual(archer.Atk - 1 + Battle.CoverBonus, parts.damage, "defence 1");
            Assert.IsTrue(parts.tags.Any(t => t.Key == "tag.cover"));
            Assert.AreEqual(archer.Atk, b.Damage(archer, At(b, 5, 3)), "no ally beside that one");
            var alone = Start(new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 3, 2) }, new[] { P("archer", 3, 3) }, "archer_rng", "archer_bane");
            Assert.AreEqual(archer.Atk, alone.Damage(At(alone, 3, 3), At(alone, 3, 2)), "the archer does not cover itself");
        }

        [Test]
        public void CloseShotKeepsItsFullDamageNextToTheTarget()
        {
            int Shot(params string[] up)
            {
                var b = Start(new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 3, 2) }, new[] { P("archer", 3, 3) }, up);
                return b.Damage(At(b, 3, 3), At(b, 3, 2));
            }
            Assert.AreEqual(1, Shot(), "3 halved");
            Assert.AreEqual(3, Shot("archer_bane"));
        }

        [Test]
        public void LongMendReachesTwoHexesFurther()
        {
            Battle Hurt(params string[] up)
            {
                var b = Start(new[] { P(EnemyType.Vampire, 6, 6) }, new[] { P("doctor", 3, 0), P("sword", 3, 5), P("pspear", 3, 6) }, up);
                Assert.IsTrue(b.Execute(At(b, 3, 6).Id, At(b, 3, 5).Id).Ok);
                return b;
            }
            var plain = Hurt();
            Assert.IsFalse(plain.Mend(At(plain, 3, 0).Id, At(plain, 3, 5).Id).Ok, "five hexes, reach 3");
            var far = Hurt("doctor_def");
            Assert.IsTrue(far.Mend(At(far, 3, 0).Id, At(far, 3, 5).Id).Ok);
        }
    }
}
