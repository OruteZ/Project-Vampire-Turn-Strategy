using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/ui/rule-cards.md 5: what a battle introduces, and when.
    public class MeetingTests : RuleTest
    {
        static readonly string[] Open = Enumerable.Repeat(".......", 12).ToArray();

        static Placement P(string kind, int col, int row, Stance stance = Stance.Hold, string group = null, string horn = null) =>
            new Placement(kind, col, row, stance: stance, alert: stance == Stance.Guard ? 2 : 0, group: group, horn: horn);

        static Battle Fight(string[] map, Boss boss, params Placement[] foes)
        {
            var b = new Battle(new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0),
                boss ?? new Boss(9, 1, 0, 0, 0), map, foes, new Placement[0]), null, new[] { P("sword", 3, 1), P("archer", 4, 0) });
            Assert.IsTrue(b.Start().Ok);
            return b;
        }

        static string Card(Battle b, bool more = true, params string[] seen) => Meeting.Next(b, seen.Contains, more)?.Card;
        static string[] With(int row, string line) => Open.Select((l, i) => i == row ? line : l).ToArray();

        [Test]
        public void ATowerIsIntroducedOnceWhenAnAllyIsNear()
        {
            Assert.AreEqual("tile:tower", Card(Fight(With(5, "...W..."), null, P(EnemyType.Vampire, 6, 11))));
            Assert.IsNull(Card(Fight(With(5, "...W..."), null, P(EnemyType.Vampire, 6, 11)), true, "tile:tower"));
            Assert.IsNull(Card(Fight(With(6, "...W..."), null, P(EnemyType.Vampire, 6, 11))), "five hexes off");
            Assert.IsNull(Card(Fight(With(5, "...W..."), null, P(EnemyType.Vampire, 6, 11)), false), "this turn had its card");
        }

        [Test]
        public void AHornComesBeforeEverythingAndEvenAfterThisTurnsCard()
        {
            Battle Horn(int row, Stance stance) => Fight(With(3, "...W..."), null, P(EnemyType.Vampire, 6, 11),
                P("skeleton", 3, row, stance, "first", "next"), P("skeleton", 0, 11, Stance.Guard, "next"));
            Assert.AreEqual("state:horn", Card(Horn(5, Stance.Guard), false), "within sight, still waiting");
            Assert.AreEqual("tile:tower", Card(Horn(10, Stance.Guard)), "too far to be met");
            Assert.AreEqual("state:horn", Card(Horn(10, Stance.Charge)), "awake");
        }

        [Test]
        public void ABossShowsTheTrickOfTheBarItIsOnAndThatItReels()
        {
            var b = Fight(Open, new Boss(4, 1, 0, 0, 0, new[] { Gimmick.Veil, Gimmick.Dance }), P(EnemyType.Vampire, 3, 2));
            Assert.AreEqual("state:veil", Card(b), "in its coffin, two hexes off");
            b.EndTurn();
            Assert.IsFalse(b.Vampire.Asleep);
            Assert.IsTrue(b.Attack(b.Allies.First(a => a.Type == "sword").Id, b.Vampire.Id).Ok);
            Assert.AreEqual("state:reeling", Card(b, false));
            Assert.AreEqual("state:dance", Card(b, true, "state:reeling", "state:veil"));
        }
    }
}
