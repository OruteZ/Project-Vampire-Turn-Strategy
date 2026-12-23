using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // #202 pilot: docs/systems/full-moon.md 11-16, boss-gimmicks.md 2, triggers.md 2-6.
    public class OverhaulPilotTests : RuleTest
    {
        static readonly string[] Open = Enumerable.Repeat(".........", 11).ToArray();

        static Battle Fight(Placement[] enemies, Placement[] allies, int demand = 0, Gimmick[] bars = null, int bossMov = 0, int bossAtk = 1)
        {
            var b = new Battle(new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0),
                new Boss(60, bossAtk, 0, bossMov, 5, bars), Open, enemies, new Placement[0], demand: demand), null, allies);
            b.Start();
            return b;
        }

        static Placement P(string kind, int col, int row) => new Placement(kind, col, row);
        static Unit At(Battle b, int col, int row) => b.UnitAt(new Hex(col, row));

        // Four deaths by the players' own hand fill the moon; the phase after that opens the coffin, the next one marks.
        internal static Battle Marked(int demand, int bossMov = 0)
        {
            var fodder = new[] { P("knight", 7, 9), P("pspear", 7, 10), P("pspear", 8, 10), P("pspear", 8, 9), P("pspear", 6, 10) };
            var b = Fight(new[] { P(EnemyType.Vampire, 0, 0) }, new[] { P("pspear", 0, 3), P("pspear", 0, 5), P("archer", 1, 7), P("archer", 0, 7), P("archer", 2, 7) }.Concat(fodder).ToArray(), demand, bossMov: bossMov);
            var knight = b.Allies.First(u => u.Type == "knight");
            for (var turn = 0; turn < 40 && b.Marks.Count == 0; turn++)
            {
                var near = b.Allies.FirstOrDefault(u => u.Type == "pspear" && u.Pos.Col >= 6 && b.InRange(knight, knight.Pos, u.Pos));
                if (b.Moon < 4 && near != null) b.Execute(knight.Id, near.Id);
                b.EndTurn();
            }
            return b;
        }

        [Test]
        public void ADemandTakesTheNearestUntilItIsFilledAndGrowsByOne()
        {
            var b = Marked(2);
            CollectionAssert.AreEqual(new[] { At(b, 0, 3).Id, At(b, 0, 5).Id }, b.Marks, "two spearmen of one population each");
            var (hp, risen, drained) = (b.Vampire.Hp, b.Stats.Risen, b.Stats.Drained);
            b.EndTurn();
            Assert.AreEqual(drained + 2, b.Stats.Drained);
            Assert.AreEqual(risen + 2, b.Stats.Risen);
            Assert.AreEqual(hp + 5, b.Vampire.Hp, "one heal however many are bitten");
            Assert.AreEqual(0, b.Moon);
            Assert.AreEqual(3, b.Demand);
        }

        [Test]
        public void NoDemandStillMarksOne() => Assert.AreEqual(1, Marked(0).Marks.Count);

        [TestCase(0), TestCase(1)]
        public void WithEveryMarkCutTheVampireActsInsteadOfResting(int demand)
        {
            var b = Marked(demand, bossMov: 3);
            var v = b.Vampire;
            var prey = b.Find(b.Marks.Single());
            foreach (var u in b.Allies.Where(u => u != prey).ToList())
                if (b.Find(prey.Id) != null) b.Execute(u.Id, prey.Id);
            Assert.IsNull(b.Find(prey.Id), "cut by the player's own hand");
            Assert.IsFalse(b.MoonActs);
            var (hp, at, health) = (v.Hp, v.Pos, b.Allies.Sum(u => u.Hp));
            b.EndTurn();
            Assert.AreEqual(hp, v.Hp, "no heal");
            Assert.AreEqual(0, b.Marks.Count);
            Assert.AreEqual(demand * 2, b.Demand, "a cut moon counts too");
            Assert.IsTrue(v.Pos != at || b.Allies.Sum(u => u.Hp) < health, "it moved or struck");
        }

        [Test]
        public void TheFrontOfAShieldedBossTakesOne()
        {
            var b = Fight(new[] { P(EnemyType.Vampire, 4, 5) }, new[] { P("knight", 4, 6), P("sword", 4, 4), P("archer", 4, 9), P("archer", 4, 2) }, bars: new[] { Gimmick.Shield });
            Assert.IsNull(b.Vampire.Facing, "no shield while asleep");
            b.EndTurn();
            var v = b.Vampire;
            Assert.AreEqual(1, Hex.Distance(v.Facing.Value, v.Pos));
            var south = v.Facing.Value.Row > v.Pos.Row;
            var (front, back) = south ? (At(b, 4, 6), At(b, 4, 4)) : (At(b, 4, 4), At(b, 4, 6));
            var (frontBow, backBow) = south ? (At(b, 4, 9), At(b, 4, 2)) : (At(b, 4, 2), At(b, 4, 9));
            Assert.AreEqual(1, b.Damage(front, v));
            Assert.AreEqual(1, b.Damage(frontBow, v));
            Assert.Greater(b.Damage(back, v), 1);
            Assert.Greater(b.Damage(backBow, v), 1);
            Assert.AreEqual(3, Battle.Front(v).Count());
            var facing = v.Facing;
            b.Attack(back.Id, v.Id);
            Assert.AreEqual(facing, v.Facing, "it does not turn during the player's turn");
        }

        static Battle Horns(params Placement[] allies) => Fight(new[]
        {
            P(EnemyType.Vampire, 0, 0),
            new Placement("skeleton", 4, 5, stance: Stance.Guard, alert: 3, group: "a", horn: "b"),
            new Placement("skeleton", 8, 0, stance: Stance.Guard, alert: 1, group: "b"),
            new Placement("skeleton", 6, 0, stance: Stance.Guard, alert: 1, group: "b", horn: "c"),
            new Placement("skeleton", 2, 0, stance: Stance.Guard, alert: 1, group: "c"),
        }, allies);

        [Test]
        public void AHornRaisedOnePhaseWakesTheNextPackTheNext()
        {
            var b = Horns(P("knight", 4, 8));
            var (horn, pack) = (At(b, 4, 5), At(b, 8, 0));
            Assert.AreEqual(1, horn.Mov);
            b.EndTurn();
            Assert.IsTrue(horn.Blowing);
            Assert.AreEqual(Stance.Guard, pack.Stance);
            b.EndTurn();
            Assert.IsFalse(horn.Blowing);
            Assert.AreEqual(Stance.Charge, pack.Stance);
            Assert.AreEqual(new Hex(8, 0), pack.Pos, "a called pack waits one phase");
            Assert.AreEqual(Stance.Guard, At(b, 6, 0).Stance, "the called pack's own hornblower stays");
            Assert.AreEqual(new Hex(4, 5), horn.Pos);
            b.EndTurn();
            Assert.AreNotEqual(new Hex(8, 0), pack.Pos);
        }

        [Test]
        public void AnyDamageLowersTheHorn()
        {
            var b = Horns(P("archer", 4, 8));
            var (horn, pack) = (At(b, 4, 5), At(b, 8, 0));
            b.EndTurn();
            Assert.IsTrue(horn.Blowing);
            Assert.IsTrue(b.Attack(b.Allies.Single().Id, horn.Id).Ok);
            Assert.IsFalse(horn.Blowing);
            b.EndTurn();
            Assert.IsTrue(horn.Blowing, "it starts over");
            Assert.AreEqual(Stance.Guard, pack.Stance);
        }
    }
}
