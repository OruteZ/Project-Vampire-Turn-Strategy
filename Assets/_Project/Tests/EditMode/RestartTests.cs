using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    // docs/ui/battle-hud.md 6-2.
    public class RestartTests
    {
        [TearDown] public void BackToShipped() => GameData.Use(null);

        [Test]
        public void RestartingFromTheStartFormationIsTurnOneWithTheSameAlliesAndNoMoon()
        {
            var stage = GameData.Stages[0];
            var b = new Battle(stage, null, stage.Sample);
            b.Start();
            var start = b.Allies.Select(u => u.Type + "@" + u.Pos).OrderBy(x => x).ToArray();
            var u0 = b.Allies.First();
            var to = b.Reach(u0).Keys.First(h => !h.Equals(u0.Pos));
            Assert.IsTrue(b.Move(u0.Id, to).Ok);
            b.EndTurn();
            Assert.Greater(b.Turn, 1);

            var again = new Battle(stage, null, b.StartFormation);
            again.Start();
            Assert.AreEqual(1, again.Turn);
            Assert.AreEqual(0, again.Moon);
            Assert.AreEqual(Phase.Player, again.Phase);
            CollectionAssert.AreEqual(start, again.Allies.Select(u => u.Type + "@" + u.Pos).OrderBy(x => x).ToArray());
        }
    }
}
