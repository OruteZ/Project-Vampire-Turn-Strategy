using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VampireSpawn.Core;
using VampireSpawn.Game;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    // docs/ui/battle-hud.md 6-5 (#177): what the save and load windows show for the slot files.
    public class SaveRowsTests
    {
        static readonly DateTime At = new DateTime(2026, 12, 8, 21, 47, 0, DateTimeKind.Utc);

        static Stage S => GameData.Stages.First(s => s.Id != "demo");

        static SlotFile Slot(string stage, string step = SlotFile.Player, int turn = 5, DateTime? at = null) =>
            new SlotFile { savedAt = (at ?? At).ToString("o"), step = step, turn = turn, battle = new BattleSave { stage = stage } };

        static SlotFile[] Nine(params (int slot, SlotFile file)[] filled)
        {
            var all = new SlotFile[SaveSlots.Count];
            foreach (var (slot, file) in filled) all[slot] = file;
            return all;
        }

        static SaveRow[] Rows(params (int, SlotFile)[] filled) => SaveRows.Rows(Nine(filled), At, TimeZoneInfo.Utc);

        [Test]
        public void AnEmptySlotSaysSoAndHasNoSecondLine()
        {
            var rows = Rows();
            Assert.AreEqual(19, rows.Length);
            Assert.That(rows.Select(r => r.Slot), Is.EqualTo(Enumerable.Range(0, 19)));
            Assert.That(rows.All(r => r.State == SlotState.Empty && r.Stage == "빈 자리" && r.Step == "" && r.Time == ""));
        }

        [Test]
        public void AFullSlotShowsStageStepAndTime()
        {
            var r = Rows((3, Slot(S.Id)))[3];
            Assert.AreEqual(SlotState.Full, r.State);
            Assert.AreEqual(Loc.Text(S.Label) + " · " + Loc.Text(S.Title), r.Stage);
            Assert.AreEqual("5턴", r.Step);
            Assert.AreEqual("오늘 21:47", r.Time);
        }

        [Test]
        public void AStageTheDataNoLongerHasIsUnknownWithOnlyItsTime()
        {
            var r = Rows((1, Slot("noSuchStage")))[1];
            Assert.AreEqual(SlotState.Unknown, r.State);
            Assert.AreEqual("알 수 없는 장", r.Stage);
            Assert.AreEqual("", r.Step);
            Assert.AreEqual("오늘 21:47", r.Time);
        }

        [Test]
        public void TheThreeStepsReadDeployReinforceAndTurn()
        {
            var rows = Rows((1, Slot(S.Id, SlotFile.Deploy, 1)), (2, Slot(S.Id, SlotFile.Reinforce, 3)), (3, Slot(S.Id, SlotFile.Player, 12)));
            Assert.AreEqual("배치", rows[1].Step);
            Assert.AreEqual("증원 배치", rows[2].Step);
            Assert.AreEqual("12턴", rows[3].Step);
        }

        [Test]
        public void TheTimeSaysTodayAndYesterdayThenTheDateOfTheLocalZone()
        {
            string Seen(DateTime now, TimeZoneInfo zone = null) => SaveRows.Rows(Nine((1, Slot(S.Id))), now, zone ?? TimeZoneInfo.Utc)[1].Time;
            Assert.AreEqual("오늘 21:47", Seen(At.AddHours(2)));
            Assert.AreEqual("어제 21:47", Seen(At.AddHours(3)), "past midnight");
            Assert.AreEqual("12.08 21:47", Seen(At.AddDays(2)));
            Assert.AreEqual("2026.12.08", Seen(At.AddDays(40)), "next year");
            Assert.AreEqual("12.08 21:47", Seen(At.AddDays(-1)), "the clock was set back");
            var seoul = TimeZoneInfo.CreateCustomTimeZone("plus9", TimeSpan.FromHours(9), "plus9", "plus9");
            Assert.AreEqual("오늘 06:47", Seen(At.AddHours(3), seoul));
        }

        [Test]
        public void TheFirstQuickSaveFormatShowsItsFileTimeAndNoStep()
        {
            var old = JsonUtility.ToJson(new BattleSave { stage = S.Id, upgrades = new string[0], formation = new string[0], orders = new string[0] });
            var f = SaveSlots.Parse(old, At);
            Assert.IsNotNull(f);
            Assert.AreEqual(S.Id, f.battle.stage);
            var r = SaveRows.Rows(Nine((0, f)), At, TimeZoneInfo.Utc)[0];
            Assert.AreEqual(SlotState.Full, r.State);
            Assert.AreEqual("", r.Step);
            Assert.AreEqual("오늘 21:47", r.Time);
            Assert.AreEqual(Loc.Text(S.Label), SaveRows.Latest(new[] { r }));
        }

        [Test]
        public void ASlotFileRoundTripsAndBrokenJsonReadsAsEmpty()
        {
            var f = SaveSlots.Parse(JsonUtility.ToJson(Slot(S.Id, SlotFile.Reinforce, 4)), DateTime.UtcNow);
            Assert.AreEqual(SlotFile.Reinforce, f.step);
            Assert.AreEqual(4, f.turn);
            Assert.AreEqual(S.Id, f.battle.stage);
            Assert.IsNull(SaveSlots.Parse("{ not json", DateTime.UtcNow));
            Assert.IsNull(SaveSlots.Parse("{}", DateTime.UtcNow));
        }

        [Test]
        public void SaveOpensOnTheFirstEmptyNumberedSlotElseTheOldest()
        {
            Assert.AreEqual(1, SaveRows.FirstPick(SlotWindow.Save, Rows((0, Slot(S.Id)))));
            Assert.AreEqual(3, SaveRows.FirstPick(SlotWindow.Save, Rows((1, Slot(S.Id)), (2, Slot(S.Id)))));
            var full = Enumerable.Range(1, 8).Select(i => (i, Slot(S.Id, at: At.AddHours(i == 6 ? -5 : i)))).ToArray();
            Assert.AreEqual(6, SaveRows.FirstPick(SlotWindow.Save, Rows(full)));
        }

        [Test]
        public void LoadOpensOnTheNewestFullSlotAndArrowsSkipEmptyOnes()
        {
            var rows = Rows((0, Slot(S.Id, at: At.AddHours(2))), (4, Slot(S.Id, at: At)), (7, Slot(S.Id, at: At.AddHours(1))));
            Assert.AreEqual(0, SaveRows.FirstPick(SlotWindow.Load, rows));
            Assert.AreEqual(4, SaveRows.Step(SlotWindow.Load, rows, 0, 1));
            Assert.AreEqual(7, SaveRows.Step(SlotWindow.Load, rows, 4, 1));
            Assert.AreEqual(7, SaveRows.Step(SlotWindow.Load, rows, 7, 1), "stops at the end");
            Assert.AreEqual(0, SaveRows.Step(SlotWindow.Load, rows, 0, -1));
            Assert.AreEqual(1, SaveRows.Step(SlotWindow.Save, rows, 1, -1), "the quick slot cannot be pressed in the save window");
        }

        [Test]
        public void AutosavesLoadButNeverTakeAManualSave()
        {
            var rows = Rows((8, Slot(S.Id)), (9, Slot(S.Id, at: At.AddHours(1))), (18, Slot(S.Id)));
            Assert.IsTrue(SaveRows.Pressable(SlotWindow.Load, rows[9]));
            Assert.IsFalse(SaveRows.Pressable(SlotWindow.Save, rows[9]));
            Assert.AreEqual(8, SaveRows.Step(SlotWindow.Save, rows, 8, 1), "the save window stops at slot 8");
            Assert.AreEqual(9, SaveRows.Step(SlotWindow.Load, rows, 8, 1));
            Assert.AreEqual(9, SaveRows.FirstPick(SlotWindow.Load, rows));
        }

        // 6-5 1-1: each autosave pushes the older ones down a slot and the eleventh falls off.
        [Test]
        public void AutosavesShiftDownAndKeepTen()
        {
            var dir = System.IO.Path.Combine(Application.temporaryCachePath, "autosave-test");
            if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            System.IO.Directory.CreateDirectory(dir);
            SaveSlots.Folder = dir;
            try
            {
                var b = new Battle(S);
                SaveSlots.WriteAuto(b);
                SaveSlots.Write(9, Slot(S.Id, turn: 99));
                for (var i = 0; i < 9; i++) SaveSlots.WriteAuto(b);
                Assert.AreEqual(99, SaveSlots.Read(18).turn);
                Assert.That(Enumerable.Range(9, 9).All(s => SaveSlots.Read(s) != null && SaveSlots.Read(s).turn != 99));
                SaveSlots.WriteAuto(b);
                Assert.That(Enumerable.Range(9, 10).All(s => SaveSlots.Read(s).turn != 99));
                Assert.AreEqual(10, System.IO.Directory.GetFiles(dir, "auto*.json").Length);
            }
            finally
            {
                SaveSlots.Folder = null;
                System.IO.Directory.Delete(dir, true);
            }
        }

        [Test]
        public void TheMenuLoadLineIsTheNewestSaveLabelAndStep()
        {
            var rows = Rows((2, Slot(S.Id, SlotFile.Player, 5, At)), (5, Slot(S.Id, SlotFile.Deploy, 1, At.AddMinutes(-1))));
            Assert.AreEqual(Loc.Text(S.Label) + " · 5턴", SaveRows.Latest(rows));
            Assert.AreEqual("", SaveRows.Latest(Rows()));
        }

        // battle-hud.md 6-5 3-1.
        [Test]
        public void ASavedCampaignIsARowOfItsOwnAndNeverTheBattleToContinue()
        {
            var c = new Campaign();
            c.Finish(Campaign.Stages[0], true, false);
            var f = SaveSlots.Parse(JsonUtility.ToJson(SlotFile.Of(c, At.AddMinutes(5))), DateTime.UtcNow);
            Assert.AreEqual(c.ToJson(), f.campaign);
            var rows = Rows((2, Slot(S.Id, at: At)), (3, f));
            Assert.AreEqual(SlotState.Full, rows[3].State);
            Assert.IsTrue(rows[3].Progress);
            Assert.AreEqual("토벌 원정", rows[3].Step);
            Assert.AreEqual("20장 중 1장 클리어", rows[3].Stage);
            Assert.AreEqual(2, SaveRows.Unfinished(rows, DateTime.MinValue).Slot);
            Assert.AreEqual(Loc.Text(S.Label) + " · 5턴", SaveRows.Latest(rows));
            Assert.AreEqual(3, SaveRows.FirstPick(SlotWindow.Load, rows), "the load window still opens on the newest save");
        }

        // main-menu.md 5-1: a save from before the last battle's end is a past turn of a finished battle.
        [Test]
        public void TheMenuContinuesTheNewestSaveUntilABattleEnds()
        {
            var rows = Rows((2, Slot(S.Id, at: At)), (9, Slot(S.Id, at: At.AddMinutes(3))));
            Assert.AreEqual(9, SaveRows.Unfinished(rows, DateTime.MinValue).Slot);
            Assert.AreEqual(9, SaveRows.Unfinished(rows, At.AddMinutes(2)).Slot);
            Assert.IsNull(SaveRows.Unfinished(rows, At.AddMinutes(4)));
            Assert.IsNull(SaveRows.Unfinished(Rows(), DateTime.MinValue));
        }

        [Test]
        public void ABattlesEndIsKeptBesideTheSlots()
        {
            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vs-ended-" + Guid.NewGuid().ToString("N"));
            SaveSlots.Folder = dir;
            try
            {
                Assert.DoesNotThrow(SaveSlots.End, "no folder to write to");
                Assert.AreEqual(DateTime.MinValue, SaveSlots.Ended);
                System.IO.Directory.CreateDirectory(dir);
                var before = DateTime.UtcNow;
                SaveSlots.End();
                Assert.That(SaveSlots.Ended, Is.InRange(before, DateTime.UtcNow));
                SaveSlots.Write(1, new Battle(S));
                Assert.AreEqual(1, SaveRows.Unfinished(SaveRows.Rows(SaveSlots.ReadAll()), SaveSlots.Ended).Slot, "a battle saved after the last end can be continued");
            }
            finally
            {
                SaveSlots.Folder = null;
                if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            }
        }

        [Test]
        public void APlayLogNamesItsBuildAndHowTheBattleEnded()
        {
            var b = new Battle(GameData.Stages.Single(s => s.Id == "s1"));
            var log = new PlayLog("s1");
            Assert.IsFalse(log.Begun);
            Assert.IsTrue(b.Start().Ok);
            log.Started();
            Assert.IsTrue(log.Begun);
            log.EnemyBegins();
            b.EndTurn();
            log.EnemyEnds(b);
            StringAssert.StartsWith("{\"stage\":\"s1\",\"build\":\"20261227-1721-abc\",\"end\":\"quit\",\"won\":false,\"turns\":2,", log.Json(b, "quit", "20261227-1721-abc"));
            StringAssert.Contains("\"end\":\"won\",\"won\":true", log.Json(b, "won", "x"));
        }

        [Test]
        public void ABuildIsStampedWithItsTimeAndCommit()
        {
            var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vs-stamp-" + Guid.NewGuid().ToString("N"));
            var data = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, "Project Vampire Spawn_Data")).FullName;
            try
            {
                VampireSpawn.Editor.BuildStamp.Write(System.IO.Path.Combine(root, "Project Vampire Spawn.exe"));
                StringAssert.IsMatch("^\\d{8}-\\d{4}-[0-9a-f]{7,}$", System.IO.File.ReadAllText(System.IO.Path.Combine(data, "build.txt")));
            }
            finally { System.IO.Directory.Delete(root, true); }
        }

        [Test]
        public void APlayLogThatCannotBeWrittenDoesNotThrow()
        {
            var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vs-playlog-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(root);
            try
            {
                var written = PlayLog.Write(System.IO.Path.Combine(root, "logs"), "s1.json", "{}");
                Assert.AreEqual("{}", System.IO.File.ReadAllText(written));
                // A file stands where the folder should be.
                var blocked = System.IO.Path.Combine(root, "blocked");
                System.IO.File.WriteAllText(blocked, "");
                Assert.DoesNotThrow(() => PlayLog.Write(blocked, "s1.json", "{}"));
            }
            finally { System.IO.Directory.Delete(root, true); }
        }
    }
}
