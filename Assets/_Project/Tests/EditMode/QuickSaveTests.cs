using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VampireSpawn.Core;

namespace VampireSpawn.Tests
{
    // docs/ui/battle-hud.md 6-4 (#177).
    public class QuickSaveTests : RuleTest
    {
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

        // The bot (tools/stage) looks ahead on forks, so a field Fork forgets would bend every measurement.
        [Test]
        public void AForkPlaysOnLikeItsBattleAndLeavesItAlone()
        {
            Shipped();
            foreach (var s in GameData.Current.CampaignStages)
            {
                var b = new Battle(s);
                for (var turn = 0; turn < 8 && b.Phase != Phase.Over; turn++)
                {
                    var before = Shot(b);
                    var fork = b.Fork();
                    PlayATurn(fork);
                    Assert.AreEqual(before, Shot(b), s.Id);
                    PlayATurn(b);
                    Assert.AreEqual(Shot(b), Shot(fork), s.Id);
                }
            }
        }

        [Test]
        public void ReplayingAnOldCampCrossingDoesNotOpenAnExtraDeployStep()
        {
            var d = GameData.Current;
            var camp = new[] { new Hex(3, 4) };
            var stage = new Stage("saveCamp", new[] { "pspear" }, 1, 0, 0, Goal.Boss, new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 0, 0),
                Enumerable.Repeat(".......", 7).ToArray(), new[] { new Placement(EnemyType.Vampire, 6, 0) }, new[] { new Placement("pspear", 3, 5) },
                triggers: new[] { new Trigger("camp", TriggerKind.Reach, 0, camp) },
                reinforcements: new[] { new Reinforcement("camp", 1, 0, camp) });
            GameData.Use(new DataSet(d.Rules, d.Types, d.Upgrades, d.Minions, d.Stages.Append(stage).ToArray()));
            var original = new Battle(stage);
            var id = original.Allies.Single().Id;
            var old = original.Save();
            old.orders = new[] { "Start", $"Move {id} 3 3", "EndTurn", $"Wait {id}", "EndTurn" };
            var b = Battle.Load(old);
            Assert.IsNotNull(b, "the old wait must still replay on the player turn");
            Assert.IsFalse(b.Fired("camp"));
            Assert.IsTrue(b.Move(id, new Hex(3, 5)).Ok);
            Assert.IsTrue(b.Fired("camp"), "new orders after loading use the new rule");
            b = RoundTrip(b);
            Assert.AreEqual(Phase.Player, b.Phase);
            b.EndTurn();
            b = RoundTrip(b);
            Assert.IsTrue(b.Reinforcing);
            Assert.IsTrue(b.Start().Ok);
            Assert.IsTrue(b.Move(id, camp[0]).Ok);
            Assert.AreEqual($"Move {id} 3 4", b.Orders.Last(), "ordinary moves keep the original format");
            b.EndTurn();
            Assert.AreEqual(Phase.Player, RoundTrip(b).Phase, "the camp opens only once");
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
        public void ASaveMadeOnOtherGameDataLoadsAsNothing()
        {
            var json = System.IO.File.ReadAllText(DataPath);
            GameData.Use(GameDataJson.Read(json));
            var save = new Battle(GameData.Stages[0]).Save();
            GameData.Use(GameDataJson.Read(json));
            Assert.IsNotNull(Battle.Load(save), "the same file read again");
            GameData.Use(GameDataJson.Read(json.Replace("\"Hp\": 16", "\"Hp\": 17")));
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
