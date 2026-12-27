using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/systems/goals.md 3-6 (the ram), triggers.md 2 (enemies on a pedestal).
    public class SiegeTests : RuleTest
    {
        static readonly Hex Start = new Hex(4, 8), Goal = new Hex(4, 5);
        static readonly string[] Open = Enumerable.Repeat(".........", 11).ToArray();

        static Placement P(string kind, int col, int row, Stance stance = Stance.Charge) => new Placement(kind, col, row, stance: stance);

        static Stage Siege(Placement[] enemies, string[] map = null, int mov = 1, Goal goal = Core.Goal.Escort, Trigger[] triggers = null) =>
            new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, goal, new Bonus(BonusType.Losses, 9, 0), new Boss(9, 1, 0, 1, 1),
                map ?? Open, enemies, new Placement[0], new[] { SiegeTests.Goal }, escort: new EscortStats(9, 0, mov, Start, true), triggers: triggers);

        static Battle Fight(Stage s, params Placement[] allies)
        {
            var b = new Battle(s, null, allies);
            Assert.IsTrue(b.Start().Ok);
            return b;
        }

        static string[] With(int row, string line) => Open.Select((l, i) => i == row ? line : l).ToArray();
        static Unit On(Battle b, int col, int row) => b.UnitAt(new Hex(col, row));

        [Test]
        public void TheRamGoesOneHexATurnAndWinsOnTheLast()
        {
            // Rough ground on the way costs it nothing more.
            var b = Fight(Siege(new[] { P("skeleton", 0, 0, Stance.Hold) }, With(7, "....,....")), P("sword", 0, 10));
            for (var left = 3; left > 0; left--)
            {
                Assert.AreEqual(((Hex?)new Hex(4, 4 + left), left, false), b.Course());
                Assert.IsNull(b.Ending);
                b.EndTurn();
                Assert.AreEqual(new Hex(4, 4 + left), b.Escort.Pos);
            }
            Assert.AreEqual(Ending.Arrived, b.Ending);
            Assert.AreEqual(3, b.Turn, "it arrives before the third enemy phase");
        }

        [Test]
        public void AHealerMendsPeopleNotTheRam()
        {
            var b = Fight(Siege(new[] { P("skeleton", 4, 5) }), P("doctor", 5, 8), P("sword", 0, 10));
            b.EndTurn();
            Assert.Less(b.Escort.Hp, b.Escort.MaxHp);
            var doctor = b.Allies.Single(a => a.Type == "doctor");
            Assert.IsTrue(b.Move(doctor.Id, new Hex(5, 7)).Ok);
            Assert.LessOrEqual(Hex.Distance(doctor.Pos, b.Escort.Pos), Battle.MendRange(doctor));
            Assert.IsFalse(b.CanMend(doctor, b.Escort));
        }

        [Test]
        public void AUnitOrACorpseAheadStopsIt()
        {
            var body = Siege(new[] { P("skeleton", 0, 0, Stance.Hold), P(EnemyType.Corpse, 4, 6) });
            var b = Fight(body, P("sword", 4, 7));
            Assert.IsTrue(b.Course().Blocked, "an ally");
            b.EndTurn();
            Assert.AreEqual(Start, b.Escort.Pos);
            Assert.IsTrue(b.Move(b.Allies.Single().Id, new Hex(3, 7)).Ok);
            b.EndTurn();
            Assert.AreEqual(new Hex(4, 7), b.Escort.Pos);

            var foe = Fight(Siege(new[] { P("skeleton", 4, 7, Stance.Hold) }), P("sword", 0, 10));
            foe.EndTurn();
            Assert.AreEqual(Start, foe.Escort.Pos, "an enemy");
        }

        [Test]
        public void ACorpseAheadStopsItForThatTurn()
        {
            var b = Fight(Siege(new[] { P("skeleton", 0, 0, Stance.Hold), P(EnemyType.Corpse, 4, 7) }), P("sword", 0, 10));
            Assert.AreEqual((new Hex(4, 7), true), (b.Course().To.Value, b.Course().Blocked));
            b.EndTurn();
            Assert.AreEqual(Start, b.Escort.Pos);
        }

        [Test]
        public void ItTakesNoOrdersAndCannotBePicked()
        {
            var b = Fight(Siege(new[] { P("skeleton", 0, 0, Stance.Hold) }), P("sword", 0, 10));
            Assert.IsFalse(b.Move(b.Escort.Id, new Hex(4, 7)).Ok);
            Assert.IsFalse(b.Wait(b.Escort.Id).Ok);
            var s = new BattleSession(b);
            s.Click(Start);
            Assert.IsNull(s.Selected);
            Assert.AreEqual(b.Escort.Id, s.InspectUnit);
        }

        [Test]
        public void ItSetsOffReachTriggersInTheSameEnemyPhase()
        {
            var late = new Placement("skeleton", 0, 9, wave: "in", stance: Stance.Hold);
            var b = Fight(Siege(new[] { P("skeleton", 0, 0, Stance.Hold), late }, triggers: new[] { new Trigger("in", TriggerKind.Reach, 0, new[] { new Hex(4, 7) }) }), P("sword", 8, 10));
            b.EndTurn();
            Assert.IsNotNull(On(b, 0, 9));
        }

        [Test]
        public void AForkCarriesTheRamOn()
        {
            var b = Fight(Siege(new[] { P("skeleton", 0, 0) }), P("sword", 0, 10));
            var fork = b.Fork();
            for (var i = 0; i < 2; i++) { b.EndTurn(); fork.EndTurn(); }
            Assert.AreEqual(b.Snapshot(m => ""), fork.Snapshot(m => ""));
            Assert.AreEqual(new Hex(4, 6), fork.Escort.Pos);
        }

        [Test]
        public void OnlyShotsReachAPerchedEnemyAndItStaysUnderFire()
        {
            // From the tower a shot of 2 reaches 3 hexes and leaves it standing.
            var map = With(8, "_........");
            map[9] = "...W.....";
            var b = Fight(Siege(new[] { P("skeletonArcher", 0, 8, Stance.Hold) }, map), P("sword", 1, 8), P("parcher", 3, 9));
            var (foe, sword, archer) = (On(b, 0, 8), On(b, 1, 8), On(b, 3, 9));
            Assert.AreEqual(1, Hex.Distance(sword.Pos, foe.Pos));
            Assert.IsFalse(b.Attack(sword.Id, foe.Id).Ok);
            var s = new BattleSession(b);
            s.Click(sword.Pos);
            Assert.IsFalse(s.Overlay().Any(m => m.Mark == Mark.Atk));
            Assert.AreEqual(AimBlock.Perched, s.AimAt(foe.Pos).Value.Why);
            var hp = sword.Hp;
            Assert.IsTrue(b.Attack(archer.Id, foe.Id).Ok);
            Assert.Greater(Hex.Distance(archer.Pos, foe.Pos), foe.Rng);
            Assert.AreEqual(Stance.Hold, foe.Stance, "hit from outside its reach");
            b.EndTurn();
            Assert.AreEqual(new Hex(0, 8), foe.Pos);
            Assert.Less(sword.Hp, hp, "it still shoots");
        }

        [Test]
        public void TheDataCheckKnowsBoth()
        {
            string Problems(Stage s)
            {
                var d = GameData.Current;
                return string.Join("\n", new DataSet(d.Rules, d.Types, d.Upgrades, d.Minions, new[] { s }).Validate());
            }
            var gap = With(8, "_........");
            StringAssert.DoesNotContain("틈 칸", Problems(Siege(new[] { P("skeletonArcher", 0, 8, Stance.Hold) }, gap)));
            StringAssert.Contains("틈 칸", Problems(Siege(new[] { P("skeletonArcher", 0, 8) }, gap)), "not on hold");
            StringAssert.Contains("틈 칸", Problems(Siege(new[] { P("skeleton", 0, 8, Stance.Hold) }, gap)), "melee");
            StringAssert.Contains("틈 칸", Problems(Siege(new[] { new Placement("skeletonArcher", 0, 8, arrive: 2, stance: Stance.Hold) }, gap)), "a reinforcement");
            StringAssert.DoesNotContain("(Auto)", Problems(Siege(new Placement[0])));
            StringAssert.Contains("(Auto)", Problems(Siege(new Placement[0], mov: 2)));
            StringAssert.Contains("(Auto)", Problems(Siege(new Placement[0], goal: Core.Goal.Boss)));
        }
    }
}
