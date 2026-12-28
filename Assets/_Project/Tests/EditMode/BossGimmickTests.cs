using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/systems/boss-gimmicks.md, full-moon.md 15-16, waves.md 9.
    public class BossGimmickTests : RuleTest
    {
        static readonly Hex Home = new Hex(4, 4);

        // The boss at 4,4, awake: with no other enemy on the board the first enemy phase opens its coffin.
        static Battle Awake(Boss boss, Placement[] allies, Placement[] enemies = null, string[] map = null, string[] upgrades = null)
        {
            var b = new Battle(new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0),
                boss, map ?? Enumerable.Repeat(".........", 11).ToArray(), (enemies ?? new Placement[0]).Append(P(EnemyType.Vampire, 4, 4)).ToArray(), new Placement[0]), upgrades, allies);
            b.Start();
            b.EndTurn();
            Assert.IsFalse(b.Vampire.Asleep);
            return b;
        }

        static Boss Boss(int hp, Gimmick[] bars, Hex[] perches = null, Hex[] graves = null, int mov = 0) => new Boss(hp, 1, 0, mov, 5, bars, perches, graves);
        static Gimmick[] Bars(params Gimmick[] bars) => bars;
        static Hex[] At(params int[] xy) => Enumerable.Range(0, xy.Length / 2).Select(i => new Hex(xy[i * 2], xy[i * 2 + 1])).ToArray();
        static Placement P(string kind, int col, int row) => new Placement(kind, col, row);
        static Unit On(Battle b, int col, int row) => b.UnitAt(new Hex(col, row));
        static void Hit(Battle b, Unit by) => Assert.IsTrue(b.Attack(by.Id, b.Vampire.Id).Ok);
        static bool Tagged(Battle b, Unit by, string tag) => b.DamageParts(by, b.Vampire).tags.Any(t => t.Key == tag);

        [Test]
        public void AnEmptiedBarEatsTheRestAndHoldsTheBossToOneDamageThatTurn()
        {
            var map = Enumerable.Repeat(".........", 11).ToArray();
            map[3] = ".....P...";
            var b = Awake(Boss(5, Bars(Gimmick.None, Gimmick.None)), new[] { P("knight", 4, 5), P("sword", 4, 3), P("sword", 3, 4), P("archer", 8, 3) }, map: map);
            var (v, moon) = (b.Vampire, b.Moon);
            Hit(b, On(b, 4, 5));
            Hit(b, On(b, 3, 4));
            Assert.AreEqual((5, 5, 1), (v.Hp, v.MaxHp, b.BarsLeft), "5 damage on the last 3 spills nothing");
            Assert.AreEqual((Home, moon), (v.Pos, b.Moon), "no perch, no death");
            Assert.IsTrue(Tagged(b, On(b, 4, 3), "tag.reeling"));
            Hit(b, On(b, 4, 3));
            Assert.AreEqual(4, v.Hp);
            Assert.IsTrue(b.Use(On(b, 8, 3).Id, new Hex(5, 3)).Ok);
            Assert.AreEqual(3, v.Hp, "a keg too");
            b.EndTurn();
            Assert.AreEqual(5, b.Damage(On(b, 4, 3), v), "the hold ends with the enemy phase");
            Hit(b, On(b, 4, 3));
            Assert.AreEqual(Ending.Slain, b.Ending);
        }

        [Test]
        public void TheBossFleesToThePerchOrTheNearestFreeHexWhenItIsTaken()
        {
            foreach (var blocked in new[] { false, true })
            {
                var b = Awake(Boss(4, Bars(Gimmick.Bats, Gimmick.Bats), At(4, 9)), new[] { P("sword", 4, 5), P("knight", 4, blocked ? 9 : 0) });
                var r = b.Attack(On(b, 4, 5).Id, b.Vampire.Id);
                Assert.AreEqual(blocked ? new Hex(3, 8) : new Hex(4, 9), b.Vampire.Pos, "the first free hex next to it in board order");
                Assert.IsTrue(r.Events.Any(e => e.Kind == BattleEventKind.Blinked && e.At == b.Vampire.Pos));
            }
        }

        // Walls cut the packs off from the ally, so only the boss can wake them.
        [Test]
        public void ABossFallingBackWakesThePacksWithinThreeHexesOfItsPerch()
        {
            var map = Enumerable.Repeat(".........", 11).ToArray();
            map[6] = "#########";
            Placement Guard(int col, int row, string group = null, Stance stance = Stance.Guard) => new Placement("skeleton", col, row, 2, stance: stance, group: group);
            var foes = new[] { Guard(4, 7, "near"), Guard(0, 10, "near"), Guard(6, 9), Guard(8, 10), Guard(3, 9, stance: Stance.Hold) };
            var b = Awake(Boss(4, Bars(Gimmick.Bats, Gimmick.Bats, Gimmick.Bats), At(4, 9, 4, 2)), new[] { P("sword", 4, 5) }, foes, map);
            b.EndTurn();
            CollectionAssert.AreEquivalent(At(4, 7, 0, 10, 6, 9), b.Roost().Select(u => u.Pos), "within three, and the rest of the pack");
            var woken = b.Roost();
            var r = b.Attack(On(b, 4, 5).Id, b.Vampire.Id);
            CollectionAssert.AreEquivalent(woken.Select(u => u.Id), r.Events.Where(e => e.Kind == BattleEventKind.Roused).Select(e => e.UnitId));
            CollectionAssert.AreEquivalent(woken.Select(u => u.Pos), r.Events.Single(e => e.Kind == BattleEventKind.Rallied).Path);
            Assert.IsTrue(woken.All(u => u.Stance == Stance.Charge));
            Assert.AreEqual((Stance.Guard, Stance.Hold), (On(b, 8, 10).Stance, On(b, 3, 9).Stance), "too far, and one that holds");
            Assert.IsEmpty(b.Roost(), "nobody sleeps by the next perch");
        }

        [Test]
        public void ABossFallingBackToAnEmptyFloorCallsNobody()
        {
            var b = Awake(Boss(4, Bars(Gimmick.Bats, Gimmick.Bats), At(4, 9)), new[] { P("sword", 4, 5) });
            var r = b.Attack(On(b, 4, 5).Id, b.Vampire.Id);
            Assert.IsTrue(r.Events.Any(e => e.Kind == BattleEventKind.Blinked));
            Assert.IsFalse(r.Events.Any(e => e.Kind == BattleEventKind.Rallied));
        }

        static Boss Standing(int mov) => new Boss(4, 1, 0, mov, 5, Bars(Gimmick.Bats, Gimmick.Bats), At(4, 1), null, true);
        static Placement Sleeper(int col, int row) => new Placement("skeleton", col, row, 2, stance: Stance.Guard, alert: 1);

        [Test]
        public void ABossInItsLastStandFightsNearItsPostAndGoesBackToIt()
        {
            var b = Awake(Standing(3), new[] { P("sword", 4, 5) }, new[] { Sleeper(3, 0) });
            b.EndTurn();
            var (v, sword, guard) = (b.Vampire, On(b, 4, 5), On(b, 3, 0));
            Assert.IsTrue(b.StandNext);
            var r = b.Attack(sword.Id, v.Id);
            Assert.AreEqual("popup.stand", r.Events.Single(e => e.Kind == BattleEventKind.Rallied).Text.Key);
            Assert.AreEqual((new Hex(4, 1), new Hex(3, 0), Stance.Charge), (v.Post.Value, guard.Post.Value, guard.Stance));
            var hp = sword.Hp;
            b.EndTurn();
            Assert.AreEqual((Battle.PostReach, hp - 1), (Hex.Distance(v.Pos, v.Post.Value), sword.Hp), "four hexes from the post is as far as it strikes");
            Assert.AreEqual(guard.Mov, Hex.Distance(guard.Pos, guard.Post.Value), "it reaches no one, but it comes out with the boss");
            Assert.IsTrue(b.Move(sword.Id, new Hex(4, 7)).Ok);
            CollectionAssert.DoesNotContain(new BattleSession(b).EnemyRange(v.Pos).Attacks, sword.Pos, "within its stride, but not from its post");
            b.EndTurn();
            Assert.AreEqual((v.Post.Value, guard.Post.Value, hp - 1), (v.Pos, guard.Pos, sword.Hp));
        }

        [Test]
        public void ASilverChainMovesTheGuardsOfALastStandButNotTheBoss()
        {
            var b = Awake(Standing(0), new[] { P("sword", 4, 5), P("inquisitor", 4, 3) }, new[] { Sleeper(3, 1) });
            b.EndTurn();
            var (v, inquisitor, guard) = (b.Vampire, On(b, 4, 3), On(b, 3, 1));
            Assert.IsTrue(b.Chains(inquisitor, inquisitor.Pos, v));
            Hit(b, On(b, 4, 5));
            Assert.LessOrEqual(Hex.Distance(inquisitor.Pos, v.Pos), Battle.ChainRange);
            Assert.AreEqual((false, true), (b.Chains(inquisitor, inquisitor.Pos, v), b.Chains(inquisitor, inquisitor.Pos, guard)));
        }

        [Test]
        public void AGuardInItsLastStandComesOutOnlyWhenHitFromWhereItCannotAnswer()
        {
            foreach (var rail in new[] { false, true })
            {
                var map = Enumerable.Repeat(".........", 11).ToArray();
                if (rail) map[3] = "_________";
                var b = Awake(Standing(0), new[] { P("sword", 4, 5), P("archer", 4, 6) }, new[] { Sleeper(4, 2) }, map);
                b.EndTurn();
                var (v, guard, archer) = (b.Vampire, On(b, 4, 2), On(b, 4, 6));
                Hit(b, On(b, 4, 5));
                Assert.IsTrue(b.Move(archer.Id, new Hex(3, 4)).Ok);
                Assert.LessOrEqual(Hex.Distance(archer.Pos, guard.Pos), 3);
                Assert.IsTrue(b.Attack(archer.Id, guard.Id).Ok);
                Assert.AreEqual(rail, guard.Post == null);
                Assert.IsNotNull(v.Post);
            }
        }

        [Test]
        public void ABossDrivenOffBySpiteDoesNotLandOnTheAllyItJustFelled()
        {
            var b = Awake(new Boss(2, 9, 0, 0, 5, Bars(Gimmick.Bats, Gimmick.Bats), At(4, 5), null), new[] { P("parcher", 4, 5), P("knight", 4, 6) }, upgrades: new[] { "parcher_rng" });
            b.EndTurn();
            Assert.AreEqual(1, b.BarsLeft, "the arrow of spite emptied a bar");
            Assert.AreEqual(b.Units.Count(), b.Units.Select(u => u.Pos).Distinct().Count());
        }

        [TestCase(Gimmick.Veil, 7)]
        [TestCase(Gimmick.Graves, 6)]
        public void ThePreviewOfAWalkUpBlowIsTheBlowThatLands(Gimmick gimmick, int row)
        {
            var b = Awake(Boss(60, Bars(gimmick), graves: At(4, 5)), new[] { P("sword", 4, row) });
            var (s, u, v) = (new BattleSession(b), On(b, 4, row), b.Vampire);
            s.Click(u.Pos);
            var shown = b.DamageParts(u, v, s.Approach(u, v).Value).damage;
            Assert.AreEqual((new Hex(4, row), 0), (u.Pos, u.MovedDist), "looking moves nobody");
            Assert.IsTrue(s.Order(v.Pos).Ok);
            Assert.AreEqual((5, 5), (shown, 60 - v.Hp));
        }

        [TestCase("....O....", 6, 2, 4)]
        [TestCase("....P....", 8, 6, 3)]
        public void APropHitsABossItDrivesOffOnlyOnce(string prop, int from, int perch, int hp)
        {
            var map = Enumerable.Repeat(".........", 11).ToArray();
            map[5] = prop;
            var b = Awake(Boss(hp, Bars(Gimmick.Bats, Gimmick.Bats), At(4, perch)), new[] { P(from == 8 ? "archer" : "knight", 4, from) }, map: map);
            Assert.IsTrue(b.Use(On(b, 4, from).Id, new Hex(4, 5)).Ok);
            Assert.AreEqual((new Hex(4, perch), hp, 1), (b.Vampire.Pos, b.Vampire.Hp, b.BarsLeft));
        }

        [Test]
        public void ABossDrivenOffByAPikeDoesNotStrikeFromWhereItLands()
        {
            var b = Awake(Boss(1, Bars(Gimmick.Bats, Gimmick.Bats), At(8, 1), mov: 3), new[] { P("pspear", 4, 9), P("knight", 8, 0) }, upgrades: new[] { "pspear_pike" });
            var knight = On(b, 8, 0);
            var hp = knight.Hp;
            for (var i = 0; i < 4 && b.BarsLeft == 2; i++) { hp = knight.Hp; b.EndTurn(); }
            Assert.AreEqual((1, hp), (b.BarsLeft, knight.Hp));
        }

        [Test]
        public void AFoeOnAPedestalDoesNotTakeTheBlowForTheBoss()
        {
            var map = Enumerable.Repeat(".........", 11).ToArray();
            map[2] = "...._....";
            var b = new Battle(new Stage("demo", new[] { "knight" }, 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), Boss(30, Bars(Gimmick.Proxy)), map,
                new[] { P(EnemyType.Vampire, 4, 4), new Placement("skeletonArcher", 4, 2, stance: Stance.Hold) }, new Placement[0]), null, new[] { P("knight", 4, 5) });
            b.Start();
            Assert.IsTrue(b.Perched(On(b, 4, 2)));
            Assert.AreEqual(b.Vampire, b.Struck(b.Vampire));
        }

        static Placement Holding(string kind, int col, int row) => new Placement(kind, col, row, 2, stance: Stance.Hold);

        [Test]
        public void ASweepBesideAProxyIsTheSameWhicheverOfTheTwoIsAimedAt()
        {
            SweepingKnight();
            int Taken(bool aimAtBoss)
            {
                var b = Awake(Boss(30, Bars(Gimmick.Proxy)), new[] { P("knight", 5, 4) }, new[] { Holding("deathKnight", 4, 5) });
                b.EndTurn();
                var (knight, minion) = (On(b, 5, 4), On(b, 4, 5));
                Assert.AreEqual(minion, b.Struck(b.Vampire));
                var aim = aimAtBoss ? b.Vampire : minion;
                return b.Damage(knight, aim) + b.AlsoHit(knight, aim).Where(x => x.unit == minion).Sum(x => x.damage);
            }
            Assert.AreEqual(Taken(false), Taken(true));
        }

        [Test]
        public void ABlowTakenForTheBossSaysWhomItWasMeantFor()
        {
            var b = Awake(Boss(30, Bars(Gimmick.Proxy)), new[] { P("knight", 5, 4) }, new[] { Holding("deathKnight", 4, 5) });
            b.EndTurn();
            var (boss, took) = (b.Vampire, b.Struck(b.Vampire));
            Assert.AreNotEqual(boss, took);
            var hit = b.Attack(On(b, 5, 4).Id, boss.Id).Events.First(e => e.Kind == BattleEventKind.Hit);
            Assert.AreEqual((took.Id, boss.Id), (hit.UnitId, hit.AimedId));
        }

        [Test]
        public void ATrapThatEmptiesABarDoesNotSetItUpForThePike()
        {
            var b = Awake(Boss(3, Bars(Gimmick.Bats, Gimmick.Bats), At(4, 9), mov: 3), new[] { P("scout", 4, 1), P("pspear", 4, 10), P("pspear", 3, 0), P("pspear", 5, 0) }, upgrades: new[] { "pspear_pike" });
            Assert.IsTrue(b.SetTrap(On(b, 4, 1).Id, new Hex(4, 2)).Ok);
            var pos = b.Vampire.Pos;
            Assert.AreEqual(Home, pos);
            foreach (var h in b.Board.Neighbors(new Hex(4, 4)).Where(h => b.TrapAt(h) == null)) b.Board.Heap(h);
            b.Board.Open(new Hex(4, 3));
            b.EndTurn();
            Assert.AreEqual((new Hex(4, 9), 3), (b.Vampire.Pos, b.Vampire.Hp));
        }

        [Test]
        public void AnOpenGraveCutsDamageUntilSomeoneStandsOnItOrItIsHeaped()
        {
            var b = Awake(Boss(60, Bars(Gimmick.Graves), graves: At(4, 7, 4, 1)), new[] { P("sword", 4, 5), P("knight", 4, 6), P("gravedigger", 4, 0) });
            var (v, sword) = (b.Vampire, On(b, 4, 5));
            Assert.AreEqual(1, b.Damage(sword, v), "5 - 2 - 2");
            Assert.IsTrue(b.Move(On(b, 4, 6).Id, new Hex(4, 7)).Ok);
            Assert.AreEqual(3, b.Damage(sword, v));
            Assert.IsTrue(Tagged(b, sword, "tag.graves"));
            Assert.IsTrue(b.HeapMound(On(b, 4, 0).Id, new Hex(4, 1)).Ok);
            Assert.AreEqual(5, b.Damage(sword, v));
        }

        [Test]
        public void ABurrowOnAShutGraveSendsNothingAndOwesNothing()
        {
            var burrow = new[] { new Placement("skeleton", 0, 9, 2, every: 1) };
            var b = Awake(Boss(60, Bars(Gimmick.Graves), graves: At(0, 9)), new[] { P("knight", 0, 9) }, burrow);
            int Came() => b.EndTurn().Events.Count(e => e.Kind == BattleEventKind.Arrived);
            Assert.AreEqual(0, Came());
            Assert.AreEqual(0, Came());
            Assert.IsTrue(b.Move(b.Allies.Single().Id, new Hex(2, 9)).Ok);
            Assert.AreEqual(1, Came(), "one, not the three it was due");
        }

        [Test]
        public void TheVeilStopsShotsFromThreeHexesUnlessTheBossIsLit()
        {
            var allies = new[] { P("archer", 4, 7), P("archer", 4, 6), P("knight", 4, 5) };
            var dark = Awake(Boss(60, Bars(Gimmick.Veil)), allies);
            Assert.AreEqual((1, 3, 2), (dark.Damage(On(dark, 4, 7), dark.Vampire), dark.Damage(On(dark, 4, 6), dark.Vampire), dark.Damage(On(dark, 4, 5), dark.Vampire)));
            Assert.IsTrue(Tagged(dark, On(dark, 4, 7), "tag.veil"));
            var map = Enumerable.Repeat(".........", 11).ToArray();
            map[3] = "....T....";
            var lit = Awake(Boss(60, Bars(Gimmick.Veil)), allies, map: map);
            Assert.AreEqual(3, lit.Damage(On(lit, 4, 7), lit.Vampire));
        }

        [Test]
        public void TheNearestMinionIsHurtByWhatTheBossWouldTake()
        {
            var late = new[] { new Placement("skeletonHeavy", 4, 2, 2, stance: Stance.Hold), new Placement("skeleton", 4, 3, 2, stance: Stance.Hold), new Placement("skeletonHeavy", 4, 1, 2, stance: Stance.Hold) };
            var b = Awake(Boss(60, Bars(Gimmick.Proxy)), new[] { P("knight", 4, 5), P("sword", 5, 4), P("sword", 3, 4), P("sword", 3, 3) }, late);
            b.EndTurn();
            var (v, near, next, far, moon) = (b.Vampire, On(b, 4, 3), On(b, 4, 2), On(b, 4, 1), b.Moon);
            Hit(b, On(b, 4, 5));
            Assert.AreEqual((60, 2), (v.Hp, near.Hp), "hurt by the knight's 2, not felled");
            Hit(b, On(b, 5, 4));
            Assert.AreEqual((60, moon + 1), (v.Hp, b.Moon), "a proxy's death fills the moon");
            Assert.IsNull(b.Find(near.Id));
            Hit(b, On(b, 3, 4));
            Assert.AreEqual((60, 1), (v.Hp, next.Hp), "the boss's defence 0 counts, not the minion's 1");
            Hit(b, On(b, 3, 3));
            b.EndTurn();
            Hit(b, On(b, 3, 4));
            Assert.AreEqual((55, 6), (v.Hp, far.Hp), "three hexes away is too far to stand in");
        }

        [Test]
        public void TheDanceTradesPlacesOnceATurnWithTheFarthestAlly()
        {
            var b = Awake(Boss(60, Bars(Gimmick.Dance)), new[] { P("archer", 4, 7), P("archer", 4, 6), P("knight", 4, 10) });
            var (v, first, second, far) = (b.Vampire, On(b, 4, 7), On(b, 4, 6), On(b, 4, 10));
            Assert.AreEqual(far, b.DancePartner);
            Hit(b, first);
            Assert.AreEqual((new Hex(4, 10), Home), (v.Pos, far.Pos));
            Assert.AreEqual(far.Mov, far.MovLeft);
            Assert.IsNull(b.DancePartner);
            Assert.IsTrue(b.Move(second.Id, b.Reach(second).Keys.First(h => b.InRange(second, h, v.Pos))).Ok);
            Hit(b, second);
            Assert.AreEqual(new Hex(4, 10), v.Pos, "once a turn");
            b.EndTurn();
            Assert.IsNotNull(b.DancePartner);
        }

        [Test]
        public void TheCountChangesGimmickWithEveryBarAndForksCarryIt()
        {
            var b = Awake(Boss(5, Bars(Gimmick.Proxy, Gimmick.Veil, Gimmick.Shield), At(4, 9, 4, 4)), new[] { P("sword", 4, 5), P("sword", 4, 8), P("knight", 0, 0) });
            var v = b.Vampire;
            Assert.AreEqual(Gimmick.Proxy, b.Gimmick);
            Hit(b, On(b, 4, 5));
            Assert.AreEqual((Gimmick.Veil, new Hex(4, 9)), (b.Gimmick, v.Pos));
            var fork = b.Fork();
            Assert.AreEqual(b.Snapshot(m => ""), fork.Snapshot(m => ""));
            fork.EndTurn();
            b.EndTurn();
            Assert.AreEqual(b.Snapshot(m => ""), fork.Snapshot(m => ""));
            Assert.IsNull(v.Facing);
            Hit(b, On(b, 4, 8));
            Assert.AreEqual((Gimmick.Shield, Home), (b.Gimmick, v.Pos));
            b.EndTurn();
            Assert.IsNotNull(v.Facing);
        }

        [Test]
        public void WithOneOfTwoMarksCutTheVampireFeedsOnTheOtherAndStillActs()
        {
            var b = OverhaulPilotTests.Marked(4, bossMov: 3);
            Assert.AreEqual(2, b.Marks.Count);
            var (v, cut) = (b.Vampire, b.Find(b.Marks[1]));
            // A shot at the next hex is halved, so the archers step back first.
            foreach (var u in b.Allies.Where(u => u != cut && u.Type == "archer").ToList())
            {
                b.Move(u.Id, b.Reach(u).Keys.First(h => Hex.Distance(h, cut.Pos) == 2));
                b.Execute(u.Id, cut.Id);
            }
            Assert.IsNull(b.Find(cut.Id));
            var (hp, drained, bitten) = (v.Hp, b.Stats.Drained, b.EatTarget);
            var events = b.EndTurn().Events;
            Assert.AreEqual((hp + 5, drained + 1, 0), (v.Hp, b.Stats.Drained, b.Marks.Count));
            Assert.IsTrue(events.Any(e => e.Kind == BattleEventKind.Walk && e.UnitId == v.Id || e.Kind == BattleEventKind.Hit && e.OtherId == v.Id && e.UnitId != bitten), "it does not rest");
        }

        [Test]
        public void PerchesAndGravesThatDoNotFitAreReported()
        {
            string[] Problems(Boss boss)
            {
                var d = GameData.Current;
                var s = new Stage("s1", new[] { "pspear" }, 1, 0, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), boss,
                    new[] { "...", ".#.", "ddd" }, new[] { P(EnemyType.Vampire, 0, 0) }, new Placement[0]);
                return new DataSet(d.Rules, d.Types, d.Upgrades, d.Minions, new[] { s }).Validate().Where(p => p.Contains("무덤") || p.Contains("물러날")).ToArray();
            }
            Assert.IsEmpty(Problems(Boss(5, Bars(Gimmick.Bats, Gimmick.Bats), At(2, 0))));
            Assert.IsEmpty(Problems(Boss(5, Bars(Gimmick.Graves, Gimmick.Graves), graves: At(2, 0))));
            Assert.AreEqual(1, Problems(Boss(5, Bars(Gimmick.Dance, Gimmick.Dance), At(2, 0, 1, 0))).Length, "one perch a bar but the last");
            Assert.AreEqual(1, Problems(Boss(5, Bars(Gimmick.Bats, Gimmick.Bats))).Length, "bats need a perch");
            Assert.AreEqual(1, Problems(Boss(5, Bars(Gimmick.Graves))).Length, "graves need a grave");
            Assert.AreEqual(2, Problems(Boss(5, Bars(Gimmick.Graves), graves: At(1, 1, 9, 9))).Length, "a wall, off the board");
            Assert.AreEqual(1, Problems(Boss(5, Bars(Gimmick.Graves, Gimmick.Graves), At(2, 0), At(2, 0))).Length, "a perch on a grave");
        }
    }
}
