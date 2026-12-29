using System;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using static VampireSpawn.Game.Screens.ToolkitKit;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/battle-hud.md 6-5 8, 12: which window is open, its rows, the keyboard-picked row and the notice under them.
    public sealed class SlotPicker
    {
        public SlotWindow Window { get; private set; }
        public SaveRow[] Rows { get; private set; } = new SaveRow[0];
        public int Pick;
        public string Note;

        public bool Open => Window != SlotWindow.Closed;

        public void Show(SlotWindow w)
        {
            Window = w;
            Note = null;
            if (w == SlotWindow.Closed) return;
            Rows = SaveRows.Rows(SaveSlots.ReadAll());
            Pick = SaveRows.FirstPick(w, Rows);
        }

        public void Step(int dir) => Pick = SaveRows.Step(Window, Rows, Pick, dir);

        public bool CanPress(int slot) => Open && SaveRows.Pressable(Window, Rows[slot]);

        // Null for a slot that holds a battle; that one goes through Load.
        public static Campaign Progress(int slot) => SaveSlots.Read(slot) is { Progress: true } f ? Campaign.Parse(f.campaign) : null;

        // 6-5 10, 12: the slot's battle replayed, or null after removing a save that no longer fits the game.
        public Battle Load(int slot)
        {
            var f = SaveSlots.Read(slot);
            var b = f?.battle == null ? null : Battle.Load(f.battle);
            if (b != null) return b;
            SaveSlots.Delete(slot);
            Rows = SaveRows.Rows(SaveSlots.ReadAll());
            Note = Loc.T("save.brokenRemoved");
            return null;
        }

        public static Message Said(int slot) =>
            slot == SaveSlots.Quick ? new Message("battle.quickLoaded") : SaveSlots.IsAuto(slot) ? new Message("battle.autoLoaded") : new Message("battle.loaded", slot);
    }

    // battle-hud.md 6-5 4~7 and main-menu.md 14: one window for both screens.
    public static class SaveWindowView
    {
        // battle-hud.md 6-6, for AskPaper.
        public static (string Title, string Ask, string Warn, string Ok) OverwriteText(SaveRow r) =>
            (Loc.T("save.save"), Loc.T("save.overwriteConfirm", r.Slot), Loc.T("save.overwriteWarn", r.Stage + " · " + r.Step + " · " + r.Time), Loc.T("save.overwriteOk"));

        public static (string Title, string Ask, string Warn, string Ok) ProgressText(bool inBattle = false) =>
            (Loc.T("save.load"), Loc.T("save.progressConfirm"), Loc.T("save.progressWarn") + (inBattle ? "\n" + Loc.T("battle.leaveWarn") : ""), Loc.T("save.loadOk"));

        public static void Build(VisualElement parent, Label tip, Motion motion, SlotPicker p, Action<int> press, Action close)
        {
            var saving = p.Window == SlotWindow.Save;
            var name = saving ? "Slots save" : "Slots load";
            var board = Window(parent, saving ? "mat-board" : "mat-board loads", name, motion, close);
            if (saving) Planks(board, 716f, 179f, 358f, 537f);
            else Planks(board, 972f, 194f, 389f, 583f, 778f);
            L(board, Loc.T(saving ? "save.save" : "save.load"), "win-title display");
            if (p.Note != null) motion.In(L(board, p.Note, "save-note semi"), "note", Fx.Slide(-10f), 0.15f);
            var body = E(board, "win-body");
            SaveRow above = null;
            foreach (var row in p.Rows)
            {
                var quick = row.Slot == SaveSlots.Quick;
                var auto = SaveSlots.IsAuto(row.Slot);
                if (saving && auto) continue;
                var r = Mat(body, "mat-slot save-row", true);
                r.EnableInClassList("group-end", quick || (!saving && row.Slot == SaveSlots.Long));
                r.EnableInClassList("pick", p.Pick == row.Slot);
                var band = MenuToolkit.Band(r);
                if (p.Pick == row.Slot) motion.In(band, name + " band", Fx.Spread, 0.16f, 0f, p.Pick);
                var mark = E(r, "save-mark");
                if (quick) L(mark, "F5", "key-box semi");
                else if (!auto) L(mark, row.Slot.ToString(), "save-num");
                else if (!SaveSlots.IsAuto(above.Slot)) L(mark, Loc.T("save.auto"), "save-auto");
                if (row.State == SlotState.Full)
                {
                    L(r, row.Step, "save-step");
                    var same = !quick && above.State == SlotState.Full && above.Slot != SaveSlots.Quick && SaveSlots.IsAuto(above.Slot) == auto && above.Stage == row.Stage;
                    L(r, row.Stage, same ? "save-stage body same" : "save-stage body");
                }
                else L(r, row.Stage, "save-none");
                if (row.State != SlotState.Empty) L(r, row.Time, "save-time");
                // The slot's tip says why it cannot be pressed (9); a key or a name alone explains itself where it can.
                if (saving && quick) Tip(r, Loc.T("save.quickOnly"), tip, 300, beside: true);
                else if (quick) Tip(mark, Loc.T("save.quick"), tip, 300);
                else if (auto) Tip(r, Loc.T("save.autoTip"), tip, 300, beside: true);
                var slot = row.Slot;
                Click(r, () => press(slot), SaveRows.Pressable(p.Window, row));
                above = row;
            }
            UseFonts(board.parent);
            foreach (var stage in body.Query<Label>(className: "save-stage").ToList()) FitWidth(stage, 20f, 16f, 366f);
            Lines(body.Children(), name, motion);
        }
    }
}
