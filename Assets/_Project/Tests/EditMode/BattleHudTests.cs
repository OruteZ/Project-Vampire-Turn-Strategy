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
    }
}
