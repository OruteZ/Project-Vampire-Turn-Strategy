using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // #202: docs/systems/spawn.md 7, docs/systems/waves.md 8-11, docs/content/units.md 3-2 (등불 든 이, 흙더미).
    public class RiseBurrowLanternTests : RuleTest
    {
        static readonly string[] Open = Enumerable.Repeat(".......", 7).ToArray();

        static Stage Field(Placement[] enemies, int bossAtk = 1, int bossMov = 0, string[] map = null) =>
            new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
                new Bonus(BonusType.AllMinions, 0, 0), new Boss(30, bossAtk, 0, bossMov, 8), map ?? Open, enemies, new Placement[0]);

        static Placement P(string kind, int col, int row) => new Placement(kind, col, row);

        static Placement P(string kind, Hex h) => new Placement(kind, h.Col, h.Row);

        static void Rules(int moonMax, int moonWake)
        {
            var d = GameData.Current;
            GameData.Use(new DataSet(new RuleSet(d.Rules.DrainHeal, moonMax, moonWake, d.Rules.MendRange), d.Types, d.Upgrades, d.Minions, d.Stages));
        }

        static readonly Hex Lair = new Hex(3, 0);

        // A line of allies stepping away from the vampire's hex: each touches only the one before and the one after.
        static Hex[] Line(int count)
        {
            var board = new Board(Open);
            var line = new List<Hex> { Lair };
            for (var i = 0; i < count; i++)
                line.Add(board.Neighbors(line[i]).First(n => board.InBounds(n) && line.Take(i).All(h => Hex.Distance(h, n) >= 2)));
            return line.Skip(1).ToArray();
        }

        static int Index(List<BattleEvent> events, BattleEventKind kind, System.Func<BattleEvent, bool> which) => events.FindIndex(e => e.Kind == kind && which(e));

        [Test]
        public void AnAllyFelledInTheDarkRisesAtOnceAndActsAfterTheVampire()
        {
            Rules(moonMax: 9, moonWake: 0);
            var at = Line(2);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, Lair) }, bossAtk: 99), null, new[] { P("sword", at[0]), P("pspear", at[1]) });
            var sword = b.UnitAt(at[0]);
            var spear = b.UnitAt(at[1]);
            b.Start();
            b.EndTurn();
            var events = b.EndTurn().Events.ToList();
            var spawn = b.UnitAt(at[0]);
            Assert.AreEqual(Role.Spawn, spawn?.Role, "it stood up where it fell");
            Assert.AreEqual(sword.Name, spawn.Origin);
            Assert.IsEmpty(b.Corpses, "no body in between");
            Assert.AreEqual(1, b.Stats.Risen);
            var bite = Index(events, BattleEventKind.Hit, e => e.UnitId == sword.Id);
            var rose = Index(events, BattleEventKind.Rose, e => e.UnitId == spawn.Id);
            var blow = Index(events, BattleEventKind.Hit, e => e.UnitId == spear.Id && e.OtherId == spawn.Id);
            Assert.Less(bite, rose);
            Assert.Less(rose, blow, "it acts that same enemy phase, after the vampire whose turn comes last");
            Assert.AreEqual(sword.Id, events[rose].OtherId, "the view finds the fallen model by the ally's id");
            Assert.Less(spear.Hp, spear.MaxHp);
        }

        [Test]
        public void ASpawnsKillRisesTooAndTheChainRunsOnInThePhase()
        {
            Rules(moonMax: 9, moonWake: 0);
            var at = Line(3);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, Lair) }, bossAtk: 99), null, new[] { P("sword", at[0]), P("parcher", at[1]), P("pspear", at[2]) });
            var spear = b.UnitAt(at[2]);
            b.Start();
            b.EndTurn();
            var events = b.EndTurn().Events.ToList();
            Assert.AreEqual(Role.Spawn, b.UnitAt(at[0])?.Role);
            Assert.AreEqual(Role.Spawn, b.UnitAt(at[1])?.Role, "the archer the first spawn felled rose as well");
            Assert.AreEqual(2, events.Count(e => e.Kind == BattleEventKind.Rose));
            Assert.Less(Index(events, BattleEventKind.Rose, e => e.At == at[1]),
                Index(events, BattleEventKind.Hit, e => e.UnitId == spear.Id && e.OtherId == b.UnitAt(at[1]).Id), "and struck in the same phase");
            Assert.Less(spear.Hp, spear.MaxHp);
            Assert.AreEqual(Phase.Player, b.Phase);
        }

        // docs/systems/full-moon.md 6
        [Test]
        public void ABittenAllyRisesWhereItWasBittenAndActsThatPhase()
        {
            Rules(moonMax: 0, moonWake: 0);
            var at = Line(3);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, Lair) }), null, new[] { P("parcher", at[1]), P("pspear", at[2]) });
            var archer = b.UnitAt(at[1]);
            var spear = b.UnitAt(at[2]);
            var v = b.Vampire;
            b.Start();
            b.EndTurn();
            b.EndTurn();
            Assert.AreEqual(archer.Id, b.EatTarget);
            var events = b.EndTurn().Events.ToList();
            var spawn = b.UnitAt(at[1]);
            Assert.AreEqual(Role.Spawn, spawn?.Role);
            var rose = Index(events, BattleEventKind.Rose, e => e.UnitId == spawn.Id);
            Assert.Less(Index(events, BattleEventKind.Died, e => e.UnitId == archer.Id), rose);
            Assert.Less(rose, Index(events, BattleEventKind.Hit, e => e.UnitId == spear.Id && e.OtherId == spawn.Id), "it acts that phase");
        }

        // docs/systems/spawn.md 7-1
        [Test]
        public void AnAllyFelledBesideAGravediggerLiesThereUntilTheNextEnemyPhase()
        {
            Rules(moonMax: 9, moonWake: 0);
            var at = Line(3);
            Battle Felled(Hex digger)
            {
                var b = new Battle(Field(new[] { P(EnemyType.Vampire, Lair) }, bossAtk: 99), null, new[] { P("sword", at[0]), P("gravedigger", digger) });
                b.Start();
                b.EndTurn();
                b.EndTurn();
                return b;
            }
            Assert.AreEqual(1, Felled(at[2]).Stats.Risen, "two hexes off is not beside");

            var b = Felled(at[1]);
            var body = b.Corpses.Single();
            Assert.AreEqual(at[0], body.Pos);
            Assert.AreEqual(0, b.Stats.Risen);
            Assert.AreEqual(b.Allies.Single().MaxHp, b.Allies.Single().Hp, "nothing rose to strike the gravedigger");
            var fork = b.Fork();
            Assert.IsTrue(fork.Bury(fork.Allies.Single().Id, body.Id).Ok);
            fork.EndTurn();
            Assert.AreEqual(0, fork.Stats.Risen, "buried in time");
            var events = b.EndTurn().Events.ToList();
            Assert.AreEqual(1, b.Stats.Risen);
            Assert.IsTrue(events.Any(e => e.Kind == BattleEventKind.Rose && e.At == at[0]));
        }

        [Test]
        public void ABittenAllyLiesBesideAGravediggerToo()
        {
            Rules(moonMax: 0, moonWake: 0);
            var at = Line(3);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, Lair) }, bossMov: 0), null, new[] { P("parcher", at[1]), P("gravedigger", at[2]) });
            b.Start();
            for (var i = 0; i < 3; i++) b.EndTurn();
            Assert.AreEqual(1, b.Stats.Drained);
            Assert.AreEqual(at[1], b.Corpses.Single().Pos);
        }

        // docs/systems/light.md 2-1
        [Test]
        public void AnAllyStruckDownInTheLightDoesNotRise()
        {
            Rules(moonMax: 9, moonWake: 0);
            var map = Open.ToArray();
            map[5] = "...T...";
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 3, 3) }, bossAtk: 99, map: map), null, new[] { P("pspear", 3, 4), P("pspear", 0, 0) });
            Assert.IsTrue(b.Board.Lit(new Hex(3, 4)));
            b.Start();
            b.EndTurn();
            b.EndTurn();
            Assert.IsNull(b.UnitAt(new Hex(3, 4)));
            Assert.AreEqual(0, b.Stats.Risen);
            Assert.IsEmpty(b.Corpses);
        }

        // docs/systems/waves.md 8, 10, 11
        [Test]
        public void ABurrowSendsAMinionEveryFewPhasesForTheWholeBattle()
        {
            var burrow = new Placement("skeleton", 0, 0, arrive: 2, every: 2);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6), burrow }), null, new[] { P("knight", 6, 0) });
            Assert.IsEmpty(b.Stage.Minions, "a burrow is not counted among the stage's minions");
            Assert.IsTrue(b.BonusMet, "nor held against all minions slain");
            b.Start();
            var came = new List<int>();
            for (var turn = 1; turn <= 6; turn++)
            {
                Assert.AreEqual(turn + turn % 2, b.NextArrival(burrow), "turn " + turn);
                came.Add(b.EndTurn().Events.Count(e => e.Kind == BattleEventKind.Arrived));
            }
            CollectionAssert.AreEqual(new[] { 0, 1, 0, 1, 0, 1 }, came);
            Assert.AreEqual(1, b.Pending.Count, "the burrow stays");
            Assert.AreEqual(3, b.Enemies.Count(e => e.Kind == "skeleton"));
        }

        // docs/systems/waves.md 9
        [Test]
        public void NoOneShutsABurrowAndMinionsItCouldNotPlacePileUp()
        {
            var open = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 3, arrive: 1, every: 1) }), null, new[] { P("knight", 3, 3) });
            open.Start();
            open.EndTurn();
            Assert.AreEqual(1, Hex.Distance(new Hex(3, 3), open.Enemies.Single(e => e.Kind == "skeleton").Pos), "an ally on the burrow does not shut it");

            var mouth = new Hex(0, 0);
            var burrow = new Placement("skeleton", mouth.Col, mouth.Row, arrive: 1, every: 1);
            var board = new Board(Open);
            var ring = board.Cells.Where(h => Hex.Distance(h, mouth) <= 2).ToArray();
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6), burrow }), null, ring.Select(h => P("scout", h)).ToArray());
            b.Start();
            b.EndTurn();
            b.EndTurn();
            Assert.IsFalse(b.Enemies.Any(e => e.Kind == "skeleton"), "every hex within two is taken");
            Assert.AreEqual(b.Turn, b.NextArrival(burrow), "the one held back comes as soon as it can");
            foreach (var u in b.Allies.OrderByDescending(u => Hex.Distance(u.Pos, mouth)).ToList())
            {
                var to = b.Reach(u).Keys.Where(h => Hex.Distance(h, mouth) >= 3).OrderBy(h => Hex.Distance(h, u.Pos)).First();
                Assert.IsTrue(b.Move(u.Id, to).Ok);
            }
            var came = b.EndTurn().Events.Count(e => e.Kind == BattleEventKind.Arrived);
            Assert.AreEqual(3, came, "two held back and this phase's one");
        }

        // docs/content/units.md 3-2 등불 든 이
        [Test]
        public void ALamplighterCarriesItsLightUntilItFalls()
        {
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6) }), null, new[] { P("lamp", 3, 3), P("sword", 3, 4) });
            var lamp = b.UnitAt(new Hex(3, 3));
            Assert.IsTrue(lamp.Has(Ability.Lantern), "a lamplighter's base skill");
            b.Start();
            var from = lamp.Pos;
            Assert.IsTrue(b.Board.Lit(from) && b.Board.Neighbors(from).Where(b.Board.InBounds).All(h => b.Board.Lit(h)));
            Assert.IsFalse(b.Board.Cells.Where(h => Hex.Distance(h, from) == 2).Any(h => b.Board.Lit(h)));
            var to = b.Reach(lamp).Keys.First(h => Hex.Distance(h, from) == 2 && Hex.Distance(h, new Hex(3, 4)) == 1);
            Assert.IsTrue(b.Move(lamp.Id, to).Ok);
            Assert.IsFalse(b.Board.Lit(from), "the light went with it");
            Assert.IsTrue(b.Board.Lit(to));
            Assert.IsTrue(b.Execute(b.UnitAt(new Hex(3, 4)).Id, lamp.Id).Ok);
            Assert.IsNull(b.UnitAt(to));
            Assert.IsFalse(b.Board.Lit(to), "gone once it falls");
        }

        // docs/systems/full-moon.md 4, ai.md 5-1
        [Test]
        public void ALamplightersLightDoesNotCountForEveryoneLitButStillPutsThemLast()
        {
            Rules(moonMax: 0, moonWake: 0);
            Battle Marked(params Placement[] allies)
            {
                var m = new Battle(Field(new[] { P(EnemyType.Vampire, Lair) }), null, allies);
                m.Start();
                m.EndTurn();
                return m;
            }
            var near = new Hex(3, 2);
            var b = Marked(P("pspear", near), P("lamp", 3, 3), P("pspear", 3, 6));
            Assert.IsTrue(b.Board.Lit(near));
            Assert.AreEqual(b.UnitAt(new Hex(3, 6)).Id, b.Watched().Single().Id, "one out of every light goes first, though farther");
            b.EndTurn();
            Assert.AreEqual(b.UnitAt(new Hex(3, 6)).Id, b.EatTarget);

            var lit = Marked(P("pspear", near), P("lamp", 3, 3));
            Assert.IsTrue(lit.Allies.All(u => lit.Board.Lit(u.Pos)));
            Assert.AreEqual(lit.UnitAt(near).Id, lit.Watched().Single().Id, "all lit only by the lamplighter: it still marks");
            lit.EndTurn();
            Assert.AreEqual(lit.UnitAt(near).Id, lit.EatTarget);
        }

        [Test]
        public void TheLamplightersLightKeepsItAndItsNeighboursFromRisingButASpawnDoesNotCarryIt()
        {
            Rules(moonMax: 9, moonWake: 0);
            var at = Line(2);
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, Lair) }, bossAtk: 99, bossMov: 1), null, new[] { P("pspear", at[0]), P("lamp", at[1]) });
            b.Start();
            b.EndTurn();
            b.EndTurn();
            Assert.IsNull(b.UnitAt(at[0]), "struck beside the lamplighter");
            b.EndTurn();
            Assert.IsFalse(b.Allies.Any(), "then the lamplighter, in its own light");
            Assert.AreEqual(0, b.Stats.Risen);

            Rules(moonMax: 0, moonWake: 0);
            var bitten = new Battle(Field(new[] { P(EnemyType.Vampire, Lair) }), null, new[] { P("lamp", at[1]) });
            bitten.Start();
            bitten.EndTurn();
            bitten.EndTurn();
            bitten.EndTurn();
            var spawn = bitten.UnitAt(at[1]);
            Assert.AreEqual(Role.Spawn, spawn?.Role, "a bite raises it even in light");
            Assert.IsFalse(spawn.Has(Ability.Lantern));
            Assert.IsFalse(bitten.Board.Lit(spawn.Pos), "the light did not pass to the spawn");
        }

        // docs/content/units.md 3-2 흙더미
        [Test]
        public void AMoundCannotBuryABrazierOrATower()
        {
            var map = Open.ToArray();
            map[0] = "B.W....";
            var b = new Battle(Field(new[] { P(EnemyType.Vampire, 6, 6) }, map: map), null, new[] { P("gravedigger", 1, 0) });
            b.Start();
            var g = b.UnitAt(new Hex(1, 0));
            Assert.IsFalse(b.CanMound(g, new Hex(0, 0)), "brazier");
            Assert.IsFalse(b.CanMound(g, new Hex(2, 0)), "tower");
            Assert.IsFalse(b.HeapMound(g.Id, new Hex(2, 0)).Ok);
            Assert.IsTrue(b.CanMound(g, new Hex(1, 1)), "plain ground still takes one");
        }
    }
}
