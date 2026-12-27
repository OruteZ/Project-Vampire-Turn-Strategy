using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using VampireSpawn.Game;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    public class BattleHudTests
    {
        static ArtCatalog Art => AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");

        static VisualElement Render(Battle b, HudState state)
        {
            var root = new VisualElement();
            new BattleHud(Art, null).Build(root, new BattleSession(b), state, new BattleActions());
            return root;
        }

        static Stage Field(params Placement[] enemies) => new Stage("demo", new[] { "pspear", "parcher" }, 99, 0, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0),
            Enumerable.Repeat(".........", 11).ToArray(), enemies.Append(new Placement(EnemyType.Vampire, 4, 0)).ToArray(), new Placement[0]);

        // ui-style.md 4: both weights come out of the one variable file, and without a face index it gives its thinnest.
        [Test]
        public void ReadingTextIsBoldAndTheRestHeavy()
        {
            var root = new VisualElement();
            var title = new Label();
            title.AddToClassList("display");
            root.Add(title);
            ToolkitKit.UseFonts(root);
            var body = root.style.unityFontDefinition.value.fontAsset;
            Assert.AreEqual("Bold", body.faceInfo.styleName);
            Assert.AreEqual("Heavy", body.fontWeightTable[7].regularTypeface.faceInfo.styleName);
            Assert.AreEqual("Heavy", title.style.unityFontDefinition.value.fontAsset.faceInfo.styleName);
        }

        [Test]
        public void TheMoonTurnsRedImmediatelyOnReachingTheMaximum()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s5"));
            Assert.IsTrue(b.Start().Ok);
            var root = new VisualElement();
            var hud = new BattleHud(Art, null);
            var max = Rules.MoonMax;
            hud.Build(root, new BattleSession(b), new HudState { Moon = max - 1 }, new BattleActions());
            Assert.IsNull(root.Q(className: "moon").Q<SegmentRing>(), "the moon itself is the gauge");
            var disk = root.Q(className: "moon-body")[0];
            Assert.AreEqual(UnityEngine.Color.white, disk.style.unityBackgroundImageTintColor.value);
            hud.ShowMoonValue(max);
            var tint = disk.style.unityBackgroundImageTintColor.value;
            Assert.Greater(tint.r, tint.g * 2);
        }

        [Test]
        public void TheBloodDemandIsDrawnAsThatManyHeads()
        {
            var b = new Battle(GameData.Stages.First(s => s.Demand > 0));
            Assert.IsTrue(b.Start().Ok);
            var hud = Render(b, new HudState());
            Assert.AreEqual(b.Demand + 1, hud.Q(className: "moon-demand").childCount, "a fang and one head for each");
        }

        [Test]
        public void TheEndTurnRingCountsTheAlliesStillToAct()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s5"));
            Assert.IsTrue(b.Start().Ok);
            var all = b.Allies.Select(u => u.Id).ToList();
            VisualElement End() => Render(b, new HudState()).Q(className: "end-turn");
            Assert.AreEqual((all.Count, all.Count), (End().Q<SegmentRing>().On, End().Q<SegmentRing>().Count));
            Assert.IsTrue(b.Wait(all[0]).Ok);
            Assert.AreEqual((all.Count - 1, all.Count), (End().Q<SegmentRing>().On, End().Q<SegmentRing>().Count));
            Assert.AreEqual(Loc.T("hud.alliesLeft", all.Count - 1), End().Q<Label>(className: "turn-left").text);
            foreach (var id in all.Skip(1)) Assert.IsTrue(b.Wait(id).Ok);
            Assert.AreEqual(0, End().Q<SegmentRing>().On);
            Assert.AreEqual(Loc.T("hud.allActed"), End().Q<Label>(className: "turn-left").text);
        }

        [Test]
        public void TheNumbersWaitUntilTheEnemyTurnHasPlayed()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s5"));
            Assert.IsTrue(b.Start().Ok);
            var root = new VisualElement();
            var hud = new BattleHud(Art, null);
            string Stats(bool playing)
            {
                hud.Build(root, new BattleSession(b), new HudState { EnemyPlaying = playing }, new BattleActions());
                return string.Join(" ", root.Q(className: "goal-stats").Query<Label>().ToList().Select(l => l.text)) + " / " + root.Q<Label>(className: "log-last").text;
            }
            var before = Stats(false);
            var allies = b.Allies.Count();
            for (var i = 0; i < 20 && b.Allies.Count() == allies; i++) b.EndTurn();
            Assert.Less(b.Allies.Count(), allies, "the fight took someone");
            Assert.AreEqual(before, Stats(true));
            StringAssert.StartsWith(Loc.T("hud.turn", b.Turn) + " " + Loc.T("battle.allies") + " " + b.Allies.Count(), Stats(false));
        }

        [Test]
        public void TheMarkedUnitKeepsItsTargetIconWithoutRepeatingTheDrainWarningUnderTheMoon()
        {
            var columns = Enumerable.Range(0, Rules.MoonMax);
            var enemies = columns.Select(x => new Placement("skeleton", x, 3)).Append(new Placement(EnemyType.Vampire, 0, 0));
            var allies = columns.SelectMany(x => new[] { new Placement("pspear", x, 2), new Placement("pspear", x, 4) });
            var stage = new Stage("demo", new[] { "pspear" }, 99, 0, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0),
                Enumerable.Repeat(new string('.', Rules.MoonMax), 6).ToArray(), enemies.ToArray(), allies.ToArray());
            var b = new Battle(stage);
            Assert.IsTrue(b.Start().Ok);
            foreach (var ally in b.Allies.ToList()) Assert.IsTrue(b.Attack(ally.Id, b.UnitAt(new Hex(ally.Pos.Col, 3)).Id).Ok);
            b.EndTurn();
            b.EndTurn();
            Assert.IsNotNull(b.EatTarget);
            var root = Render(b, new HudState { Moon = b.Moon, Marks = b.Marks });
            Assert.IsNotNull(root.Q(className: "head-target"));
            Assert.IsNull(root.Q(className: "moon-state"));
        }

        [Test]
        public void ReopeningBattleRepaintsTheUnloadedMoon()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s5"));
            Assert.IsTrue(b.Start().Ok);
            var first = Render(b, new HudState());
            var face = first.Q(className: "moon-body")[0].style.backgroundImage.value.texture;
            Assert.IsFalse(EditorUtility.IsPersistent(face));
            UnityEngine.Object.DestroyImmediate(face);
            var second = Render(b, new HudState { Moon = Rules.MoonMax });
            Assert.IsTrue(second.Q(className: "moon-body")[0].style.backgroundImage.value.texture != null);
        }

        [TestCase("s5", false)]
        [TestCase("s20", true)]
        [TestCase("intro", false)]
        [TestCase("demo", false)]
        public void GoalKeepsTheCurrentStageVisibleDuringBattle(string id, bool enemyPlaying)
        {
            var stage = GameData.Stages.Single(s => s.Id == id);
            var b = new Battle(stage);
            Assert.IsTrue(b.Start().Ok);
            var hud = Render(b, new HudState { EnemyPlaying = enemyPlaying, Demo = id == "demo" });
            var chapter = id.StartsWith("s") ? Loc.Text(stage.Label) + " · " : "";
            Assert.AreEqual(chapter + Loc.Text(stage.Title), hud.Q<Label>(className: "goal-stage").text);
            Assert.AreEqual(Loc.Text(stage.Objective), hud.Q<Label>(className: "goal-text").text);
        }

        [Test]
        public void EnemyStancesAreReadableBeforeHoverAndChangeWhenThePackWakes()
        {
            var b = new Battle(Field(new Placement("skeleton", 2, 9, stance: Stance.Guard, group: "fence"), new Placement("skeleton", 6, 9, stance: Stance.Guard, group: "fence"),
                new Placement("skeleton", 4, 2, stance: Stance.Guard, group: "lair"), new Placement("skeleton", 8, 4)), null, new[] { new Placement("parcher", 2, 10) });
            var state = new HudState();
            var deploy = Render(b, state);
            Assert.AreEqual(b.Enemies.Count(), deploy.Query(className: "head-stance").ToList().Count);
            Assert.AreEqual(Loc.T("state.coffin", Rules.MoonWake), deploy.Q(className: "coffin").Q<Label>().text);
            Assert.IsFalse(deploy.Q(className: "coffin").parent.ClassListContains("head"));
            var guards = deploy.Query(className: "bi-guardink").ToList().Count;
            var charges = deploy.Query(className: "bi-chargeink").ToList().Count;
            Assert.Greater(charges, 0);
            Assert.GreaterOrEqual(guards, 2);
            Assert.IsTrue(b.Start().Ok);
            var archer = b.Allies.Single();
            var foe = b.UnitAt(new Hex(2, 9));
            Assert.AreEqual(Stance.Guard, foe.Stance);
            state.Hover = foe;
            var hud = Render(b, state);
            var badge = hud.Q(className: "head-hp").parent.Q(className: "head-stance");
            Assert.IsNotNull(badge.Q(className: "bi-guardink"));
            Assert.IsNull(badge.Q<Label>());
            Assert.IsTrue(b.Attack(archer.Id, foe.Id).Ok);
            var after = Render(b, new HudState());
            Assert.AreEqual(guards - 2, after.Query(className: "bi-guardink").ToList().Count);
            Assert.AreEqual(charges + 2, after.Query(className: "bi-chargeink").ToList().Count);
        }

        [Test]
        public void EscortShowsOnlyAnAvailableMove()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s6"));
            Assert.IsTrue(b.Start().Ok);
            var escort = b.Escort;
            VisualElement Ready(bool playing = false) => Render(b, new HudState { Hover = escort, EnemyPlaying = playing })
                .Q(className: "head-hp").parent.Q(className: "head-ready");
            var badge = Ready();
            Assert.AreEqual(1, badge.childCount);
            Assert.IsTrue(badge[0].ClassListContains("bi-movink"));
            Assert.IsNull(Ready(true));
            var lastStep = b.Reach(escort).First(x => x.Value == escort.MovLeft && b.UnitAt(x.Key) == null);
            Assert.IsTrue(b.Move(escort.Id, lastStep.Key).Ok);
            Assert.IsFalse(escort.Acted);
            Assert.IsNull(Ready());
        }

        [Test]
        public void AWindowLeavesOnlyTheHeadsAndTheMoonOfTheHud()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s5"));
            Assert.IsTrue(b.Start().Ok);
            var open = new HudState { Covered = true, Rows = new[] { Row(), Row(false), Row() }, RulesOpen = true, Asking = Ask.Restart };
            var hud = Render(b, open);
            foreach (var gone in new[] { "shade", "goal-stats", "log-last", "corner", "end-turn" }) Assert.IsNull(hud.Q(className: gone), gone);
            Assert.IsNotNull(hud.Q(className: "moon"));
            Assert.AreEqual(b.Units.Count(u => !u.Asleep), hud.Query(className: "head").ToList().Count);
            Assert.AreEqual(3, hud.Q("List").Query(className: "menu-row").ToList().Count);
            Assert.AreEqual(BattleScreen.RuleGroups.Sum(g => g.Terms.Length), hud.Q("Rules").Query(className: "rules-term").ToList().Count);
            Assert.IsNotNull(hud.Q("Ask Restart"));
            Assert.IsNotNull(Render(b, new HudState()).Q(className: "end-turn"));
        }

        static MenuRow Row(bool on = true, bool open = false) => new MenuRow { Name = "", Open = open, Press = on ? () => { } : (Action)null };

        [Test]
        public void TheListSkipsGreyRowsStopsAtItsEndsAndFollowsTheOpenWindow()
        {
            var rows = new[] { Row(), Row(false), Row(), Row(false) };
            Assert.AreEqual(2, MenuToolkit.Step(rows, 0, 1));
            Assert.AreEqual(2, MenuToolkit.Step(rows, 2, 1));
            Assert.AreEqual(0, MenuToolkit.Step(rows, 2, -1));
            Assert.AreEqual(0, MenuToolkit.Step(rows, 0, -1));
            Assert.AreEqual(2, MenuToolkit.Picked(rows, 2));
            Assert.AreEqual(0, MenuToolkit.Picked(rows, 3), "gone grey");
            Assert.AreEqual(0, MenuToolkit.Picked(rows, 7), "gone from the list");
            rows[2].Open = true;
            Assert.AreEqual(2, MenuToolkit.Picked(rows, 0));
        }

        [Test]
        public void AltUsesOneRowForBothValuesAboveAdjacentArchers()
        {
            var b = new Battle(Field(new Placement("skeletonArcher", 4, 4, stance: Stance.Hold), new Placement("skeletonArcher", 4, 5, stance: Stance.Hold)), null, new[] { new Placement("pspear", 4, 10) });
            b.Start();
            var archer = b.UnitAt(new Hex(4, 5));
            var hud = Render(b, new HudState { Hover = archer, Alt = true });
            var head = hud.Q(className: "head-hp").parent;
            var move = head.Q(className: "head-mov");
            CollectionAssert.AreEqual(new[] { archer.Mov.ToString(), archer.Rng.ToString() },
                move.Query<Label>(className: "whole").ToList().Select(l => l.text));
            Assert.AreEqual(b.Enemies.Count(u => !u.Asleep), hud.Query(className: "head-mov").ToList().Count);
            Assert.IsNull(head.Q(className: "head-stance"));
            Assert.Greater(move.style.bottom.value.value, 18f, "above the hovered health value");
        }
    }
}
