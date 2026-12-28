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
        public void TheStagesSilverPaysForTheShotsAndNotForTheUnits()
        {
            var b = Fight(new[] { P("crossbow", 4, 6), P("bell", 8, 10) }, silver: 1, wake: false);
            var (x, v) = (On(b, 4, 6), b.Vampire);
            Assert.AreEqual(1, b.Silver, "two silver units fielded, none spent");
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
        public void ABellReachesAnAllyThatActedInPlaceAndMayActAgain()
        {
            var b = Fight(new[] { P("gravedigger", 0, 0), P("bell", 0, 2) }, new[] { P(EnemyType.Corpse, 0, 1) }, upgrades: new[] { "gravedigger_twice" }, wake: false);
            var (digger, ringer) = (On(b, 0, 0), On(b, 0, 2));
            Assert.IsFalse(b.CanSilver(ringer, digger));
            Assert.IsTrue(b.Bury(digger.Id, b.CorpseAt(new Hex(0, 1)).Id).Ok);
            Assert.AreEqual((0, false, 0), (digger.MovedDist, digger.Acted, digger.MovLeft), "it buried where it stood and has one more action, but no step");
            Assert.IsTrue(b.UseSilver(ringer.Id, digger.Id).Ok);
            Assert.AreEqual(digger.Mov, digger.MovLeft);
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
        public void AChainTradesPlacesWithOneFoeForSilverAlone()
        {
            // Walls in column 3 hide the skeleton at 2,7; the one on the gap at 6,8 is perched.
            var map = Open.ToArray();
            map[6] = "...#.....";
            map[7] = "...#.....";
            map[8] = "......_..";
            var b = Fight(new[] { P("inquisitor", 4, 8), P("archer", 0, 10) }, new[] { P("skeleton", 6, 6), P("skeleton", 7, 5), P("skeleton", 2, 7), P("skeleton", 6, 8, Stance.Hold) }, wake: false, map: map);
            var (q, foe, far, hidden, perched) = (On(b, 4, 8), On(b, 6, 6), On(b, 7, 5), On(b, 2, 7), On(b, 6, 8));
            Assert.IsTrue(b.Move(q.Id, new Hex(4, 7)).Ok);
            Assert.AreEqual((3, 2, 2, 3), (Hex.Distance(q.Pos, b.Vampire.Pos), Hex.Distance(q.Pos, hidden.Pos), Hex.Distance(q.Pos, perched.Pos), Hex.Distance(q.Pos, far.Pos)));
            Assert.AreEqual((false, false, false, true, true), (b.CanSilver(q, b.Vampire), b.CanSilver(q, hidden), b.CanSilver(q, perched), b.CanSilver(q, foe), b.CanSilver(q, far)), "asleep, behind a wall, on a perch");
            var (hp, silver) = (foe.Hp, b.Silver);
            var pulled = b.UseSilver(q.Id, foe.Id).Events.First(e => e.Kind == BattleEventKind.Popup);
            Assert.AreEqual((foe.Id, q.Id), (pulled.UnitId, pulled.OtherId));
            Assert.AreEqual((new Hex(6, 6), new Hex(4, 7), hp, silver - 1), (q.Pos, foe.Pos, foe.Hp, b.Silver));
            Assert.AreEqual((false, false, 2), (q.Acted, q.Moved, q.MovLeft), "the step it took still counts, and nothing else");
            Assert.IsTrue(b.Move(q.Id, new Hex(5, 6)).Ok);
            Assert.IsTrue(b.Attack(q.Id, foe.Id).Ok);
            Assert.IsTrue(b.CanSilver(q, far), "after its action as well");
        }

        [Test]
        public void ALongChainReachesFourHexes()
        {
            bool Reaches(params string[] up)
            {
                var b = Fight(new[] { P("inquisitor", 4, 8) }, upgrades: up);
                return b.CanSilver(On(b, 4, 8), b.Vampire);
            }
            Assert.AreEqual((false, true), (Reaches(), Reaches("inquisitor_ward")));
        }

        // Nobody walks and nobody is struck, so what waits for a step or a wound keeps waiting.
        [Test]
        public void ATradeIsNeitherAWalkNorABlow()
        {
            var b = Fight(new[] { P("inquisitor", 4, 9), P("scout", 5, 8), P("pspear", 3, 8) }, new[]
            {
                new Placement("skeleton", 4, 6, stance: Stance.Guard, alert: 0, group: "a", horn: "b"),
                new Placement("skeleton", 8, 0, stance: Stance.Guard, alert: 0, group: "a"),
                new Placement("skeleton", 0, 0, stance: Stance.Guard, alert: 0, group: "b"),
            }, wake: false, upgrades: new[] { "pspear_pike" });
            var (q, horn, mate) = (On(b, 4, 9), On(b, 4, 6), On(b, 8, 0));
            Assert.IsTrue(b.SetTrap(On(b, 5, 8).Id, new Hex(4, 8)).Ok);
            Assert.IsTrue(b.Move(q.Id, new Hex(4, 8)).Ok);
            Assert.IsTrue(b.UseSilver(q.Id, horn.Id).Ok);
            Assert.AreEqual((new Hex(4, 8), horn.MaxHp, 1, Stance.Guard, Stance.Guard), (horn.Pos, horn.Hp, b.Traps.Count, horn.Stance, mate.Stance));
        }

        [Test]
        public void AShieldedBossKeepsLookingTheSameWayWhereverItIsPulled()
        {
            // An even column to an odd one: south-east is 1,0 from the first and 1,1 from the second.
            var b = Fight(new[] { P("inquisitor", 5, 6), P("archer", 6, 5) }, boss: Boss(bars: new[] { Gimmick.Shield }));
            Assert.AreEqual(new Hex(5, 4), b.Vampire.Facing);
            Assert.IsTrue(b.UseSilver(On(b, 5, 6).Id, b.Vampire.Id).Ok);
            Assert.AreEqual(new Hex(5, 6), b.Vampire.Pos);
            Assert.AreEqual(new Hex(6, 7), b.Vampire.Facing);
        }

        // Every edge, pulled out and put back.
        [TestCase(4, 3)]
        [TestCase(5, 3)]
        [TestCase(5, 4)]
        [TestCase(4, 5)]
        [TestCase(3, 4)]
        [TestCase(3, 3)]
        public void AShieldKeepsItsEdgeThereAndBack(int col, int row)
        {
            var b = Fight(new[] { P("inquisitor", 5, 6), P("archer", col, row) }, boss: Boss(bars: new[] { Gimmick.Shield }));
            int Edge() => b.Vampire.Pos.AllNeighbors().ToList().IndexOf(b.Vampire.Facing.Value);
            var edge = Edge();
            Assert.AreEqual(new Hex(col, row), b.Vampire.Facing);
            for (var i = 0; i < 2; i++)
            {
                Assert.IsTrue(b.UseSilver(b.Allies.First(u => u.Type == "inquisitor").Id, b.Vampire.Id).Ok);
                Assert.AreEqual(edge, Edge());
            }
        }

        // docs/systems/full-moon.md: the chain moves the boss and stops neither the mark nor the bite.
        [TestCase(false)]
        [TestCase(true)]
        public void AVampirePulledAwayStillMarksAndBites(bool marked)
        {
            FullMoonAtOnce();
            var b = Fight(new[] { P("inquisitor", 4, 7), P("sword", 0, 9) });
            var (q, v) = (On(b, 4, 7), b.Vampire);
            if (marked) b.EndTurn();
            Assert.AreEqual(marked ? 1 : 0, b.Marks.Count);
            Assert.IsTrue(b.UseSilver(q.Id, v.Id).Ok);
            var drained = b.Stats.Drained;
            b.EndTurn();
            Assert.AreEqual(marked ? (0, drained + 1) : (1, drained), (b.Marks.Count, b.Stats.Drained));
        }

        [Test]
        public void ATradeStepsOnTheMarkedHexItLandsOn()
        {
            var camp = new[] { new Hex(4, 6) };
            var b = new Battle(new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 9, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), Boss(), Open,
                new[] { P(EnemyType.Vampire, 4, 0), P("skeleton", 4, 6) }, new Placement[0], triggers: new[] { new Trigger("camp", TriggerKind.Reach, 0, camp) },
                reinforcements: new[] { new Reinforcement("camp", 2, 1, camp) }), null, new[] { P("inquisitor", 4, 9) });
            Assert.IsTrue(b.Start().Ok);
            Assert.IsFalse(b.Fired("camp"));
            Assert.IsTrue(b.UseSilver(On(b, 4, 9).Id, On(b, 4, 6).Id).Ok);
            Assert.IsTrue(b.Fired("camp"));
        }

        // docs/systems/goals.md 2: a foe on a hold hex loses the battle on the spot.
        [Test]
        public void AChainIsNotThrownFromAHoldHex()
        {
            var b = new Battle(new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 9, 0, Goal.Defense, new Bonus(BonusType.NoEat, 0, 0), Boss(), Open,
                new[] { P(EnemyType.Vampire, 4, 0), P("skeleton", 4, 6, Stance.Hold) }, new Placement[0], spots: new[] { new Hex(4, 8) }, hold: 9), null, new[] { P("inquisitor", 4, 8) });
            Assert.IsTrue(b.Start().Ok);
            var (q, foe) = (On(b, 4, 8), On(b, 4, 6));
            Assert.IsFalse(b.CanSilver(q, foe));
            Assert.IsTrue(b.Move(q.Id, new Hex(4, 7)).Ok);
            Assert.IsTrue(b.CanSilver(q, foe));
            var s = new BattleSession(b);
            s.Click(q.Pos);
            Assert.IsEmpty(s.ChainFrom(new Hex(4, 8)), "the preview asks the hex it would stand on");
        }

        // docs/ui/battle-hud.md 3-7 15
        [Test]
        public void AimingAChainShowsTheTwoHexesThatTrade()
        {
            var b = Fight(new[] { P("inquisitor", 4, 9) }, new[] { P("skeleton", 4, 6, Stance.Hold), P("skeleton", 0, 0, Stance.Hold) }, wake: false);
            var s = new BattleSession(b);
            var foe = new Hex(4, 6);
            s.Click(new Hex(4, 9));
            Assert.IsNull(s.TradeAt(foe), "the slot is off");
            s.Toggle(SelectMode.Silver);
            Assert.AreEqual((new Hex(4, 9), foe), s.TradeAt(foe));
            Assert.IsNull(s.TradeAt(new Hex(0, 0)), "out of reach");
            Assert.IsNull(s.TradeAt(null));
            s.Click(foe);
            Assert.AreEqual(("inquisitor", Side.Enemy, SelectMode.None), (On(b, 4, 6).Type, On(b, 4, 9).Side, s.Mode));
        }

        [Test]
        public void HoveringAStepShowsWhomAChainWouldReachFromIt()
        {
            var map = Open.ToArray();
            map[6] = map[7] = "...#.....";
            var b = Fight(new[] { P("inquisitor", 4, 8), P("sword", 8, 10) }, new[] { P("skeleton", 2, 7, Stance.Hold), P("skeleton", 0, 8, Stance.Hold) }, wake: false, map: map);
            var s = new BattleSession(b);
            var (foe, far, blind, clear) = (new Hex(2, 7), new Hex(0, 8), new Hex(4, 7), new Hex(3, 8));
            Assert.IsEmpty(s.ChainFrom(clear), "nobody is picked");
            s.Click(new Hex(4, 8));
            Assert.AreEqual((2, 2, 4, 3), (Hex.Distance(blind, foe), Hex.Distance(clear, foe), Hex.Distance(new Hex(4, 8), far), Hex.Distance(clear, far)));
            Assert.IsEmpty(s.ChainFrom(blind), "the wall hides it from there");
            CollectionAssert.AreEquivalent(new[] { foe, far }, s.ChainFrom(clear));
            Assert.IsEmpty(s.ChainFrom(foe), "not a step");
            s.Click(new Hex(8, 10));
            Assert.IsEmpty(s.ChainFrom(new Hex(7, 9)), "a swordsman throws no chain");
            var poor = new BattleSession(Fight(new[] { P("inquisitor", 4, 8) }, new[] { P("skeleton", 4, 5, Stance.Hold) }, silver: 0, wake: false));
            poor.Click(new Hex(4, 8));
            Assert.IsEmpty(poor.ChainFrom(new Hex(4, 7)), "no silver left");
        }

        [Test]
        public void SilverGoesIntoForksAndSaves()
        {
            string Shot(Battle x) => x.Snapshot(m => m.ToString());
            var b = Fight(new[] { P("inquisitor", 4, 5), P("sword", 4, 6), P("bell", 4, 7) });
            Assert.IsFalse(b.CanSilver(On(b, 4, 5), On(b, 4, 6)), "a friend is not pulled");
            var bot = b.Fork();
            bot.UseSilver(On(bot, 4, 5).Id, bot.Vampire.Id);
            Assert.AreEqual(new Hex(4, 5), bot.Vampire.Pos);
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

        // docs/ui/battle-hud.md 3-4 10
        [Test]
        public void ARingerKeepsThePickWhileItCanStillRing()
        {
            var b = Fight(new[] { P("bell", 4, 8), P("knight", 4, 9), P("knight", 6, 8) }, silver: 2, wake: false);
            var s = new BattleSession(b);
            var (bell, one, two) = (On(b, 4, 8), On(b, 4, 9), On(b, 6, 8));
            s.Click(bell.Pos);
            b.Wait(one.Id);
            b.Wait(two.Id);
            s.Wait();
            Assert.AreEqual(bell.Id, s.Selected);

            s.Toggle(SelectMode.Silver);
            Assert.AreEqual("hint.bell", s.Hint.Key);
            Assert.IsNull(s.TradeAt(one.Pos), "a bell trades no places");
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

        // docs/ui/battle-hud.md 3-4 10: the bolt aims as a shot does, only at vampires and spawn, and never walks.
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
    }
}
