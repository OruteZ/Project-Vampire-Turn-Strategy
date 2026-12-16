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
        static VisualElement Render(Battle b, HudState state)
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
            var root = new VisualElement();
            new BattleHud(art, null).Build(root, new BattleSession(b), state, new BattleActions());
            return root;
        }

        [Test]
        public void ReopeningBattleRebuildsTheUnloadedMoonShadow()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s5"));
            var first = Render(b, new HudState());
            var mask = first.Q(className: "moon-body")[1].style.backgroundImage.value.texture;
            Assert.IsFalse(EditorUtility.IsPersistent(mask));
            UnityEngine.Object.DestroyImmediate(mask);
            var second = Render(b, new HudState { Moon = Rules.MoonMax });
            var disk = second.Q(className: "moon-body");
            Assert.IsTrue(disk[0].style.backgroundImage.value.texture != null);
            Assert.IsTrue(disk[1].style.backgroundImage.value.texture != null);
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
            var goal = hud.Q(className: "goal-box");
            Assert.AreEqual(Loc.Text(stage.Label) + " · " + Loc.Text(stage.Title), goal.Q<Label>(className: "goal-stage").text);
        }

        [Test]
        public void EnemyStancesAreReadableBeforeHoverAndChangeWhenThePackWakes()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s1"), null, new[] { new Placement("parcher", 2, 10) });
            var state = new HudState();
            var deploy = Render(b, state);
            var tags = deploy.Query<Label>(className: "head-stance").ToList().Select(l => l.text).ToArray();
            Assert.AreEqual(b.Enemies.Count(), tags.Length);
            CollectionAssert.Contains(tags, Loc.T("state.coffin", Rules.MoonWake));
            Assert.IsFalse(deploy.Q(className: "coffin").parent.ClassListContains("head"));
            CollectionAssert.Contains(tags, Loc.T("tag.charge"));
            var guard = Loc.T("state.guard", 4);
            Assert.IsTrue(b.Start().Ok);
            var archer = b.Allies.Single();
            var foe = b.UnitAt(new Hex(2, 9));
            Assert.AreEqual(Stance.Guard, foe.Stance);
            state.Hover = foe;
            var hud = Render(b, state);
            var label = hud.Q(className: "head-hp").parent.Q<Label>(className: "head-stance");
            Assert.AreEqual(guard, label.text);
            Assert.IsTrue(b.Attack(archer.Id, foe.Id).Ok);
            var after = Render(b, new HudState()).Query<Label>(className: "head-stance").ToList();
            Assert.AreEqual(tags.Count(t => t == guard) - 2, after.Count(l => l.text == guard));
            Assert.AreEqual(tags.Count(t => t == Loc.T("tag.charge")) + 2, after.Count(l => l.text == Loc.T("tag.charge")));
        }

        [Test]
        public void AltUsesOneRowForBothValuesAboveAdjacentArchers()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s5"));
            b.Start();
            var archer = b.UnitAt(new Hex(12, 8));
            var hud = Render(b, new HudState { Hover = archer, Alt = true });
            var head = hud.Q(className: "head-hp").parent;
            var move = head.Q(className: "head-mov");
            CollectionAssert.AreEqual(new[] { archer.Mov.ToString(), archer.Rng.ToString() },
                move.Query<Label>().ToList().Select(l => l.text));
            Assert.AreEqual(b.Enemies.Count(u => !u.Asleep), hud.Query(className: "head-mov").ToList().Count);
            Assert.IsNull(head.Q(className: "head-stance"));
            Assert.Greater(move.style.bottom.value.value, 18f, "above the hovered health value");
        }
    }
}
