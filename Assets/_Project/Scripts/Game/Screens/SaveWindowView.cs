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

    // battle-hud.md 6-5 4~7 and main-menu.md 14: one window for both screens; each screen's USS sizes it (Battle.uss, Menu.uss).
    public static class SaveWindowView
    {
        public sealed class Look
        {
            public string Veil, Box, Title;
        }

        public static readonly Look InBattle = new Look { Veil = "veil", Box = "window", Title = "menu-title display" };
        public static readonly Look InMenu = new Look { Veil = "settings-veil", Box = "settings", Title = "settings-title display" };

        public static void Build(VisualElement parent, ArtCatalog art, Label tip, Look look, SlotPicker p, int armed, Action<int> press, Action close, Action disarm = null)
        {
            var saving = p.Window == SlotWindow.Save;
            var veil = E(parent, look.Veil, true);
            if (tip != null && tip.parent == parent) veil.PlaceBehind(tip);
            veil.RegisterCallback<ClickEvent>(e => { if (e.target == veil) close(); });
            var box = E(veil, look.Box + " save-window", true);
            box.name = saving ? "Slots save" : "Slots load";
            Frame(box, art, Ui.Steel);
            L(box, Loc.T(saving ? "save.save" : "save.load"), look.Title);
            foreach (var row in p.Rows)
            {
                var quick = row.Slot == SaveSlots.Quick;
                var auto = SaveSlots.IsAuto(row.Slot);
                if (saving && auto) continue;
                var r = E(box, quick || (!saving && row.Slot == SaveSlots.Long) ? "btn save-row group-end" : "btn save-row", true);
                E(r, "btn-frame");
                var on = armed == row.Slot;
                Style(r, art, on ? BtnKind.Danger : BtnKind.Normal);
                // The row is rebuilt on every render, so the replaced one (no panel) must not disarm the new one.
                if (on && disarm != null) r.RegisterCallback<PointerLeaveEvent>(_ => { if (r.panel != null) disarm(); });
                r.EnableInClassList("picked", p.Pick == row.Slot);
                var mark = E(r, "save-mark");
                if (quick)
                {
                    L(mark, "F5", "key");
                    Tip(mark, Loc.T("save.quick"), tip, 300);
                }
                else if (auto)
                {
                    L(mark, Loc.T("save.auto"), "save-auto");
                    Tip(mark, Loc.T("save.autoTip"), tip, 300);
                }
                else L(mark, row.Slot.ToString(), "save-num");
                var first = on ? Loc.T(saving ? "save.overwriteConfirm" : "save.loadConfirm") : row.Stage;
                L(r, first, row.State == SlotState.Full || on ? "save-stage" : "save-stage faint");
                if (row.State != SlotState.Empty)
                {
                    var sub = E(r, "save-sub");
                    L(sub, row.Step, "save-step");
                    L(sub, row.Time, "save-time");
                }
                if (saving && quick) Tip(r, Loc.T("save.quickOnly"), tip, 300);
                var slot = row.Slot;
                Click(r, () => press(slot), SaveRows.Pressable(p.Window, row));
            }
            var foot = E(box, "save-foot");
            L(foot, p.Note ?? "", "save-note");
            var done = Btn(foot, art, Loc.T("settings.close"), BtnKind.Ghost, "Esc", close);
            KeepClearOfKey(done, "Esc");
            UseFonts(veil);
        }
    }
}
