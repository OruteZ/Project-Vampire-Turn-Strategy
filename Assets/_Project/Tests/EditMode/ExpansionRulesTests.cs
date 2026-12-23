using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;
using VampireSpawn.Game;

namespace VampireSpawn.Tests
{
    // #99 rules: docs/content/units.md 3, docs/systems/ai.md 2 and 5, docs/systems/progression.md 5-17.
    public class ExpansionRulesTests : RuleTest
    {
        static readonly string[] Open = Enumerable.Repeat(".......", 7).ToArray();

        static Stage Field(Placement[] enemies, int bossAtk = 1, int bossMov = 0, int heal = 0, string[] map = null) =>
            new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, bossAtk, 0, bossMov, heal), map ?? Open, enemies, new Placement[0]);

        static Placement P(string kind, int col, int row) => new Placement(kind, col, row);

        static Hex At(int col, int row) => new Hex(col, row);

        static Unit Ally(Battle b, int col, int row) => b.UnitAt(At(col, row));

        static void Rules(int moonMax, int moonWake)
        {
            var d = GameData.Current;
            GameData.Use(new DataSet(new RuleSet(d.Rules.DrainHeal, moonMax, moonWake, d.Rules.MendRange), d.Types, d.Upgrades, d.Minions, d.Stages));
        }

        // A neighbour of h, and a hex next to that neighbour but two away from h.
        static (Hex near, Hex beyond) Line(Hex h)
        {
            var board = new Board(Open);
            var near = board.Neighbors(h).First(n => board.InBounds(n));
            var beyond = board.Neighbors(near).First(n => board.InBounds(n) && Hex.Distance(n, h) == 2);
            return (near, beyond);
        }

        // #181: docs/content/units.md 3-3 창벽.
        [Test]
        public void PikeWallsDoNotStack()
        {
            var map = Open.ToArray();
            map[2] = "..#.#..";
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 3, 1) }, map: map), new[] { "pspear_pike" },
                new[] { P("pspear", 2, 3), P("pspear", 4, 3) });
            var skeleton = b.Enemies.First(e => e.Kind == "skeleton");
            b.Start();
            b.EndTurn();
            Assert.AreEqual(At(3, 2), skeleton.Pos, "the one open hex next to both spearmen");
            Assert.AreEqual(skeleton.MaxHp - 1, skeleton.Hp, "two pike walls, one jab");
        }

        [Test]
        public void AnOfferingIsMarkedBeforeAnAllyAtTheSameDistance()
        {
            Rules(moonMax: 0, moonWake: 0);
            Battle Marked(params string[] up)
            {
                var b = new Battle(Field(new[] { P(EnemyType.Vampire, 3, 0) }), up, new[] { P("knight", 3, 2), P("pspear", 1, 1) });
                b.Start();
                b.EndTurn();
                b.EndTurn();
                return b;
            }
            var plain = Marked();
            Assert.AreEqual(Ally(plain, 3, 2).Id, plain.EatTarget, "same distance: the bigger knight");
            var offered = Marked("pspear_formation");
            Assert.AreEqual(Ally(offered, 1, 1).Id, offered.EatTarget, "same distance: the offering");
        }

        // docs/content/units.md 3-3 원한의 화살
        [Test]
        public void ASpitefulArcherHurtsWhoStrikesItDownButNotWhoBitesIt()
        {
            Rules(moonMax: 0, moonWake: 0);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 3, 0) }, heal: 8), new[] { "parcher_rng" }, new[] { P("parcher", 3, 6) });
            b.Start();
            for (var i = 0; i < 3; i++) b.EndTurn();
            Assert.AreEqual(1, b.Stats.Drained);
            Assert.AreEqual(38, b.Vampire.Hp, "the bite costs the vampire nothing");

            b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6), P(EnemyType.Spawn, 3, 1) }), new[] { "parcher_rng" }, new[] { P("parcher", 3, 2), P("knight", 0, 6) });
            var spawn = b.Enemies.First(e => e.Role == Role.Spawn);
            var archer = Ally(b, 3, 2);
            b.Start();
            for (var i = 0; i < 9 && b.Units.Contains(archer); i++) b.EndTurn();
            Assert.IsFalse(b.Units.Contains(archer));
            Assert.AreEqual(spawn.MaxHp - Battle.SpiteDamage, spawn.Hp);
        }

        [Test]
        public void RangedMinionShootsFromWhereItStands()
        {
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6), P("skeletonArcher", 3, 1) }), null, new[] { P("knight", 3, 3) });
            var archer = b.Enemies.First(e => e.Kind == "skeletonArcher");
            var knight = Ally(b, 3, 3);
            Assert.AreEqual(2, Hex.Distance(archer.Pos, knight.Pos));
            Assert.AreEqual(GameData.Minion("skeletonArcher").Rng, archer.Rng, "range comes from the data");
            b.Start();
            var hp = knight.Hp;
            b.EndTurn();
            Assert.AreEqual(At(3, 1), archer.Pos, "in reach, so it does not move");
            Assert.AreEqual(hp - b.Damage(archer, knight), knight.Hp);
        }

        [Test]
        public void HolyWaterIsMarkedOnlyWhenNoOneElseIsLeft()
        {
            Rules(moonMax: 0, moonWake: 0);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 3, 0) }), new[] { "hunter_ward" }, new[] { P("hunter", 3, 2), P("pspear", 3, 6) });
            var hunter = Ally(b, 3, 2);
            b.Start();
            b.EndTurn();
            Assert.IsNull(b.EatTarget, "the phase it wakes it does nothing");
            b.EndTurn();
            Assert.AreEqual(Ally(b, 3, 6).Id, b.EatTarget, "the far spearman, not the warded hunter next to the vampire");
            b.EndTurn();
            Assert.IsNull(b.UnitAt(At(3, 6)), "bitten six hexes away");
            b.EndTurn();
            Assert.AreEqual(hunter.Id, b.EatTarget, "no one else is left");
        }

        // docs/systems/full-moon.md 4, 5
        [Test]
        public void MarkingPlaysOnceAfterTheVampireMovesAndNeverDuringTheWakeOrBite()
        {
            Rules(moonMax: 0, moonWake: 0);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 3, 0) }, bossMov: 2), null, new[] { P("parcher", 3, 3) });
            var vampire = b.Vampire;
            var prey = Ally(b, 3, 3);
            b.Start();
            Assert.IsFalse(b.EndTurn().Events.Any(e => e.Kind == BattleEventKind.PreyMarked));
            var events = BattleEvent.MovesFirst(b.EndTurn().Events);
            var mark = events.Single(e => e.Kind == BattleEventKind.PreyMarked);
            Assert.AreEqual(prey.Id, mark.UnitId);
            Assert.AreEqual(vampire.Id, mark.OtherId);
            var walk = events.FindIndex(e => e.Kind == BattleEventKind.Walk && e.UnitId == vampire.Id);
            Assert.GreaterOrEqual(walk, 0);
            Assert.Less(walk, events.IndexOf(mark));
            Assert.Less(events.IndexOf(mark), events.FindIndex(e => e.Kind == BattleEventKind.Banner && e.BannerKind == BannerKind.PlayerTurn));
            Assert.IsFalse(events.Any(e => e.Kind == BattleEventKind.Hit));
            var bite = b.EndTurn().Events;
            Assert.IsFalse(bite.Any(e => e.Kind == BattleEventKind.PreyMarked));
            Assert.IsTrue(bite.Any(e => e.Kind == BattleEventKind.Hit && e.UnitId == prey.Id));
        }

        [Test]
        public void TheMarkedAllyIsBittenEvenInTheLightAndFeedsTheVampirePastItsMaxHp()
        {
            Rules(moonMax: 0, moonWake: 0);
            var map = Open.ToArray();
            map[6] = "...S...";
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 3, 0) }, heal: 8, map: map), null, new[] { P("pspear", 3, 5) });
            b.Start();
            b.EndTurn();
            b.EndTurn();
            var prey = Ally(b, 3, 5);
            Assert.AreEqual(prey.Id, b.EatTarget);
            Assert.IsTrue(b.Move(prey.Id, At(3, 6)).Ok);
            Assert.IsTrue(b.Board.Lit(At(3, 6)), "walks into the light after it is marked");
            var v = b.Vampire;
            b.EndTurn();
            Assert.AreEqual(1, b.Stats.Drained);
            Assert.AreEqual(Role.Spawn, b.UnitAt(At(3, 6))?.Role, "a bitten ally rises even in the light");
            Assert.AreEqual(38, v.Hp, "blood over full health is kept");
            Assert.AreEqual(38, v.MaxHp);
        }

        // docs/systems/full-moon.md 4, 7
        [Test]
        public void TheVampireMarksInPlaceOfItsAttackAndActsOnWhenItsPreyIsAlreadyDead()
        {
            Rules(moonMax: 0, moonWake: 0);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 3, 0) }, bossMov: 2, heal: 8), null, new[] { P("parcher", 3, 3), P("sword", 3, 4) });
            var archer = Ally(b, 3, 3);
            var sword = Ally(b, 3, 4);
            var v = b.Vampire;
            b.Start();
            b.EndTurn();
            b.EndTurn();
            Assert.AreEqual(1, Hex.Distance(v.Pos, archer.Pos), "it walks up as usual");
            Assert.AreEqual(archer.MaxHp, archer.Hp, "and marks in place of its attack");
            Assert.AreEqual(archer.Id, b.EatTarget, "the nearest ally out of the light");
            Assert.IsTrue(b.Execute(sword.Id, archer.Id).Ok);
            Assert.IsNull(b.UnitAt(At(3, 3)));
            Assert.IsNull(b.CorpseAt(At(3, 3)), "an ally felled by its own side leaves no body");
            b.EndTurn();
            Assert.AreEqual(0, b.Stats.Drained);
            Assert.AreEqual(30, v.Hp, "no blood, no healing");
            Assert.AreEqual(1, Hex.Distance(v.Pos, sword.Pos), "it does not rest that phase");
            Assert.AreEqual(sword.Id, b.EatTarget, "with a moon of 0 its next act is a mark again");
        }

        // docs/systems/full-moon.md 4, ai.md 5-1
        [Test]
        public void TheVampireMarksNoOneWhileEveryAllyStandsInTheLight()
        {
            Rules(moonMax: 0, moonWake: 0);
            var map = Open.ToArray();
            map[5] = "...T...";
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 3, 3) }, map: map), null, new[] { P("pspear", 3, 4), P("sword", 2, 5) });
            var spear = Ally(b, 3, 4);
            var sword = Ally(b, 2, 5);
            b.Start();
            b.EndTurn();
            Assert.IsTrue(b.Board.Lit(spear.Pos) && b.Board.Lit(sword.Pos));
            Assert.IsEmpty(b.Watched(), "no gaze while everyone is lit");
            b.EndTurn();
            Assert.IsNull(b.EatTarget, "every ally in the light: no mark");
            Assert.Less(spear.Hp, spear.MaxHp, "it attacks as usual instead");
            Assert.IsTrue(b.Move(sword.Id, At(1, 5)).Ok);
            Assert.IsFalse(b.Board.Lit(sword.Pos));
            Assert.AreEqual(sword.Id, b.Watched().Single().Id);
            b.EndTurn();
            Assert.AreEqual(sword.Id, b.EatTarget, "one steps out of the light and is marked");
        }

        // docs/ui/battle-hud.md 3-7 11: the gaze names the ally the vampire then marks, counted from where it will stand.
        [Test]
        public void TheGazeNamesTheAllyTheVampireMarksAfterItWalks()
        {
            Battle Woken(int moonMax)
            {
                Rules(moonMax, moonWake: 0);
                var w = new Battle(Field(new[] { P(EnemyType.Vampire, 3, 0) }, bossMov: 2), null, new[] { P("parcher", 3, 3), P("sword", 3, 4) });
                w.Start();
                w.EndTurn();
                return w;
            }
            Assert.IsEmpty(Woken(2).Watched(), "two deaths short of full: no gaze");
            var b = Woken(0);
            var v = b.Vampire;
            var (from, watched) = (v.Pos, b.Watched().Single());
            Assert.IsNotNull(watched);
            b.EndTurn();
            Assert.AreNotEqual(from, v.Pos, "it walked before marking");
            Assert.AreEqual(watched.Id, b.EatTarget);
            Assert.IsEmpty(b.Watched(), "no gaze once someone is marked");
        }

        // docs/systems/full-moon.md 2, 4
        [Test]
        public void OnlyDeathsFillTheMoonAndTheVampireMarksOnItsNextTurn()
        {
            Rules(moonMax: 1, moonWake: 0);
            var knightAt = At(3, 3);
            var skeletonAt = new Board(Open).Neighbors(knightAt).First();
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 0), new Placement("skeleton", skeletonAt.Col, skeletonAt.Row, stance: Stance.Hold) }),
                null, new[] { P("knight", knightAt.Col, knightAt.Row) });
            b.Start();
            b.EndTurn();
            b.EndTurn();
            Assert.AreEqual(0, b.Moon, "turns alone never fill it");
            Assert.IsFalse(b.Vampire.Asleep);
            Assert.IsNull(b.EatTarget);
            var knight = b.Allies.Single();
            for (var t = 0; b.Enemies.Any(e => e.Kind == "skeleton") && t < 20; t++)
            {
                Assert.IsTrue(b.Attack(knight.Id, b.Enemies.Single(e => e.Kind == "skeleton").Id).Ok);
                if (b.Enemies.Any(e => e.Kind == "skeleton")) b.EndTurn();
            }
            Assert.AreEqual(Phase.Player, b.Phase);
            Assert.AreEqual(1, b.Moon, "an enemy death fills it");
            Assert.IsNull(b.EatTarget, "no one is marked until the vampire's turn");
            Assert.IsTrue(b.MoonNext());
            b.EndTurn();
            Assert.AreEqual(knight.Id, b.EatTarget);
            Assert.AreEqual(1, b.Moon, "the moon stays full until the bite");
        }

        // A body is only ever laid by the stage now (docs/systems/spawn.md 5, #202); a skeleton's death fills the moon first.
        [Test]
        public void BuryingRemovesTheBodyAndLeavesTheMoon()
        {
            Rules(moonMax: 6, moonWake: 0);
            var victim = At(3, 3);
            var board = new Board(Open);
            var diggerAt = board.Neighbors(victim).First(board.InBounds);
            var swordAt = At(0, 6);
            var skeletonAt = board.Neighbors(swordAt).First(board.InBounds);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 0), P(EnemyType.Corpse, victim.Col, victim.Row), P("skeleton", skeletonAt.Col, skeletonAt.Row) }),
                new[] { "gravedigger_twice" }, new[] { P("sword", swordAt.Col, swordAt.Row), P("gravedigger", diggerAt.Col, diggerAt.Row) });
            var digger = Ally(b, diggerAt.Col, diggerAt.Row);
            b.Start();
            Assert.IsTrue(b.Attack(Ally(b, swordAt.Col, swordAt.Row).Id, b.Enemies.Single(e => e.Kind == "skeleton").Id).Ok);
            var corpse = b.CorpseAt(victim);
            Assert.IsNotNull(corpse);
            var moon = b.Moon;
            Assert.AreEqual(1, moon);
            var r = b.Bury(digger.Id, corpse.Id);
            Assert.IsTrue(r.Ok);
            Assert.IsNull(b.CorpseAt(victim));
            Assert.IsTrue(r.Events.Any(e => e.Kind == BattleEventKind.Buried));
            Assert.AreEqual(moon, b.Moon, "a burial is no death");
            Assert.IsFalse(digger.Acted, "all-night burial: one more action");
            Assert.IsTrue(b.Wait(digger.Id).Ok);
            b.EndTurn();
            Assert.AreEqual(0, b.Stats.Risen, "a buried body never rises");
        }

        [Test]
        public void TreatHealsAWoundedAllyInReachButNotItself()
        {
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 3, 2) }), null, new[] { P("knight", 3, 3), P("doctor", 3, 5) });
            var knight = Ally(b, 3, 3);
            var doctor = Ally(b, 3, 5);
            b.Start();
            b.EndTurn();
            Assert.Less(knight.Hp, knight.MaxHp, "the skeleton hit the knight");
            Assert.IsFalse(b.CanMend(doctor, doctor));
            var want = b.MendAmount(doctor, knight);
            var hp = knight.Hp;
            Assert.IsTrue(b.Mend(doctor.Id, knight.Id).Ok);
            Assert.AreEqual(hp + want, knight.Hp);
            Assert.IsTrue(doctor.Acted);
        }

        [Test]
        public void EveryUpgradeOfATypeCanBeBoughtAndOldSavesDropUnknownOnes()
        {
            var all = Campaign.Stages.Select(s => s.Id);
            var c = Campaign.Parse("{\"gold\":999,\"cleared\":{" + string.Join(",", all.Select(id => "\"" + id + "\":true")) + "},\"bonus\":{},\"ups\":{}}");
            var b = GameData.Branches("sword");
            foreach (var up in b) Assert.IsTrue(c.Buy(up.Id), up.Id);
            Assert.AreEqual(999 - b.Sum(u => u.Cost), c.Gold);
            Assert.IsFalse(c.Buy(b[0].Id), "not twice");
            var plain = Battle.Preview("sword", null); var full = Battle.Preview("sword", c.Upgrades);
            Assert.AreEqual(plain.Atk + b.Sum(u => u.Mod.Atk), full.Atk, "the three stack");

            var old = Campaign.Parse("{\"gold\":5,\"cleared\":{},\"bonus\":{},\"ups\":{\"" + b[2].Id + "\":true,\"" + b[1].Id + "\":true,\"gone_upgrade\":true}}");
            Assert.IsTrue(old.Repaired);
            CollectionAssert.AreEqual(new[] { b[2].Id, b[1].Id }, old.Upgrades, "both kept, unknown id dropped");
            Assert.AreEqual(5, old.Gold);
            Assert.IsFalse(Campaign.Parse(old.ToJson()).Repaired);
        }

        [Test]
        public void BossGoalIsWonOnceNoVampireIsLeft()
        {
            var b = new Battle(Field(new[] { P("skeleton", 3, 2) }), null, new[] { P("knight", 3, 3) });
            var knight = Ally(b, 3, 3);
            var skeleton = b.Enemies.Single();
            b.Start();
            for (var i = 0; i < 20 && b.Phase != Phase.Over; i++)
            {
                b.Attack(knight.Id, skeleton.Id);
                if (b.Phase != Phase.Over) b.EndTurn();
            }
            Assert.AreEqual(true, b.Won, "a stage whose only enemy is a minion is won when it falls");
        }

        [Test]
        public void BossGoalIsLostOnceNoAllyIsLeft()
        {
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 3, 2) }), null, new[] { P("pspear", 3, 3) });
            b.Start();
            for (var i = 0; i < 20 && b.Phase != Phase.Over; i++) b.EndTurn();
            Assert.AreEqual(false, b.Won, "the skeleton kills the lone spearman");
            Assert.IsNotNull(b.Vampire);
        }

        static Stage GoalStage(Goal g, Placement[] enemies, Hex[] spots, int hold = 0, EscortStats escort = null, Boss boss = null)
        {
            var s = Field(enemies);
            return new Stage(s.Id, s.Units, s.Pop, s.Silver, s.Reward, g, s.Bonus, boss ?? s.Boss, s.Map, s.Enemies, s.Sample, spots, hold, escort);
        }

        [Test]
        public void DefenceIsWonByHoldingAndLostOnceAnEnemyStandsOnTheSpot()
        {
            Rules(moonMax: 9, moonWake: 9);
            var held = new Battle(GoalStage(Goal.Defense, new[] { P(EnemyType.Vampire, 6, 6) }, new[] { At(0, 0) }, hold: 2), null, new[] { P("knight", 3, 3) });
            held.Start();
            held.EndTurn();
            Assert.IsNull(held.Won, "one turn held out of two");
            held.EndTurn();
            Assert.AreEqual(Ending.Held, held.Ending);
            Assert.AreEqual(true, held.Won);

            var lost = new Battle(GoalStage(Goal.Defense, new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 3, 2) }, new[] { At(3, 3) }, hold: 6),
                null, new[] { P("knight", 0, 6) });
            lost.Start();
            lost.EndTurn();
            Assert.AreEqual(At(3, 3), lost.Enemies.First(e => e.Kind == "skeleton").Pos, "the skeleton takes the spot before chasing the knight");
            Assert.AreEqual(Ending.Overrun, lost.Ending);
            Assert.AreEqual(false, lost.Won);
        }

        // docs/systems/goals.md 2-6, 5-3, 5-5
        [Test]
        public void EndingATurnThatCanLoseTheHoldIsAskedOnlyForAHexLeftThisTurnOrAPreyOnIt()
        {
            Rules(moonMax: 9, moonWake: 9);
            var b = new Battle(GoalStage(Goal.Defense, new[] { P(EnemyType.Vampire, 6, 6) }, new[] { At(3, 3), At(0, 0) }, hold: 2), null, new[] { P("knight", 3, 3) });
            var knight = Ally(b, 3, 3);
            b.Start();
            Assert.IsFalse(b.HoldLeft, "a hold hex that was open all along is not asked about");
            Assert.IsTrue(b.Move(knight.Id, At(3, 4)).Ok);
            Assert.IsTrue(b.HoldLeft);
            Assert.IsFalse(b.Log.Any(l => l.Text.Key == "log.lastTurn"));
            b.EndTurn();
            Assert.IsFalse(b.HoldLeft, "it was already open when this turn began");
            Assert.IsTrue(b.Log.Any(l => l.Text.Key == "log.lastTurn"), "turn 2 of 2");

            Rules(moonMax: 0, moonWake: 0);
            var m = new Battle(GoalStage(Goal.Defense, new[] { P(EnemyType.Vampire, 3, 2) }, new[] { At(3, 3) }, hold: 9, boss: new Boss(1, 1, 0, 0, 0)), null, new[] { P("sword", 3, 3) });
            m.Start();
            for (var i = 0; i < 3 && m.EatTarget == null; i++) { Assert.IsNull(m.HoldPrey); m.EndTurn(); }
            Assert.AreEqual(Ally(m, 3, 3).Id, m.HoldPrey?.Id);
            var slain = m.Fork();
            Assert.IsTrue(slain.Attack(m.HoldPrey.Id, slain.Vampire.Id).Ok);
            Assert.IsNull(slain.Vampire);
            Assert.AreEqual(0, slain.Marks.Count, "nobody is left to bite the prey");
            Assert.IsNull(slain.Ending, "a defense goes on");
            m.EndTurn();
            Assert.AreEqual(Ending.Overrun, m.Ending, "it rose on the hold hex");
            Assert.AreEqual("name.spawn", ((Message)m.EndLine.Args[1]).Key, "the loss names who stands there");
        }

        [Test]
        public void EscortWinsOnArrivalAndIsNeitherPlacedNorExecuted()
        {
            var b = new Battle(GoalStage(Goal.Escort, new[] { P(EnemyType.Vampire, 6, 6) }, new[] { At(3, 0) }, escort: new EscortStats(6, 0, 3, At(3, 3))),
                null, new[] { P("knight", 3, 4), P("pspear", 3, 3) });
            var escort = b.Escort;
            Assert.AreEqual(At(3, 3), escort.Pos);
            Assert.AreEqual(1, b.Allies.Count(), "the spearman on the escort's hex is dropped");
            Assert.IsFalse(b.Recall(escort.Id).Ok);
            b.Start();
            Assert.IsFalse(b.Execute(b.Allies.First().Id, escort.Id).Ok);
            Assert.IsTrue(b.Move(escort.Id, At(3, 0)).Ok);
            Assert.AreEqual(Ending.Arrived, b.Ending);
        }

        [Test]
        public void EscortFallingLosesAndAloneItDoesNotFight()
        {
            var fell = new Battle(GoalStage(Goal.Escort, new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 3, 2) }, new[] { At(0, 0) }, escort: new EscortStats(1, 0, 3, At(3, 3))),
                null, new[] { P("knight", 0, 6) });
            fell.Start();
            fell.EndTurn();
            Assert.AreEqual(Ending.EscortFell, fell.Ending, "an escort that can be killed is the first target");
            Assert.IsEmpty(fell.Corpses);

            var alone = new Battle(GoalStage(Goal.Escort, new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 0, 5) }, new[] { At(0, 0) }, escort: new EscortStats(9, 0, 3, At(3, 0))),
                null, new[] { P("pspear", 0, 6) });
            alone.Start();
            for (var i = 0; i < 20 && alone.Phase != Phase.Over; i++) alone.EndTurn();
            Assert.AreEqual(Ending.Wiped, alone.Ending);
            Assert.IsNotNull(alone.Escort);
        }

        // docs/content/units.md 3-1 비산.
        [Test]
        public void AlchemistFlaskSplashesTheOtherEnemiesNextToTheTarget()
        {
            var (near, beyond) = Line(At(3, 1));
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 3, 1), P("skeleton", near.Col, near.Row), P("skeleton", beyond.Col, beyond.Row) }),
                null, new[] { P("hunter", 3, 3) });
            b.Start();
            Unit Foe(Hex h) => b.UnitAt(h);
            var hp = Foe(near).Hp;
            var far = Foe(beyond).Hp;
            CollectionAssert.AreEqual(new[] { (Foe(near), Battle.SplashDamage) }, b.AlsoHit(Ally(b, 3, 3), Foe(At(3, 1))));
            Assert.IsTrue(b.Attack(Ally(b, 3, 3).Id, Foe(At(3, 1)).Id).Ok);
            Assert.AreEqual(hp - Battle.SplashDamage, Foe(near).Hp, "next to the target, armour ignored");
            Assert.AreEqual(far, Foe(beyond).Hp, "two away: untouched");
            Assert.IsTrue(b.Log.Any(l => Loc.Text(l.Text).Contains(Loc.T("tag.splash"))));
        }

        // docs/content/units.md 3-3 도발.
        [Test]
        public void AnEnemyThatCanReachAKnightStrikesOnlyTheKnight()
        {
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 3, 2) }), null, new[] { P("knight", 3, 3), P("sword", 2, 2) });
            b.Start();
            var sword = b.Allies.First(u => u.Type == "sword");
            b.EndTurn();
            Assert.AreEqual(sword.MaxHp, sword.Hp, "without the knight the skeleton would pick the frail sword");
            Assert.Less(b.Allies.First(u => u.Type == "knight").Hp, GameData.Type("knight").Hp);
        }

        [Test]
        public void EveryGoalHasAnObjectiveAndIsJudged()
        {
            foreach (Goal g in System.Enum.GetValues(typeof(Goal)))
            {
                var s = Field(new[] { P(EnemyType.Vampire, 6, 6), P("skeleton", 3, 2) });
                s = new Stage(s.Id, s.Units, s.Pop, s.Silver, s.Reward, g, s.Bonus, s.Boss, s.Map, s.Enemies, s.Sample);
                Assert.IsNotEmpty(Loc.Text(s.Objective), g.ToString());
                var b = new Battle(s, null, new[] { P("knight", 3, 3) });
                b.Start();
                Assert.DoesNotThrow(() => b.Move(b.Allies.First().Id, At(3, 4)), g + " judged after a move");
                Assert.DoesNotThrow(() => b.EndTurn(), g + " judged at the end of a turn");
            }
        }

        // docs/content/units.md 3-2 함정.
        [Test]
        public void ATrapHurtsAndStopsTheEnemyThatStepsOnIt()
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0),
                Enumerable.Repeat(".......", 7).ToArray(), new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 0) }, new Placement[0]);
            var b = new Battle(stage, null, new[] { new Placement("scout", 3, 4) });
            b.Start();
            var scout = b.Allies.Single();
            var s = b.Enemies.Single(e => e.Kind == "skeleton");
            Assert.IsTrue(b.SetTrap(scout.Id, new Hex(3, 3)).Ok);
            Assert.IsFalse(b.CanTrap(scout, new Hex(3, 5)), "laying a trap is the turn's action");
            b.EndTurn();
            b.EndTurn();
            Assert.AreEqual(new Hex(3, 3), s.Pos, "stopped on the trap");
            Assert.AreEqual(1, s.Hp, "skeleton 4 - trap 3");
            Assert.AreEqual(2, b.TrapsLeft(scout), "three traps a battle");
            Assert.AreEqual(scout.MaxHp, scout.Hp, "a trapped enemy does not attack that phase");
            Assert.AreEqual(0, b.Traps.Count, "a trap works once");
        }
    }
}
