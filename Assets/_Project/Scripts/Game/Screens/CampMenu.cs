using System.Linq;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using VampireSpawn.Game.Data;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/stage-select.md 5-5: Esc on the map opens the battle's pause list (battle-hud.md 6-3) with the map's own rows.
    public sealed class CampMenu
    {
        readonly ArtCatalog art;
        readonly Label tip;
        readonly VisualElement layer;
        readonly SlotPicker slots = new SlotPicker();
        readonly Motion motion = new Motion();
        MenuRow[] rows = new MenuRow[0];
        int pick;
        bool settings, anySave;
        // The slot the confirm paper asks about: written over in the save window, loaded in the load window.
        int? asking;

        public bool Open { get; private set; }

        public CampMenu(CampToolkit ui, ArtCatalog art)
        {
            this.art = art;
            tip = ui.Tip;
            layer = ToolkitKit.E(ui.Root, "fill");
            layer.PlaceBehind(tip);
        }

        // The list, with one window beside it or none. Public for the UI sweep.
        public void Show(bool settings = false, SlotWindow saves = SlotWindow.Closed)
        {
            if (!Open) pick = 0;
            Open = true;
            this.settings = settings;
            slots.Show(saves);
            asking = null;
            Draw();
        }

        void Close()
        {
            if (settings || slots.Open) { Show(); return; }
            Open = false;
            Draw();
        }

        void Draw()
        {
            motion.Next();
            layer.Clear();
            tip.style.display = DisplayStyle.None;
            if (Open)
            {
                anySave = SaveSlots.ReadAll().Any(f => f != null);
                rows = Rows();
                pick = MenuToolkit.Picked(rows, pick);
                ToolkitKit.Veil(layer, settings || slots.Open ? 0.5f : 0.34f, motion, Close);
                MenuToolkit.List(layer, null, Loc.T("camp.expedition"), rows, pick, motion, Press, tip);
                if (settings) SettingsToolkit.Build(layer, tip, motion, Close, Draw);
                if (slots.Open) SaveWindowView.Build(layer, tip, motion, slots, PressSlot, Close);
                if (asking is int slot)
                    ToolkitKit.AskPaper(layer, art, "slot", motion, slots.Window == SlotWindow.Save ? SaveWindowView.OverwriteText(slots.Rows[slot]) : SaveWindowView.ProgressText(), () => Ask(null), Confirm);
            }
            motion.End(layer);
        }

        MenuRow[] Rows()
        {
            var load = slots.Window == SlotWindow.Load;
            return new[]
            {
                new MenuRow { Name = Loc.T("battle.resume"), Sub = Loc.T("camp.clearedCount", Campaign.Stages.Length, Campaign.Stages.Count(App.Campaign.IsCleared)), Big = true, Press = Close },
                new MenuRow { Name = Loc.T("save.save"), Open = slots.Window == SlotWindow.Save, Press = () => Show(saves: SlotWindow.Save) },
                // The last save may turn out broken and go while this window is up (battle-hud.md 6-5 12).
                new MenuRow { Name = Loc.T("save.load"), Open = load, Tip = anySave ? null : Loc.T("menu.loadNone"), Press = anySave || load ? () => Show(saves: SlotWindow.Load) : null },
                new MenuRow { Name = Loc.T("settings.open"), Open = settings, Press = () => Show(settings: true) },
                new MenuRow { Name = Loc.T("camp.menu"), Line = true, Press = App.GoMenu },
            };
        }

        void Press(int i)
        {
            pick = i;
            rows[i].Press();
        }

        void Ask(int? slot)
        {
            asking = slot;
            Draw();
        }

        void PressSlot(int slot)
        {
            slots.Pick = slot;
            slots.Note = null;
            if (!slots.CanPress(slot)) Draw();
            else if (slots.Window == SlotWindow.Save ? slots.Rows[slot].State != SlotState.Empty : slots.Rows[slot].Progress) Ask(slot);
            else Do(slot);
        }

        void Confirm()
        {
            var slot = asking.Value;
            asking = null;
            Do(slot);
        }

        void Do(int slot)
        {
            if (slots.Window == SlotWindow.Save)
            {
                SaveSlots.Write(slot, App.Campaign);
                slots.Show(SlotWindow.Save);
                slots.Pick = slot;
                Draw();
            }
            else if (SlotPicker.Progress(slot) is Campaign saved) App.GoCamp(saved);
            else if (slots.Load(slot) is Battle loaded) App.GoBattle(loaded, SlotPicker.Said(slot));
            else Draw();
        }

        public void Keys(bool esc, bool enter, int step)
        {
            if (asking != null)
            {
                if (esc) Ask(null);
                else if (enter) Confirm();
            }
            else if (esc) Close();
            else if (slots.Open)
            {
                if (step != 0) { slots.Step(step); Draw(); }
                else if (enter) PressSlot(slots.Pick);
            }
            else if (settings) return;
            else if (step != 0) { pick = MenuToolkit.Step(rows, pick, step); Draw(); }
            else if (enter) Press(pick);
        }
    }
}
