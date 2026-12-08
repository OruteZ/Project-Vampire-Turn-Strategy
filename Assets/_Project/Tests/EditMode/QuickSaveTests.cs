using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/ui/battle-hud.md 6-4 (#177).
    public class QuickSaveTests
    {
        [TearDown] public void BackToShipped() => GameData.Use(null);

        static Battle RoundTrip(Battle b) => Battle.Load(JsonUtility.FromJson<BattleSave>(JsonUtility.ToJson(b.Save())));

        static string Shot(Battle b) => $"{b.Phase} {b.Turn} {b.Moon}\n" + b.Snapshot(m => m.ToString());

        static void PlayATurn(Battle b)
        {
            if (b.Phase == Phase.Deploy) b.Start();
            foreach (var u in b.Allies.ToList())
            {
                if (b.Phase != Phase.Player) return;
                if (b.Enemies.ToList().Any(e => b.Attack(u.Id, e.Id).Ok)) continue;
                var to = b.Reach(u).Keys.FirstOrDefault(h => h != u.Pos);
                if (to != u.Pos) b.Move(u.Id, to);
            }
            if (b.Phase == Phase.Player) b.EndTurn();
        }

        [Test]
        public void ALoadedBattleMatchesTheSavedOneAndKeepsMatching()
        {
            var b = new Battle(GameData.Stages.First(s => s.Id != "demo"));
            for (var i = 0; i < 3 && b.Phase != Phase.Over; i++) PlayATurn(b);
            var loaded = RoundTrip(b);
            Assert.IsNotNull(loaded);
            Assert.AreEqual(Shot(b), Shot(loaded));
            PlayATurn(b);
            PlayATurn(loaded);
            Assert.AreEqual(Shot(b), Shot(loaded));
        }

        [Test]
        public void LampsMoundsAndTrapsComeBack()
        {
            var d = GameData.Current;
            var stage = new Stage("quicksaveTest", d.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0),
                Enumerable.Repeat(".......", 7).ToArray(), new[] { new Placement(EnemyType.Vampire, 6, 6), new Placement("skeleton", 3, 1) }, new Placement[0]);
            GameData.Use(new DataSet(d.Rules, d.Types, d.Upgrades, d.Minions, d.Stages.Append(stage).ToArray()));
            var b = new Battle(stage, null, new[] { new Placement("lamp", 1, 5), new Placement("gravedigger", 5, 5), new Placement("scout", 3, 4) });
            b.Start();
            var used = new System.Collections.Generic.HashSet<Hex>();
            foreach (var u in b.Allies.ToList())
            {
                var spot = b.Board.Neighbors(u.Pos).First(h => b.UnitAt(h) == null && b.Board.Walkable(h) && used.Add(h));
                if (u.Type == "lamp") Assert.IsTrue(b.SetLamp(u.Id, spot).Ok);
                if (u.Type == "gravedigger") Assert.IsTrue(b.HeapMound(u.Id, spot).Ok);
                if (u.Type == "scout") Assert.IsTrue(b.SetTrap(u.Id, spot).Ok);
            }
            var loaded = RoundTrip(b);
            Assert.IsNotNull(loaded);
            CollectionAssert.AreEquivalent(b.Board.Lamps, loaded.Board.Lamps);
            CollectionAssert.AreEqual(b.Board.Cells.Select(b.Board.At), loaded.Board.Cells.Select(loaded.Board.At));
            CollectionAssert.AreEquivalent(b.Traps.Select(t => t.Pos), loaded.Traps.Select(t => t.Pos));
            Assert.AreEqual(Shot(b), Shot(loaded));
        }

        [Test]
        public void ASaveThatNoLongerFitsLoadsAsNothing()
        {
            var b = new Battle(GameData.Stages.First(s => s.Id != "demo"));
            b.Start();
            var save = b.Save();
            save.orders = save.orders.Append("Wait 9999").ToArray();
            Assert.IsNull(Battle.Load(save), "no unit 9999");
            save = b.Save();
            save.stage = "noSuchStage";
            Assert.IsNull(Battle.Load(save));
        }

        [Test]
        public void EveryCommandIsReplayable()
        {
            var commands = typeof(Battle).GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.ReturnType == typeof(CommandResult)).Select(m => m.Name).Distinct();
            CollectionAssert.IsSubsetOf(commands, Battle.Replayable.ToList(), "a new Battle command must be kept and replayed (BattleSave.cs)");
        }
    }
}
