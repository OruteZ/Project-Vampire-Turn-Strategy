using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;
using VampireSpawn.Game;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    // #113: docs/systems/hex-grid.md (rough ground) and docs/systems/waves.md (reinforcements).
    public class WavesTerrainTests : RuleTest
    {
        static readonly string[] Open = Enumerable.Repeat(".......", 7).ToArray();

        static Stage Field(Placement[] enemies, BonusType bonus = BonusType.AllMinions) => new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
            new Bonus(bonus, 0, 0), new Boss(30, 1, 0, 0, 0), Open, enemies, new Placement[0]);

        static Stage Staged(string[] map, Placement[] enemies, Trigger[] triggers, Door[] doors = null) => new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
            new Bonus(BonusType.AllMinions, 0, 0), new Boss(30, 1, 0, 0, 0), map, enemies, new Placement[0], triggers: triggers, doors: doors);

        // docs/systems/goals.md 1-2, 1-7
        [Test]
        public void AStageWithoutAVampireEndsOnlyOnItsOwnGoal()
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Defense, new Bonus(BonusType.NoEat, 0, 0), new Boss(1, 1, 0, 0, 0), Open,
                new[] { new Placement("skeleton", 6, 0, stance: Stance.Hold) }, new Placement[0], spots: new[] { new Hex(3, 6) }, hold: 2);
            Assert.IsFalse(stage.HasBoss);
            var b = new Battle(stage, null, new[] { new Placement("pspear", 3, 6) });
            b.Start();
            Assert.AreEqual(Phase.Player, b.Phase, "no vampire is not a win");
            b.EndTurn();
            b.EndTurn();
            Assert.AreEqual(Ending.Held, b.Ending);
        }

        [Test]
        public void KillingTheVampireDoesNotEndADefence()
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Defense, new Bonus(BonusType.NoEat, 0, 0), new Boss(1, 1, 0, 0, 0), Open,
                new[] { new Placement(EnemyType.Vampire, 3, 2), new Placement("skeleton", 6, 0, stance: Stance.Hold) }, new Placement[0], spots: new[] { new Hex(3, 6) }, hold: 9);
            GameData.Use(new DataSet(new RuleSet(GameData.Current.Rules.DrainHeal, 6, 0, 2), GameData.Types, GameData.Upgrades, GameData.Minions, GameData.Stages));
            var b = new Battle(stage, null, new[] { new Placement("knight", 3, 3), new Placement("pspear", 3, 6) });
            b.Start();
            b.EndTurn();
            var knight = b.Allies.First(a => a.Type == "knight");
            if (b.Vampire != null && Hex.Distance(knight.Pos, b.Vampire.Pos) == 1) b.Attack(knight.Id, b.Vampire.Id);
            Assert.IsNull(b.Vampire, "boss with 1 hp falls to the knight");
            Assert.IsNull(b.Ending, "the defence goes on");
        }

        [Test]
        public void AStageNeedsRoomForItsReinforcementsAndASampleThatSpendsItsPop()
        {
            string[] Problems(int cells, params Placement[] sample)
            {
                var camp = Enumerable.Range(0, cells).Select(c => new Hex(c, 0)).ToArray();
                var stage = new Stage("room", new[] { "pspear" }, 2, 0, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(5, 1, 0, 1, 1),
                    new[] { "....", "....", "dd.." }, new[] { new Placement(EnemyType.Vampire, 3, 1) }, sample,
                    triggers: new[] { new Trigger("camp", TriggerKind.Reach, 0, camp) }, reinforcements: new[] { new Reinforcement("camp", 2, 0, camp) });
                var d = GameData.Current;
                return new DataSet(d.Rules, d.Types, d.Upgrades, d.Minions, new[] { stage }).Validate().Where(p => p.Contains("아군 증원 칸") || p.Contains("예시 편성 인구")).ToArray();
            }
            var full = new[] { new Placement("pspear", 0, 2), new Placement("pspear", 1, 2) };
            Assert.IsEmpty(Problems(3, full));
            Assert.AreEqual(1, Problems(2, full).Length, "the caller stands on one of the cells");
            Assert.AreEqual(1, Problems(3, full[0]).Length, "the sample leaves pop unspent");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CrossingACampOnAWalkOrMeleeApproachCallsReinforcements(bool attack)
        {
            var camp = new Hex(3, 4);
            var stop = new Hex(3, 3);
            var other = new Hex(4, 4);
            var stage = new Stage("demo", new[] { "pspear" }, 1, 0, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), Open,
                new[] { new Placement(EnemyType.Vampire, 6, 0), new Placement("skeleton", 3, 2, stance: Stance.Hold), new Placement("skeleton", 0, 0, wave: "wave") },
                new[] { new Placement("pspear", 3, 5) },
                triggers: new[] { new Trigger("camp", TriggerKind.Reach, 0, new[] { camp }), new Trigger("other", TriggerKind.Reach, 0, new[] { other }),
                    new Trigger("wave", TriggerKind.Reach, 0, new[] { camp }), new Trigger("first", TriggerKind.Called, 0) },
                reinforcements: new[] { new Reinforcement("camp", 1, 0, new[] { camp }), new Reinforcement("other", 2, 0, new[] { other }) });
            var b = new Battle(stage);
            var marks = new BattleSession(b).Overlay();
            CollectionAssert.AreEquivalent(new[] { camp, other }, marks.Where(m => m.Mark == Mark.Reinforce).Select(m => m.Hex), "one zone, shown from the deploy on");
            Assert.IsFalse(marks.Any(m => m.Mark == Mark.Trigger), "no second mark on the cells of a camp");
            b.Start();
            var s = new BattleSession(b);
            var spear = b.Allies.Single();
            s.Click(spear.Pos);
            var target = attack ? new Hex(3, 2) : stop;
            CollectionAssert.AreEqual(new[] { spear.Pos, camp, stop }, s.MovePath(target));
            Assert.IsFalse(b.Fired("camp"), "previewing does not count");
            Assert.IsFalse(b.Fired("first"), "nothing is called yet");
            var order = s.Order(target);
            Assert.IsTrue(order.Ok);
            Assert.AreEqual(1, order.Events.Count(e => e.Kind == BattleEventKind.ReinforcementCalled), "one call sound for the ally camp");
            Assert.AreEqual(stop, spear.Pos);
            Assert.IsTrue(b.Fired("camp"));
            Assert.IsTrue(b.Fired("first"), "whichever camp was called first");
            Assert.IsFalse(b.Fired("other"), "a nearby camp was not crossed");
            Assert.IsFalse(b.Fired("wave"), "enemy-only triggers still require stopping");
            Assert.IsFalse(b.Log.Any(l => l.Text.Key == "log.trigger"), "no word of enemies for an ally camp");
            Assert.IsFalse(b.Reinforcing);
            b.EndTurn();
            Assert.IsTrue(b.Reinforcing);
            Assert.AreEqual(2, b.PopCap);
            Assert.IsTrue(b.Place("pspear", camp).Ok, "the crossed tile was left free");
        }

        // docs/systems/reinforce.md 3
        [Test]
        public void AReinforcementBringsItsOwnPopulationAndNoMoreForTheFallen()
        {
            var map = new[] { ".......", ".......", ".......", ".......", ".......", "ddddddd", "ddddddd" };
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 4, 0, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), map,
                new[] { new Placement(EnemyType.Vampire, 6, 0) }, new Placement[0],
                triggers: new[] { new Trigger("bell", TriggerKind.Reach, 0, new[] { new Hex(3, 4) }) },
                reinforcements: new[] { new Reinforcement("bell", 3, 0, new[] { new Hex(0, 0), new Hex(1, 0), new Hex(2, 0) }) });
            var b = new Battle(stage, null, new[] { new Placement("pspear", 3, 5), new Placement("sword", 4, 5), new Placement("parcher", 4, 6) });
            b.Start();
            var sword = b.Allies.Single(a => a.Type == "sword");
            Assert.IsTrue(b.Execute(sword.Id, b.Allies.Single(a => a.Type == "parcher").Id).Ok);
            Assert.AreEqual(2, b.Allies.Count(), "the archer is gone");
            Assert.IsTrue(b.Move(b.Allies.Single(a => a.Type == "pspear").Id, new Hex(3, 4)).Ok);
            b.EndTurn();
            Assert.IsTrue(b.Reinforcing);
            Assert.AreEqual(6, b.PopCap, "alive 3 + reinforcement 3");
            Assert.IsTrue(b.Place("sword", new Hex(0, 0)).Ok);
            Assert.IsTrue(b.Place("pspear", new Hex(1, 0)).Ok);
            Assert.IsFalse(b.Place("pspear", new Hex(2, 0)).Ok, "the fallen archer's population does not come back");
        }

        // docs/systems/reinforce.md
        [Test]
        public void ReachingTheGoalOpensAMidBattleDeployOnlyForNewcomers()
        {
            var map = new[] { ".......", ".......", ".......", ".......", ".......", "ddddddd", "ddddddd" };
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 2, 0, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), map,
                new[] { new Placement(EnemyType.Vampire, 6, 0) }, new Placement[0],
                triggers: new[] { new Trigger("bell", TriggerKind.Reach, 0, new[] { new Hex(3, 4) }) },
                reinforcements: new[] { new Reinforcement("bell", 3, 0, new[] { new Hex(0, 0), new Hex(1, 0), new Hex(2, 0) }) });
            var b = new Battle(stage, null, new[] { new Placement("pspear", 3, 5), new Placement("pspear", 4, 5) });
            b.Start();
            var first = b.Allies.First();
            Assert.IsTrue(b.Move(first.Id, new Hex(3, 4)).Ok);
            b.EndTurn();
            Assert.AreEqual(Phase.Deploy, b.Phase);
            Assert.IsTrue(b.Reinforcing);
            Assert.AreEqual(5, b.PopCap, "2 + 3");
            Assert.IsFalse(b.Place("pspear", new Hex(3, 6)).Ok, "the old deploy zone is closed");
            Assert.IsTrue(b.Place("sword", new Hex(0, 0)).Ok);
            Assert.IsTrue(b.Place("pspear", new Hex(1, 0)).Ok);
            Assert.IsFalse(b.Place("pspear", new Hex(2, 0)).Ok, "pop 2 + 2 + 1 = 5, full");
            Assert.IsFalse(b.Recall(first.Id).Ok, "allies already fighting stay");
            Assert.IsFalse(b.UseSample().Ok);
            Assert.IsTrue(b.Start().Ok);
            Assert.AreEqual(Phase.Player, b.Phase);
            var sword = b.Allies.Single(a => a.Type == "sword");
            Assert.IsTrue(b.Move(sword.Id, new Hex(0, 1)).Ok, "a newcomer acts on the turn it lands");
        }

        [Test]
        public void LostUnitsDoNotFreeTheirPopulation()
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 3, 0, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), Open,
                new[] { new Placement(EnemyType.Vampire, 6, 6) }, new Placement[0],
                triggers: new[] { new Trigger("t", TriggerKind.Turn, 1) },
                reinforcements: new[] { new Reinforcement("t", 1, 0, new[] { new Hex(0, 0) }) });
            var b = new Battle(stage, null, new[] { new Placement("pspear", 3, 2), new Placement("pspear", 3, 4), new Placement("parcher", 3, 3) });
            b.Start();
            var archer = b.Allies.Single(a => a.Type == "parcher");
            foreach (var spear in b.Allies.Where(a => a.Type == "pspear").ToList())
                Assert.IsTrue(b.Execute(spear.Id, archer.Id).Ok);
            Assert.IsFalse(b.Allies.Contains(archer), "2 + 2 against 4 hp");
            Assert.AreEqual(1, b.Stats.Executed);
            Assert.AreEqual(1, b.Stats.Lost, "an ally struck down by its own side is a loss too");
            Assert.AreEqual(0, b.Corpses.Count, "an ally killed by an ally leaves no corpse");
            b.EndTurn();
            Assert.IsTrue(b.Reinforcing);
            Assert.AreEqual(2, b.Used(t => t.Pop));
            Assert.IsFalse(b.Place("sword", new Hex(0, 0)).Ok, "two spearmen alive + 1: the archer's population is gone");
            Assert.IsTrue(b.Place("pspear", new Hex(0, 0)).Ok);
        }

        // docs/systems/reinforce.md 3-5
        [Test]
        public void AReinforcementBringsItsSilverOnTopOfTheUnspent()
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 10, 3, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0), Open,
                new[] { new Placement(EnemyType.Vampire, 6, 6) }, new Placement[0],
                triggers: new[] { new Trigger("t", TriggerKind.Turn, 1) },
                reinforcements: new[] { new Reinforcement("t", 6, 1, new[] { new Hex(0, 0), new Hex(1, 0) }) });
            var b = new Battle(stage, null, new[] { new Placement("bell", 3, 3), new Placement("bell", 3, 5), new Placement("sword", 3, 4), new Placement("sword", 2, 5) });
            b.Start();
            Assert.AreEqual(3, b.Silver, "two ringers fielded for none of it");
            var lost = b.UnitAt(new Hex(3, 5));
            foreach (var sword in b.Allies.Where(u => u.Type == "sword").ToList()) Assert.IsTrue(b.Execute(sword.Id, lost.Id).Ok);
            Assert.IsFalse(b.Allies.Contains(lost));
            b.EndTurn();
            Assert.IsTrue(b.Reinforcing);
            Assert.AreEqual(4, b.Silver, "3 unspent, 1 brought; a lost ringer takes none with it");
            Assert.IsTrue(b.Place("bell", new Hex(0, 0)).Ok);
            Assert.IsTrue(b.Start().Ok);
            Assert.AreEqual(4, b.Silver);
        }

        // docs/systems/triggers.md 1
        [Test]
        public void ReachingAMarkedHexBringsTheWaveNextEnemyPhase()
        {
            var b = new Battle(Staged(Open, new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 0, 0, wave: "gate") },
                new[] { new Trigger("gate", TriggerKind.Reach, 0, new[] { new Hex(3, 3) }) }), null, new[] { new Placement("pspear", 3, 4) });
            b.Start();
            b.EndTurn();
            Assert.AreEqual(1, b.Pending.Count, "not reached yet, no wave");
            var spear = b.Allies.Single();
            Assert.IsTrue(b.Move(spear.Id, new Hex(3, 3)).Ok);
            Assert.IsTrue(b.Fired("gate"));
            Assert.IsTrue(b.Log.Any(l => l.Text.Key == "log.trigger"));
            Assert.AreEqual(1, b.Pending.Count, "effects wait for the enemy phase");
            b.EndTurn();
            Assert.AreEqual(new Hex(0, 0), b.Enemies.Single(e => e.Kind == "skeleton").Pos);
        }

        [Test]
        public void KillsOpenADoor()
        {
            var map = new[] { ".......", "...#...", ".......", ".......", ".......", ".......", "......." };
            var b = new Battle(Staged(map, new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 4) },
                new[] { new Trigger("door", TriggerKind.Kills, 1) }, new[] { new Door(new[] { new Hex(3, 1) }, "door") }), null, new[] { new Placement("knight", 3, 5) });
            b.Start();
            var knight = b.Allies.Single();
            var skeleton = b.Enemies.Single(e => e.Kind == "skeleton");
            while (b.Enemies.Contains(skeleton) && b.Phase == Phase.Player) { b.Attack(knight.Id, skeleton.Id); if (b.Enemies.Contains(skeleton)) b.EndTurn(); }
            Assert.IsTrue(b.Fired("door"));
            Assert.IsTrue(b.Log.Any(l => l.Text.Key == "log.trigger"));
            Assert.AreEqual(Terrain.Rock, b.Board.At(new Hex(3, 1)));
            b.EndTurn();
            Assert.AreEqual(Terrain.Plain, b.Board.At(new Hex(3, 1)));
        }

        // docs/systems/hex-grid.md 1: '_' is a missing cell, not a wall. Nothing stands on it, but shots fly over it.
        [Test]
        public void AGapCellHoldsNothingButShotsCrossIt()
        {
            var map = new[] { ".......", ".......", ".......", "..._...", ".......", "ddddddd", "ddd_ddd" };
            var b = new Battle(Staged(map, new[] { new Placement(EnemyType.Vampire, 6, 0), new Placement("skeleton", 3, 2, stance: Stance.Hold) }, new Trigger[0]), null, new[] { new Placement("parcher", 3, 5) });
            Assert.AreEqual(Terrain.Gap, b.Board.At(new Hex(3, 3)));
            Assert.IsFalse(b.Board.Walkable(new Hex(3, 3)));
            Assert.IsFalse(b.InDeploy(new Hex(3, 6)), "no deploying onto a gap");
            Assert.IsFalse(b.Place("pspear", new Hex(3, 6)).Ok);
            b.Start();
            var archer = b.Allies.Single();
            Assert.IsFalse(b.Move(archer.Id, new Hex(3, 3)).Ok, "no walking onto a gap");
            Assert.IsTrue(b.Board.Reachable(archer.Pos, 9, Side.Ally, b.OccupantAt).All(r => b.Board.At(r.hex) != Terrain.Gap));
            Assert.IsTrue(b.Move(archer.Id, new Hex(3, 4)).Ok);
            var skeleton = b.Enemies.Single(e => e.Kind == "skeleton");
            Assert.IsTrue(b.Attack(archer.Id, skeleton.Id).Ok, "range 2 over the gap");
        }

        [Test]
        public void EveryShippedStageEndsUnderTheBot()
        {
            Shipped();
            foreach (var s in GameData.Stages)
            {
                var r = StageSim.Play(s);
                Assert.IsTrue(r.End.HasValue, s.Id + " ends within " + StageSim.TurnCap + " turns");
            }
        }

        // docs/systems/triggers.md 2
        [Test]
        public void GuardWaitsUntilAnAllyComesNearAndHoldNeverMoves()
        {
            var b = new Battle(Field(new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 0, stance: Stance.Guard, alert: 3),
                new Placement("skeleton", 0, 0, stance: Stance.Hold) }), null, new[] { new Placement("pspear", 3, 4) });
            b.Start();
            b.EndTurn();
            var guard = b.Enemies.First(e => e.Stance == Stance.Guard);
            Assert.AreEqual(new Hex(3, 0), guard.Pos, "ally 4 away, guard 3: stays");
            var spear = b.Allies.Single();
            b.Move(spear.Id, new Hex(3, 3));
            b.EndTurn();
            Assert.AreNotEqual(new Hex(3, 0), guard.Pos, "ally within 3: wakes and charges");
            Assert.AreEqual(Stance.Charge, guard.Stance);
            Assert.AreEqual(new Hex(0, 0), b.Enemies.Single(e => e.Stance == Stance.Hold).Pos);
        }

        // docs/systems/triggers.md 2: a wall hides an ally from a guard, a gap does not.
        [Test]
        public void AGuardDoesNotSeeAnAllyBehindAWall()
        {
            Unit Guard(char between, Hex ally)
            {
                var map = Enumerable.Repeat(".......", 7).ToArray();
                map[1] = "..." + between + "...";
                var b = new Battle(Staged(map, new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 0, stance: Stance.Guard, alert: 3) }, new Trigger[0]),
                    null, new[] { new Placement("pspear", ally.Col, ally.Row) });
                b.Start();
                b.EndTurn();
                return b.Enemies.Single(e => e.Kind == "skeleton");
            }
            Assert.AreEqual(Stance.Guard, Guard('#', new Hex(3, 2)).Stance, "two away, but behind a wall");
            Assert.AreEqual(Stance.Guard, Guard('#', new Hex(3, 3)).Stance);
            Assert.AreEqual(Stance.Charge, Guard('_', new Hex(3, 3)).Stance, "a gap does not hide it");
        }

        // docs/systems/triggers.md 2-5
        [Test]
        public void HittingOneGuardOfAGroupWakesTheWholeGroup()
        {
            var b = new Battle(Field(new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 2, stance: Stance.Guard, alert: 1, group: "g"),
                new Placement("skeleton", 0, 0, stance: Stance.Guard, alert: 1, group: "g"), new Placement("skeleton", 6, 0, stance: Stance.Guard, alert: 1, group: "h") }),
                null, new[] { new Placement("archer", 3, 5) });
            b.Start();
            var shot = b.Attack(b.Allies.Single().Id, b.UnitAt(new Hex(3, 2)).Id);
            Assert.IsTrue(shot.Ok);
            Assert.AreEqual(Stance.Charge, b.UnitAt(new Hex(3, 2)).Stance);
            Assert.AreEqual(Stance.Charge, b.UnitAt(new Hex(0, 0)).Stance, "same group, far from the shot: wakes too");
            Assert.AreEqual(2, shot.Events.Count(e => e.Kind == BattleEventKind.Roused), "both lying guards get up (unit-visuals.md 4-2)");
            Assert.AreEqual(Stance.Guard, b.UnitAt(new Hex(6, 0)).Stance, "another group sleeps on");
        }

        [Test]
        public void AnAllyNearOneGuardOfAGroupWakesTheWholeGroup()
        {
            var b = new Battle(Field(new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 0, 0, stance: Stance.Guard, alert: 1, group: "g"),
                new Placement("skeleton", 3, 0, stance: Stance.Guard, alert: 3, group: "g") }), null, new[] { new Placement("pspear", 3, 4) });
            b.Start();
            b.EndTurn();
            Assert.IsTrue(b.Enemies.Where(e => e.Kind == "skeleton").All(e => e.Stance == Stance.Guard), "ally 4 away: both wait");
            b.Move(b.Allies.Single().Id, new Hex(3, 3));
            b.EndTurn();
            Assert.IsTrue(b.Enemies.Where(e => e.Kind == "skeleton").All(e => e.Stance == Stance.Charge), "one sees the ally: both wake");
        }

        [Test]
        public void AGuardWokenAfterItsTurnMovesFromTheNextEnemyPhase()
        {
            var b = new Battle(Field(new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 0, 0, stance: Stance.Guard, alert: 1, group: "g"),
                new Placement("skeleton", 3, 0, stance: Stance.Guard, alert: 3, group: "g") }), null, new[] { new Placement("pspear", 3, 4) });
            b.Start();
            var early = b.UnitAt(new Hex(0, 0)).Id;
            var late = b.UnitAt(new Hex(3, 0)).Id;
            b.Move(b.Allies.Single().Id, new Hex(3, 3));
            b.EndTurn();
            Assert.AreEqual(Stance.Charge, b.Find(early).Stance);
            Assert.AreEqual(new Hex(0, 0), b.Find(early).Pos, "its turn had passed when the group woke");
            Assert.AreNotEqual(new Hex(3, 0), b.Find(late).Pos, "the one that saw the ally moves at once");
            b.EndTurn();
            Assert.AreNotEqual(new Hex(0, 0), b.Find(early).Pos, "moves from the next enemy phase");
        }

        [Test]
        public void AGuardWithoutAGroupWakesAlone()
        {
            var b = new Battle(Field(new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 2, stance: Stance.Guard, alert: 1),
                new Placement("skeleton", 0, 0, stance: Stance.Guard, alert: 1) }), null, new[] { new Placement("archer", 3, 5) });
            b.Start();
            Assert.IsTrue(b.Attack(b.Allies.Single().Id, b.UnitAt(new Hex(3, 2)).Id).Ok);
            Assert.AreEqual(Stance.Charge, b.UnitAt(new Hex(3, 2)).Stance);
            Assert.AreEqual(Stance.Guard, b.UnitAt(new Hex(0, 0)).Stance);
        }

        // docs/systems/hex-grid.md 4-1
        [Test]
        public void RockBlocksAShotButAGapDoesNot()
        {
            var board = new Board(new[] { "..#..", ".._.." });
            Assert.IsFalse(board.Sees(new Hex(0, 0), new Hex(4, 0)), "rock in between");
            Assert.IsTrue(board.Sees(new Hex(0, 1), new Hex(4, 1)), "a gap does not block");
            Assert.IsTrue(board.Sees(new Hex(1, 0), new Hex(2, 0)), "next to each other");

            var b = new Battle(Staged(new[] { "..#....", ".......", ".......", ".......", ".......", ".......", "......." },
                new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 4, 0) }, new Trigger[0]), null, new[] { new Placement("archer", 1, 0) });
            b.Start();
            Assert.IsFalse(b.Attack(b.Allies.Single().Id, b.Enemies.Single(e => e.Kind == "skeleton").Id).Ok, "in range but behind rock");
        }

        // docs/systems/triggers.md 3
        [Test]
        public void AHoldingEnemyChargesOnceHitFromBeyondItsReach()
        {
            var b = new Battle(Field(new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 2, stance: Stance.Hold) }), null, new[] { new Placement("archer", 3, 5) });
            b.Start();
            var s = b.Enemies.Single(e => e.Kind == "skeleton");
            b.EndTurn();
            Assert.AreEqual(new Hex(3, 2), s.Pos, "holds its ground");
            Assert.IsTrue(b.Attack(b.Allies.Single().Id, s.Id).Ok);
            Assert.AreEqual(Stance.Charge, s.Stance, "shot from three hexes away, it comes");
        }

        [Test]
        public void RoughGroundCostsTwoToEnter()
        {
            var board = new Board(new[] { "..,.." });
            Occupant Empty(Hex h) => Occupant.Empty;
            var three = board.Reachable(new Hex(0, 0), 3, Side.Ally, Empty).ToDictionary(r => r.hex, r => r.steps);
            Assert.AreEqual(3, three[new Hex(2, 0)], "one plain step, then rough costs 2");
            Assert.IsFalse(three.ContainsKey(new Hex(3, 0)), "past the rough needs 4");
            Assert.IsTrue(board.Reachable(new Hex(0, 0), 4, Side.Ally, Empty).Any(r => r.hex == new Hex(3, 0)));
            Assert.AreEqual(4, board.DistField(new[] { new Hex(0, 0) }, Side.Ally, Empty)[new Hex(3, 0)], "from (3,0) back to (0,0): rough 2, then 1, 1");
            Assert.IsTrue(board.Reachable(new Hex(1, 0), 1, Side.Ally, Empty).Any(r => r.hex == new Hex(2, 0)), "a first step is always allowed, even onto rough");
            Assert.IsFalse(board.Reachable(new Hex(0, 0), 2, Side.Ally, Empty).Any(r => r.hex == new Hex(2, 0)), "after a plain step, rough still costs 2");
        }

        [Test]
        public void ReinforcementAppearsOnItsTurnAndWaitsAPhase()
        {
            var b = new Battle(Field(new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 0, arrive: 1) }), null, new[] { new Placement("pspear", 3, 5) });
            Assert.IsFalse(b.Enemies.Any(e => e.Kind == "skeleton"), "not on the board before its turn");
            Assert.AreEqual(1, b.Pending.Count);
            Assert.IsFalse(b.BonusMet, "all minions are not down while one is still to come");
            b.Start();
            b.EndTurn();
            var s = b.Enemies.Single(e => e.Kind == "skeleton");
            Assert.AreEqual(new Hex(3, 0), s.Pos, "appeared on its hex and did not act");
            Assert.AreEqual(0, b.Pending.Count);
            b.EndTurn();
            Assert.AreNotEqual(new Hex(3, 0), s.Pos, "acts from the next enemy phase");
        }

        [Test]
        public void ReinforcementOnATakenHexUsesTheNearestFreeOne()
        {
            var b = new Battle(Field(new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 3, arrive: 1) }), null, new[] { new Placement("pspear", 3, 3) });
            b.Start();
            b.EndTurn();
            var s = b.Enemies.Single(e => e.Kind == "skeleton");
            Assert.AreEqual(1, Hex.Distance(new Hex(3, 3), s.Pos));
        }

        // docs/systems/hex-grid.md 4-2, docs/content/enemies.md 5
        [Test]
        public void ArchersShootTheNextHexForHalfAndAPlacedSpawnIsARealSpawn()
        {
            var b = new Battle(Field(new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 4), new Placement(EnemyType.Spawn, 0, 0) }), null, new[] { new Placement("archer", 3, 5) });
            b.Start();
            var archer = b.Allies.Single();
            var s = b.Enemies.Single(e => e.Kind == "skeleton");
            Assert.AreEqual(System.Math.Max(1, System.Math.Max(1, archer.Atk - s.Def) / 2), b.Damage(archer, s), "next to the archer: half, at least 1");
            Assert.IsTrue(b.Attack(archer.Id, s.Id).Ok, "the enemy next to the archer can be shot");
            Assert.AreEqual(Role.Spawn, b.UnitAt(new Hex(0, 0)).Role, "data key spawn makes a spawn, not a minion");
        }

        // docs/systems/waves.md 4, docs/art/ui-style.md 8-7 (#153)
        [Test]
        public void AWaveBadgeCountsTheAllyTurnsLeftAndAConditionShowsItsProgress()
        {
            var foes = new[] { new Placement(EnemyType.Vampire, 6, 0), new Placement("skeleton", 0, 0, arrive: 3), new Placement("skeleton", 1, 0, arrive: 3),
                new Placement("skeleton", 6, 6, wave: "late"), new Placement("skeleton", 5, 0, wave: "kills") };
            var stage = Staged(Open, foes, new[] { new Trigger("late", TriggerKind.Turn, 2), new Trigger("kills", TriggerKind.Kills, 2) });
            var b = new Battle(stage, null, new[] { new Placement("pspear", 3, 6) });

            var w = BattleScreen.Waves(b);
            CollectionAssert.AreEqual(new[] { WaveWhen.Turn, WaveWhen.Turn, WaveWhen.Kills }, w.Select(x => x.When), "soonest first, conditions last");
            Assert.AreEqual(2, w[0].Left, "deploying: the turn 2 wave lets the allies move twice");
            Assert.AreEqual(3, w[1].Left);
            Assert.AreEqual(2, w[1].Who.Count, "one wave per arrival turn");
            Assert.AreEqual("0/2", w[2].Done + "/" + w[2].Need);
            Assert.AreEqual(Loc.T("battle.turnsLeft", 3), BattleScreen.WhenText(w[1]));

            b.Start();
            Assert.AreEqual(3, BattleScreen.When(b, null, 3).Left, "turn 1 is the first of the three");
            b.EndTurn();
            w = BattleScreen.Waves(b);
            Assert.AreEqual(WaveWhen.Soon, w[0].When, "turn 2: the turn 2 wave comes when this ally turn ends");
            Assert.AreEqual(Loc.T("trigger.soon"), BattleScreen.WhenText(w[0]));
            Assert.AreEqual(2, w[1].Left);
            b.EndTurn();
            w = BattleScreen.Waves(b);
            Assert.AreEqual(2, w.Count, "the turn 2 wave is on the board");
            Assert.AreEqual(WaveWhen.Soon, w[0].When, "turn 3 of 3");
        }

        // docs/content/enemies.md 5
        [Test]
        public void AStageCorpseRisesAtTheFirstNightUnlessBuried()
        {
            var foes = new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement(EnemyType.Corpse, 3, 3), new Placement(EnemyType.Corpse, 0, 0) };
            var b = new Battle(Field(foes), null, new[] { new Placement("gravedigger", 3, 5) });
            b.Start();
            Assert.AreEqual(2, b.Corpses.Count);
            Assert.IsTrue(b.Bury(b.Allies.Single().Id, b.CorpseAt(new Hex(3, 3)).Id).Ok, "two hexes away");
            b.EndTurn();
            Assert.AreEqual(0, b.Corpses.Count);
            Assert.AreEqual(1, b.Enemies.Count(e => e.Role == Role.Spawn), "only the one left unburied rose");
        }
    }
}
