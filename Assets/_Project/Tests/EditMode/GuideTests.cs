using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using VampireSpawn.Core;
using VampireSpawn.Game;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    // docs/ui/tutorial.md 9: the moment table, one battle's tutorial state, the text markup, and the prologue.
    public class GuideTests
    {
        [TearDown] public void BackToShipped() => GameData.Use(null);

        static readonly string[] Open = Enumerable.Repeat(".......", 7).ToArray();

        static BattleSession Prologue() => new BattleSession(new Campaign().NewBattle(Campaign.IntroStage));

        static Stage Field(string[] map, Placement[] foes, Trigger[] triggers = null, Reinforcement[] reinforcements = null) =>
            new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0),
                map ?? Open, foes, new Placement[0], triggers: triggers, reinforcements: reinforcements);

        static Placement Foe(string kind, int col, int row) => new Placement(kind, col, row, stance: Stance.Hold);
        static Placement Ally(string kind, int col, int row) => new Placement(kind, col, row);
        static readonly Placement Vampire = Foe(EnemyType.Vampire, 6, 6);

        static BattleSession Fight(string[] map, Placement[] foes, params Placement[] allies)
        {
            var b = new Battle(Field(map, foes), null, allies);
            Assert.IsTrue(b.Start().Ok);
            return new BattleSession(b);
        }

        static BattleSession Trained(string upgrade, Placement ally)
        {
            var b = new Battle(Field(null, new[] { Vampire }), new[] { upgrade }, new[] { ally });
            Assert.IsTrue(b.Start().Ok);
            return new BattleSession(b);
        }

        static BattleSession Fight(params Placement[] allies) => Fight(null, new[] { Vampire }, allies);

        static BattleSession Picked(BattleSession s, int col, int row)
        {
            s.Click(new Hex(col, row));
            Assert.IsNotNull(s.SelectedUnit, "picked " + col + "," + row);
            return s;
        }

        static string[] Row0(string row) => new[] { row }.Concat(Open.Skip(1)).ToArray();

        static void Rules(int moonMax, int moonWake)
        {
            var d = GameData.Current;
            GameData.Use(new DataSet(new RuleSet(d.Rules.DrainHeal, moonMax, moonWake, d.Rules.MendRange), d.Types, d.Upgrades, d.Minions, d.Stages));
        }

        static Unit At(BattleSession s, int col, int row) => s.Battle.UnitAt(new Hex(col, row));

        // Two allies side by side under an awake vampire that marked the nearer one, (3,3); the other one can strike it.
        static BattleSession Marked()
        {
            Rules(moonMax: 0, moonWake: 0);
            var s = Fight(null, new[] { Foe(EnemyType.Vampire, 3, 0) }, Ally("pspear", 3, 3), Ally("pspear", 3, 4), Ally("pspear", 0, 6));
            s.EndTurn();
            s.EndTurn();
            return s;
        }

        // A skeleton between two spearmen; with kill the moon is 1 when the next ally turn starts.
        static BattleSession MoonBoard(bool kill)
        {
            var s = Fight(null, new[] { Vampire, Foe("skeleton", 3, 3) }, Ally("pspear", 3, 2), Ally("pspear", 3, 4));
            if (kill)
            {
                KillTheSkeleton(s);
                Assert.AreEqual(1, s.Battle.Moon);
            }
            s.EndTurn();
            return s;
        }

        static void KillTheSkeleton(BattleSession s)
        {
            var skeleton = At(s, 3, 3);
            Assert.IsTrue(s.Battle.Attack(At(s, 3, 2).Id, skeleton.Id).Ok);
            Assert.IsTrue(s.Battle.Attack(At(s, 3, 4).Id, skeleton.Id).Ok);
            Assert.IsNull(At(s, 3, 3), "two jabs fell a skeleton");
        }

        static BattleSession Reinforcing(bool due)
        {
            var b = new Battle(Field(null, new[] { Vampire }, new[] { new Trigger("bell", TriggerKind.Turn, 1) },
                new[] { new Reinforcement("bell", 3, 0, new[] { new Hex(0, 0), new Hex(1, 0) }) }), null, new[] { Ally("pspear", 3, 5) });
            var s = new BattleSession(b);
            if (!due) return s;
            s.Start();
            s.EndTurn();
            Assert.IsTrue(b.Reinforcing);
            return s;
        }

        // tutorial.md 2: a board where the moment's condition holds and one where it does not. Conditions read the whole board, so nothing is picked.
        static (BattleSession yes, BattleSession no) Boards(string id)
        {
            switch (id)
            {
                case "place": { var no = Prologue(); no.Start(); return (Prologue(), no); }
                case "reinforce": return (Reinforcing(true), Reinforcing(false));
                case "move":
                {
                    var no = Fight(Ally("pspear", 3, 3));
                    no.Battle.Wait(At(no, 3, 3).Id);
                    return (Fight(Ally("pspear", 3, 3)), no);
                }
                case "shoot": return (Fight(Ally("parcher", 3, 3)), Fight(Ally("pspear", 3, 3)));
                case "attack": return (Fight(null, new[] { Vampire, Foe("skeleton", 0, 0) }, Ally("pspear", 3, 3)), Fight(Ally("pspear", 3, 3)));
                case "target":
                {
                    var no = Fight(null, new[] { Foe(EnemyType.Vampire, 3, 0) }, Ally("pspear", 3, 3));
                    return (Marked(), no);
                }
                case "wake":
                {
                    var yes = Fight(Ally("pspear", 3, 3));
                    yes.EndTurn();
                    Assert.IsFalse(yes.Battle.Vampire.Asleep, "alone, it wakes");
                    return (yes, Fight(Ally("pspear", 3, 3)));
                }
                case "corpse": { var yes = Prologue(); yes.Start(); return (yes, Fight(Ally("pspear", 3, 3))); }
                case "spawn": return (Fight(null, new[] { Vampire, Foe(EnemyType.Spawn, 0, 0) }, Ally("pspear", 3, 3)), Fight(Ally("pspear", 3, 3)));
                case "moon": return (MoonBoard(true), MoonBoard(false));
                case "end":
                {
                    var yes = Fight(Ally("pspear", 3, 3), Ally("pspear", 0, 0));
                    yes.Battle.Wait(At(yes, 3, 3).Id);
                    yes.Battle.Wait(At(yes, 0, 0).Id);
                    var no = Fight(Ally("pspear", 3, 3), Ally("pspear", 0, 0));
                    no.Battle.Wait(At(no, 3, 3).Id);
                    return (yes, no);
                }
                case "look":
                {
                    var yes = Fight(null, new[] { Vampire, Foe("skeleton", 0, 0) }, Ally("pspear", 3, 6));
                    yes.EndTurn();
                    return (yes, Fight(null, new[] { Vampire, Foe("skeleton", 0, 0) }, Ally("pspear", 3, 6)));
                }
                case "camera": return (Fight(Long, new[] { Vampire }, Ally("pspear", 3, 3)), Fight(Ally("pspear", 3, 3)));
                case "brazier": return PropBoards("B......", "pspear");
                case "tower": return (Fight(Row0("W......"), new[] { Vampire }, Ally("parcher", 0, 2)), Fight(Row0("W......"), new[] { Vampire }, Ally("pspear", 0, 2)));
                case "rock": return PropBoards("O......", "pspear");
                case "fence": return PropBoards("=......", "pspear");
                case "barrel": return PropBoards("P......", "pspear");
                case "bury":
                    return (Fight(null, new[] { Vampire, Foe(EnemyType.Corpse, 3, 5) }, Ally("gravedigger", 3, 3)),
                        Fight(null, new[] { Vampire, Foe(EnemyType.Corpse, 0, 0) }, Ally("gravedigger", 3, 3)));
                case "mound": return (Trained("gravedigger_rite", Ally("gravedigger", 3, 3)), Fight(Ally("gravedigger", 3, 3)));
                case "trap": return (Fight(Ally("scout", 3, 3)), Fight(Ally("pspear", 3, 3)));
                case "mend":
                {
                    var yes = Fight(Ally("doctor", 3, 3), Ally("pspear", 3, 4), Ally("sword", 3, 5));
                    Assert.IsTrue(yes.Battle.Execute(At(yes, 3, 5).Id, At(yes, 3, 4).Id).Ok);
                    Assert.IsNotNull(At(yes, 3, 4), "wounded, not felled");
                    return (yes, Fight(Ally("doctor", 3, 3), Ally("pspear", 3, 4), Ally("sword", 3, 5)));
                }
                case "lamp": return (Trained("lamp_two", Ally("lamp", 3, 3)), Fight(Ally("lamp", 3, 3)));
            }
            throw new ArgumentException("no boards for " + id);
        }

        static readonly string[] Long = Enumerable.Repeat(".......", 13).ToArray();

        static (BattleSession, BattleSession) PropBoards(string row0, string kind) =>
            (Fight(Row0(row0), new[] { Vampire }, Ally(kind, 0, 1)), Fight(Row0(row0), new[] { Vampire }, Ally(kind, 0, 4)));

        static Campaign SawAllBut(params string[] ids)
        {
            var c = new Campaign();
            foreach (var m in Guide.All.Where(m => !ids.Contains(m.Id))) c.SeeRule(m.SeenId);
            return c;
        }

        static Tutorial For(Campaign c) => new Tutorial(c, _ => true);

        // The pages of the window up after this step, or null.
        static string[] Opened(Tutorial t, BattleSession s, float now = 0)
        {
            t.Step(s, true, now);
            return t.Window?.All.Select(p => p.Moment.Id).ToArray();
        }

        static string[] Of(params string[] ids) => ids;

        // Turns every page once its lock is over; returns the clock after the last.
        static float ReadAll(Tutorial t, BattleSession s, float now)
        {
            while (t.Window != null)
            {
                now += Tutorial.LockSeconds;
                var page = t.Window.Moment.Id;
                Assert.IsTrue(t.Turn(s, now, false), "page " + page);
            }
            return now;
        }

        // Opens the moment as a one-page window, closes it after the lock, and leaves its line up.
        static Tutorial Lined(string id, BattleSession s)
        {
            var t = For(SawAllBut(id));
            Assert.AreEqual(Of(id), Opened(t, s));
            ReadAll(t, s, 0);
            Assert.AreEqual(id, t.Line?.Id);
            return t;
        }

        static string LineAfterStep(Tutorial t, BattleSession s)
        {
            t.Step(s, true, 10);
            return t.Line?.Id;
        }

        static IEnumerable<string> Ids() => Guide.All.Select(m => m.Id);

        [Test]
        public void TheTableHoldsTheSpecsMomentsInOrder()
        {
            CollectionAssert.AreEqual(new[]
            {
                "place", "reinforce", "move", "shoot", "attack", "target", "wake", "corpse", "spawn", "moon", "end", "look",
                "camera", "brazier", "tower", "rock", "fence", "barrel", "bury", "mound", "trap", "mend", "lamp",
            }, Ids().ToArray());
        }

        [TestCaseSource(nameof(Ids))]
        public void EveryMomentOpensOnItsTrueBoardAndNotOnItsFalseBoard(string id)
        {
            var (yes, no) = Boards(id);
            Assert.AreEqual(Of(id), Opened(For(SawAllBut(id)), yes), "true board");
            Assert.IsNull(Opened(For(SawAllBut(id)), no), "false board");
        }

        [Test]
        public void APhaseStartGathersItsMomentsInTableOrderUpToThreePages()
        {
            var s = Prologue();
            var t = For(new Campaign());
            Assert.AreEqual(Of("place"), Opened(t, s));
            var now = ReadAll(t, s, 0);
            Assert.IsNull(Opened(t, s, now), "one bundle per phase");
            s.Start();
            Assert.AreEqual(Of("move", "shoot", "attack"), Opened(t, s, now), "the body lies there too, but a bundle holds three");
        }

        [Test]
        public void MomentsLeftOutOfAFullBundleComeAtTheNextPhaseStart()
        {
            var s = Fight(Long, new[] { Vampire, Foe("skeleton", 0, 0) }, Ally("parcher", 3, 12));
            var t = For(new Campaign());
            Assert.AreEqual(Of("move", "shoot", "attack"), Opened(t, s));
            var now = ReadAll(t, s, 0);
            s.EndTurn();
            Assert.AreEqual(Of("look", "camera"), Opened(t, s, now));
        }

        [Test]
        public void NothingMoreOpensInAPhaseOnceItsBundleClosed()
        {
            var s = Prologue();
            s.Start();
            var c = new Campaign();
            c.SeeRule("howto:place");
            var t = For(c);
            Assert.AreEqual(Of("move", "shoot", "attack"), Opened(t, s));
            var now = ReadAll(t, s, 0);
            var archer = s.Battle.Allies.First(u => u.Rng >= 2);
            Picked(s, archer.Pos.Col, archer.Pos.Row);
            Assert.IsTrue(s.Order(s.Battle.Reach(archer).Keys.First(h => h != archer.Pos && s.Battle.OccupantAt(h) == Occupant.Empty)).Ok);
            Assert.IsNull(Opened(t, s, now + 5), "the body is still unseen, and a walk is no new phase");
        }

        [Test]
        public void AMomentThatTurnsTrueMidTurnWaitsForTheNextAllyTurn()
        {
            var s = Fight(null, new[] { Vampire, Foe("skeleton", 3, 3) }, Ally("pspear", 3, 2), Ally("pspear", 3, 4));
            var t = For(SawAllBut("moon"));
            Assert.IsNull(Opened(t, s));
            KillTheSkeleton(s);
            Assert.IsNull(Opened(t, s), "the moon filled during the turn");
            s.EndTurn();
            Assert.AreEqual(Of("moon"), Opened(t, s));
        }

        [Test]
        public void EachTurnedPageIsSeenAloneWithItsOwnLockAndEscLeavesTheRestUnseen()
        {
            var s = Prologue();
            s.Start();
            var c = new Campaign();
            c.SeeRule("howto:place");
            var t = For(c);
            Assert.AreEqual(Of("move", "shoot", "attack"), Opened(t, s, 0));
            Assert.IsFalse(t.CanTurn(0.99f));
            Assert.IsFalse(t.Turn(s, 0.99f, false));
            Assert.AreEqual("move", t.Window.Moment.Id, "the first second holds");
            Assert.IsTrue(t.Turn(s, 1, false));
            Assert.AreEqual("shoot", t.Window.Moment.Id);
            Assert.IsTrue(c.Saw("howto:move"));
            Assert.IsFalse(c.Saw("howto:shoot"), "not turned yet");
            Assert.IsFalse(t.Turn(s, 1.5f, true), "each page has its own second");
            Assert.AreEqual("shoot", t.Window.Moment.Id);
            Assert.IsTrue(t.Turn(s, 2, true));
            Assert.IsNull(t.Window, "Esc closes");
            Assert.IsTrue(c.Saw("howto:shoot"), "the page Esc closed on is seen");
            Assert.IsFalse(c.Saw("howto:attack"), "skipped");
            Assert.AreEqual("move", t.Line?.Id, "the seen pages' lines");
            s.EndTurn();
            Assert.AreEqual("attack", Opened(t, s, 3)?[0], "the skipped page comes at the next phase start");
        }

        [Test]
        public void TheEndWindowOpensAloneOnceEveryAllyHasActedEvenAfterABundle()
        {
            var s = Fight(Ally("pspear", 3, 3), Ally("pspear", 0, 0));
            var t = For(SawAllBut("move", "end"));
            Assert.AreEqual(Of("move"), Opened(t, s));
            var now = ReadAll(t, s, 0);
            Assert.IsTrue(s.Battle.Wait(At(s, 0, 0).Id).Ok);
            Assert.IsNull(Opened(t, s, now), "one ally still to act");
            Assert.IsTrue(s.Battle.Wait(At(s, 3, 3).Id).Ok);
            Assert.AreEqual(Of("end"), Opened(t, s, now));
        }

        [Test]
        public void EndingATurnMarksTheEndWindowSeenEvenWithTheGuideOff()
        {
            var s = Fight(Ally("pspear", 3, 3));
            var c = SawAllBut("end");
            var t = For(c);
            s.EndTurn();
            Assert.IsTrue(t.Step(s, false, 0), "save the campaign");
            Assert.IsTrue(c.Saw("howto:end"));
            Assert.IsFalse(t.Step(s, false, 0), "only once");
            Assert.IsTrue(s.Battle.Wait(At(s, 3, 3).Id).Ok);
            Assert.IsNull(Opened(t, s), "every ally acted, but this player ends turns already");
            c.ForgetSeen();
            Assert.AreEqual(Of("end"), Opened(t, s), "forgetting brings it back; the old order does not count again");
        }

        [Test]
        public void ClosedPagesLeaveTheirLinesInTurnAndAnUnshownLineDropsWhenDone()
        {
            BattleSession Board() => Fight(null, new[] { Vampire, Foe("skeleton", 3, 1) }, Ally("parcher", 3, 3), Ally("pspear", 0, 6));
            Tutorial Read(BattleSession s)
            {
                var t = For(new Campaign());
                Assert.AreEqual(Of("move", "shoot", "attack"), Opened(t, s));
                ReadAll(t, s, 0);
                Assert.AreEqual("move", t.Line?.Id, "only the first line shows");
                return t;
            }

            var walk = Board();
            var a = Read(walk);
            Picked(walk, 0, 6);
            Assert.IsTrue(walk.Order(new Hex(0, 5)).Ok);
            Assert.AreEqual("shoot", LineAfterStep(a, walk), "the next line takes its place");

            var shot = Board();
            var b = Read(shot);
            Assert.IsTrue(shot.Battle.Attack(At(shot, 3, 3).Id, At(shot, 3, 1).Id).Ok);
            Assert.AreEqual("move", LineAfterStep(b, shot), "the shown line is not done");
            Picked(shot, 0, 6);
            Assert.IsTrue(shot.Order(new Hex(0, 5)).Ok);
            Assert.IsNull(LineAfterStep(b, shot), "the shoot and attack lines ended unshown");
        }

        [Test]
        public void NothingOpensWhileTheScreenIsBusyAndShowingIsNotSeeing()
        {
            var s = Prologue();
            var c = new Campaign();
            var t = For(c);
            t.Step(s, false, 0);
            Assert.IsNull(t.Window);
            var before = c.ToJson();
            Assert.AreEqual(Of("place"), Opened(t, s));
            Assert.AreEqual(Of("place"), Opened(t, s, 0.5f), "stepping again keeps the same window");
            Assert.AreEqual(before, c.ToJson(), "seen is written on turning only");
            Assert.IsTrue(t.Turn(s, 1, false));
            Assert.IsTrue(c.Saw("howto:place"));
            Assert.AreEqual("place", t.Line?.Id);

            var back = Campaign.Parse(c.ToJson());
            Assert.IsTrue(back.Saw("howto:place"), "the save keeps it");
            back.ForgetSeen();
            Assert.IsFalse(back.Saw("howto:place"));
        }

        [TestCase("corpse", "rule:turn")]
        [TestCase("wake", "rule:light")]
        [TestCase("moon", "rule:moon")]
        public void TurningThePageAlsoMarksThePairedRuleCard(string id, string card)
        {
            var c = SawAllBut(id);
            var t = For(c);
            var s = Boards(id).yes;
            Assert.AreEqual(Of(id), Opened(t, s));
            Assert.IsFalse(c.Saw(card));
            Assert.IsTrue(t.Turn(s, 1, false));
            Assert.IsTrue(c.Saw("howto:" + id));
            Assert.IsTrue(c.Saw(card));
        }

        [Test]
        public void OldGuideRecordsDoNotHideTheWindows()
        {
            var c = new Campaign();
            c.SeeRule("guide:place");
            Assert.AreEqual(Of("place"), Opened(For(c), Prologue()));
        }

        [Test]
        public void ForgettingSeenBringsTheWindowsBackAtTheNextPhaseStart()
        {
            var s = Prologue();
            s.Start();
            var c = new Campaign();
            var t = For(c);
            Assert.AreEqual(Of("move", "shoot", "attack"), Opened(t, s));
            var now = ReadAll(t, s, 0);
            c.ForgetSeen();
            Assert.IsNull(Opened(t, s, now), "not in this phase");
            s.EndTurn();
            Assert.AreEqual("move", Opened(t, s, now)?[0]);
        }

        [Test]
        public void AMomentWithoutAClipIsNeverOffered()
        {
            var s = Prologue();
            s.Start();
            var c = new Campaign();
            Assert.AreEqual(Of("shoot", "attack", "corpse"), Opened(new Tutorial(c, id => id != "move"), s), "move has no clip yet");
            Assert.IsFalse(c.Saw("howto:move"));
            Assert.AreEqual("move", Opened(For(c), s)?[0], "once its clip is in, it comes");
        }

        [Test]
        public void ReopeningShowsTheShownLineAloneAndLeavesSeenTheLineAndTheLockAlone()
        {
            var s = Fight(null, new[] { Vampire, Foe("skeleton", 3, 1) }, Ally("parcher", 3, 3));
            var c = new Campaign();
            var t = For(c);
            Assert.AreEqual(Of("move", "shoot", "attack"), Opened(t, s));
            ReadAll(t, s, 0);
            var seen = c.ToJson();
            t.Reopen(5);
            Assert.AreEqual(Of("move"), t.Window?.All.Select(p => p.Moment.Id).ToArray());
            Assert.IsTrue(t.Window.Again);
            Assert.IsTrue(t.CanTurn(5), "no lock when reopened");
            Assert.IsFalse(t.Turn(s, 5, false), "nothing to save");
            Assert.IsNull(t.Window);
            Assert.AreEqual("move", t.Line?.Id);
            Assert.AreEqual(seen, c.ToJson());
            t.Clear();
            Assert.IsNull(t.Line);
        }

        [Test]
        public void TheNewestWindowsLinesReplaceTheOldOnesAndThePhaseEndClearsThem()
        {
            var s = Fight(Ally("pspear", 3, 3), Ally("pspear", 0, 0));
            var t = For(SawAllBut("move", "end"));
            Assert.AreEqual(Of("move"), Opened(t, s));
            var now = ReadAll(t, s, 0);
            Assert.IsTrue(s.Battle.Wait(At(s, 0, 0).Id).Ok);
            Assert.IsTrue(s.Battle.Wait(At(s, 3, 3).Id).Ok);
            Assert.AreEqual("move", LineAfterStep(t, s), "waiting is not walking");
            Assert.AreEqual(Of("end"), t.Window?.All.Select(p => p.Moment.Id).ToArray());
            ReadAll(t, s, 10);
            Assert.AreEqual("end", t.Line?.Id);
            s.EndTurn();
            Assert.IsNull(LineAfterStep(t, s), "the turn ended and the move line does not come back");
        }

        [Test]
        public void TheMoveLineEndsOnAWalkNotOnAPick()
        {
            var s = Fight(Ally("pspear", 3, 3), Ally("pspear", 0, 0));
            var t = Lined("move", s);
            Picked(s, 3, 3);
            Assert.AreEqual("move", LineAfterStep(t, s));
            s.Order(new Hex(3, 2));
            Assert.IsNull(LineAfterStep(t, s));
        }

        [Test]
        public void ThePlaceLineEndsWhenTheBattleBegins()
        {
            var s = Prologue();
            var t = Lined("place", s);
            s.Start();
            Assert.IsNull(LineAfterStep(t, s));
        }

        [Test]
        public void TheTargetLineEndsOnAnAllyAttackAndRingsThePrey()
        {
            var s = Marked();
            var prey = s.Battle.Find(s.Battle.EatTarget.Value);
            Assert.AreEqual(new Hex(3, 3), prey.Pos);
            var t = Lined("target", s);
            Assert.AreEqual(prey.Pos, t.Ring(s.Battle));
            Assert.IsTrue(s.Battle.Wait(At(s, 0, 6).Id).Ok);
            Assert.AreEqual("target", LineAfterStep(t, s), "waiting is not striking the prey");
            Assert.IsTrue(s.Battle.Execute(At(s, 3, 4).Id, prey.Id).Ok);
            Assert.IsNull(LineAfterStep(t, s));
        }

        [Test]
        public void TheBodyLineEndsWhenThatBodyIsBuried()
        {
            var s = Fight(null, new[] { Vampire, Foe(EnemyType.Corpse, 3, 5) }, Ally("gravedigger", 3, 3));
            var t = Lined("corpse", s);
            Assert.AreEqual(new Hex(3, 5), t.Ring(s.Battle));
            Assert.IsTrue(s.Battle.Bury(At(s, 3, 3).Id, s.Battle.Corpses[0].Id).Ok);
            Assert.IsNull(LineAfterStep(t, s));
        }

        [Test]
        public void ABrazierLineEndsWhenItIsLit()
        {
            var s = Boards("brazier").yes;
            var t = Lined("brazier", s);
            Assert.AreEqual(new Hex(0, 0), t.Ring(s.Battle));
            Assert.IsTrue(s.Battle.Use(At(s, 0, 1).Id, new Hex(0, 0)).Ok);
            Assert.IsNull(LineAfterStep(t, s));
        }

        [Test]
        public void AltEndsTheLookLineAndTheCameraEndsTheCameraLine()
        {
            var look = Boards("look").yes;
            var t = Lined("look", look);
            t.Raise(Sign.Camera);
            Assert.AreEqual("look", LineAfterStep(t, look));
            t.Raise(Sign.Alt);
            Assert.IsNull(LineAfterStep(t, look));

            var cam = Boards("camera").yes;
            var u = Lined("camera", cam);
            u.Raise(Sign.Alt);
            Assert.AreEqual("camera", LineAfterStep(u, cam));
            u.Raise(Sign.Camera);
            Assert.IsNull(LineAfterStep(u, cam));
        }

        static string Show(IReadOnlyList<IReadOnlyList<HowtoText.Run>> words) =>
            string.Join(" | ", words.Select(w => string.Join("+", w.Select(r => r.Kind + ":" + r.Text))));

        [Test]
        public void HowtoTextSplitsWordsBoldKeysAndMice()
        {
            Assert.AreEqual("Bold:전투 | Bold:개시 | Key:Space+Text:.", Show(HowtoText.Words("<b>전투 개시</b> [Space].")));
            Assert.AreEqual("Text:파란 | Text:칸을 | Mouse:RMB+Text:하면 | Bold:자리+Text:를", Show(HowtoText.Words("파란 칸을 [RMB]하면 <b>자리</b>를")));
            Assert.AreEqual("Mouse:WHEEL | Key:Q | Mouse:MMB", Show(HowtoText.Words("[WHEEL] [Q] [MMB]")));
            Assert.AreEqual("Text:달이 | Text:{0}이", Show(HowtoText.Words("달이 {0}이")));
        }

        [TestCase("<b>열림")]
        [TestCase("[LMB")]
        [TestCase("닫힘</b>")]
        [TestCase("<b><b>겹침</b></b>")]
        [TestCase("빈 []")]
        public void BrokenHowtoMarkupThrows(string line) => Assert.Throws<FormatException>(() => HowtoText.Words(line));

        [Test]
        public void ThePrologueStandsOutsideTheCampaign()
        {
            var intro = Campaign.IntroStage;
            Assert.IsNotNull(intro, "the shipped data has the prologue");
            Assert.AreEqual("demo", GameData.Stages[0].Id);
            CollectionAssert.DoesNotContain(Campaign.Stages.Select(s => s.Id).ToArray(), Guide.Intro);
            Assert.AreEqual(0, intro.Reward + intro.Bonus.Gold, "skipping it costs nothing");
            Assert.AreEqual(0, Campaign.NewRules(Array.FindIndex(Campaign.Stages, s => s.Id == Guide.Intro)).Length, "rule cards wait for stage 1");
        }

        [Test]
        public void ThePrologueResultStaysOutOfTheCampaign()
        {
            var s = Prologue();
            s.Start();
            var c = new Campaign();
            var over = OverInfo.From(s.Battle, false, c);
            Assert.IsTrue(over.Intro);
            Assert.IsFalse(over.Camp);
            Assert.AreEqual(0, c.Cleared.Count);
        }

        [Test]
        public void EveryMomentReadsInKoreanAndEnglish()
        {
            var parts = new[] { "title", "1", "2", "3", "now" };
            var keys = Guide.All.SelectMany(m => parts.Select(m.Key)).Concat(new[] { "howto.ok", "howto.again" }).ToArray();
            var bad = new List<string>();
            foreach (var code in new[] { "ko", "en" })
            {
                var table = (StringTable)LocalizationSettings.StringDatabase.GetTable(Loc.Table, LocalizationSettings.AvailableLocales.GetLocale(code));
                foreach (var key in keys)
                {
                    var text = table.GetEntry(key)?.Value;
                    if (string.IsNullOrWhiteSpace(text)) { bad.Add(code + ":" + key + " missing"); continue; }
                    try { HowtoText.Words(text); }
                    catch (FormatException e) { bad.Add(code + ":" + key + " " + e.Message); }
                }
            }
            Assert.That(bad, Is.Empty, string.Join(", ", bad));
        }

        // docs/ui/tutorial.md 6: a text that names a slot gives the key the action bar shows. A slot's target takes the left button, the right one only turns the slot off.
        [TestCase("doctor", null, Kit.Icon.Wait, "end.2")]
        [TestCase("doctor", null, Kit.Icon.Dead, "target.2 target.now")]
        [TestCase("doctor", null, Kit.Icon.Heal, "mend.1 mend.now")]
        [TestCase("scout", null, Kit.Icon.Trap, "trap.1 trap.now")]
        [TestCase("lamp", "lamp_two", Kit.Icon.Lamp, "lamp.1 lamp.now")]
        [TestCase("gravedigger", null, Kit.Icon.Fang, "bury.3")]
        [TestCase("gravedigger", "gravedigger_rite", Kit.Icon.Mound, "mound.1 mound.now")]
        public void AGuideTextNamesTheKeyOfItsSlot(string kind, string upgrade, string icon, string texts)
        {
            var ally = Ally(kind, 3, 3);
            var s = Picked(upgrade == null ? Fight(ally) : Trained(upgrade, ally), 3, 3);
            var key = BattleScreen.Slots(s, new BattleActions()).Single(x => x.Icon == icon).Key.ToString();
            foreach (var code in new[] { "ko", "en" })
            {
                var table = (StringTable)LocalizationSettings.StringDatabase.GetTable(Loc.Table, LocalizationSettings.AvailableLocales.GetLocale(code));
                foreach (var part in texts.Split(' '))
                {
                    var text = table.GetEntry("howto." + part).Value;
                    CollectionAssert.AreEqual(new[] { key }, Regex.Matches(text, @"\[(\d)\]").Cast<Match>().Select(m => m.Groups[1].Value), code + ": " + text);
                    StringAssert.DoesNotContain("[RMB]", text);
                }
            }
        }
    }
}
