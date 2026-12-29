using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Screens
{
    public enum SlotState { Full, Empty, Unknown }

    // docs/ui/battle-hud.md 6-5 6, 7: one row of the save and load windows, made only from the slot file's row values and its stage id.
    public sealed class SaveRow
    {
        public int Slot;
        public SlotState State;
        public string Stage, Label, Step, Time;
        public DateTime? SavedAt;
        // A save of the campaign made on the map, not of a battle.
        public bool Progress;
    }

    public enum SlotWindow { Closed, Save, Load }

    public static class SaveRows
    {
        public static SaveRow[] Rows(IReadOnlyList<SlotFile> slots) => Rows(slots, DateTime.UtcNow, TimeZoneInfo.Local);

        public static SaveRow[] Rows(IReadOnlyList<SlotFile> slots, DateTime now, TimeZoneInfo zone) =>
            Enumerable.Range(0, SaveSlots.Count).Select(i => Row(i, i < slots.Count ? slots[i] : null, TimeZoneInfo.ConvertTimeFromUtc(now, zone), zone)).ToArray();

        static SaveRow Row(int slot, SlotFile f, DateTime now, TimeZoneInfo zone)
        {
            if (f == null || f.battle == null && !f.Progress) return new SaveRow { Slot = slot, State = SlotState.Empty, Stage = Loc.T("save.empty"), Step = "", Time = "" };
            var at = DateTime.TryParse(f.savedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t) ? t.ToUniversalTime() : (DateTime?)null;
            var time = at is DateTime u ? When(TimeZoneInfo.ConvertTimeFromUtc(u, zone), now) : "";
            if (f.Progress) return new SaveRow { Slot = slot, State = SlotState.Full, Progress = true, Stage = Loc.T("camp.clearedCount", Campaign.Stages.Length, Campaign.Stages.Count(Campaign.Parse(f.campaign).IsCleared)), Label = "", Step = Loc.T("camp.expedition"), Time = time, SavedAt = at };
            var stage = GameData.Stages.FirstOrDefault(s => s.Id == f.battle.stage);
            if (stage == null) return new SaveRow { Slot = slot, State = SlotState.Unknown, Stage = Loc.T("save.unknown"), Step = "", Time = time, SavedAt = at };
            return new SaveRow { Slot = slot, State = SlotState.Full, Stage = Loc.Text(stage.Label) + " · " + Loc.Text(stage.Title), Label = Loc.Text(stage.Label), Step = Step(f), Time = time, SavedAt = at };
        }

        // 6-5 11: the closer the day, the plainer the word.
        static string When(DateTime at, DateTime now)
        {
            string As(string format) => at.ToString(format, CultureInfo.InvariantCulture);
            var days = (now.Date - at.Date).Days;
            return days == 0 ? Loc.T("save.today", As("HH:mm")) : days == 1 ? Loc.T("save.yesterday", As("HH:mm"))
                : As(Loc.T(at.Year == now.Year ? "save.timeFormat" : "save.dateFormat"));
        }

        // 6-5 11; an old quick save has no step and shows none.
        static string Step(SlotFile f) =>
            f.step == SlotFile.Deploy ? Loc.T("save.deploy") : f.step == SlotFile.Reinforce ? Loc.T("save.reinforce") : f.step == SlotFile.Player ? Loc.T("save.turn", f.turn) : "";

        public static bool Pressable(SlotWindow w, SaveRow r) => w == SlotWindow.Save ? SaveSlots.IsLong(r.Slot) : r.State != SlotState.Empty;

        // 6-5 8: save opens on the first empty numbered slot, else the oldest; load on the newest full slot, the quick save included.
        public static int FirstPick(SlotWindow w, IReadOnlyList<SaveRow> rows)
        {
            if (w == SlotWindow.Save)
            {
                var numbered = rows.Where(r => SaveSlots.IsLong(r.Slot)).ToList();
                var empty = numbered.FirstOrDefault(r => r.State == SlotState.Empty);
                return (empty ?? numbered.OrderBy(r => r.SavedAt ?? DateTime.MinValue).First()).Slot;
            }
            var newest = Newest(rows);
            return newest?.Slot ?? rows.FirstOrDefault(r => Pressable(w, r))?.Slot ?? 0;
        }

        public static SaveRow Newest(IEnumerable<SaveRow> rows) =>
            rows.Where(r => r.State == SlotState.Full).OrderByDescending(r => r.SavedAt ?? DateTime.MinValue).FirstOrDefault();

        // 6-5 8: arrows skip rows that cannot be pressed and stop at either end.
        public static int Step(SlotWindow w, IReadOnlyList<SaveRow> rows, int from, int dir)
        {
            for (var i = from + dir; i >= 0 && i < rows.Count; i += dir)
                if (Pressable(w, rows[i])) return i;
            return from;
        }

        static IEnumerable<SaveRow> Battles(IEnumerable<SaveRow> rows) => rows.Where(r => !r.Progress);

        // main-menu.md 5-1: the save the menu continues, null once a battle ended after the newest one.
        public static SaveRow Unfinished(IEnumerable<SaveRow> rows, DateTime ended) =>
            Newest(Battles(rows)) is SaveRow r && (r.SavedAt ?? DateTime.MinValue) > ended ? r : null;

        // main-menu.md 5: the continue row's line, from the newest save; empty with no saves.
        public static string Latest(IEnumerable<SaveRow> rows)
        {
            var r = Newest(Battles(rows));
            if (r == null) return "";
            return string.IsNullOrEmpty(r.Step) ? r.Label : r.Label + " · " + r.Step;
        }
    }
}
