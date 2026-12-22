using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    public class GraveBurrowBadgeTests : RuleTest
    {
        // docs/systems/boss-gimmicks.md 4-3
        [Test]
        public void ABurrowOnAShutGraveReadsBlockedInsteadOfCountingDown()
        {
            var foes = new[] { new Placement(EnemyType.Vampire, 4, 0), new Placement("skeleton", 1, 5, arrive: 2, every: 3), new Placement("skeleton", 7, 5, arrive: 2, every: 3) };
            var boss = new Boss(9, 1, 0, 0, 5, new[] { Gimmick.Graves }, null, new[] { new Hex(1, 5), new Hex(7, 5) });
            var b = new Battle(new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0),
                boss, Enumerable.Repeat(".........", 11).ToArray(), foes, new Placement[0]), null, new[] { new Placement("sword", 1, 5) });
            Assert.AreEqual(WaveWhen.Shut, BattleScreen.When(b, foes[1]).When);
            Assert.AreEqual(WaveWhen.Turn, BattleScreen.When(b, foes[2]).When);
        }
    }
}
