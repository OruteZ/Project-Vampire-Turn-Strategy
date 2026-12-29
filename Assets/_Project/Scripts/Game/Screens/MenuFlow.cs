using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using VampireSpawn.Game.Data;

namespace VampireSpawn.Game.Screens
{
    // The Menu scene: docs/ui/main-menu.md over the Synty Dark Fantasy cathedral demo scene (ui-style.md 11-1).
    public sealed class MenuFlow : MonoBehaviour
    {
        public const string BackdropScene = "Assets/Synty/PolygonDarkFantasy/Scenes/Demo_Cathedral_01.unity";
        // Turns the demo shot so the castle and moon sit right of the menu column (main-menu.md 8).
        const float BackdropYaw = -14f;

        [Tooltip("게임이 쓰는 데이터. 비었거나 문제가 있으면 콘솔에 오류가 뜬다")] public GameDataAsset data;
        public BoardView board;
        public Camera viewCamera;

        UIDocument menu;
        bool settingsOpen, askingReset;
        int? askingLoad;
        readonly SlotPicker slots = new SlotPicker();
        SaveRow[] saves = new SaveRow[0];
        MenuRow[] rows;
        int pick;
        readonly Motion motion = new Motion();
        readonly KeyEdges keys = new KeyEdges();

        void Start()
        {
            App.Ensure(data);
            Sound.Use(board.art.sound);
            Sound.Music(s => s.menuMusic);
            Sound.Ambience(null);
            LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
            // The demo scene's own camera (and its AudioListener) takes over.
            if (viewCamera != null) viewCamera.gameObject.SetActive(false);
            SceneManager.sceneLoaded += OnBackdrop;
            SceneManager.LoadScene(BackdropScene, LoadSceneMode.Additive);
            Show(true);
            StartCoroutine(ToolkitKit.DrawSyllables());
        }

        void OnDestroy()
        {
            LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
            SceneManager.sceneLoaded -= OnBackdrop;
        }

        // Sky, fog and ambient light come from the active scene only.
        void OnBackdrop(Scene s, LoadSceneMode _)
        {
            if (s.path != BackdropScene) return;
            SceneManager.SetActiveScene(s);
            foreach (var root in s.GetRootGameObjects())
                foreach (var cam in root.GetComponentsInChildren<Camera>())
                    cam.transform.Rotate(0f, BackdropYaw, 0f, Space.World);
        }

        // Only the main menu offers a language switch (docs/ui/localization.md 9).
        void OnLocaleChanged(UnityEngine.Localization.Locale _)
        {
            Show(false);
            StartCoroutine(ToolkitKit.DrawSyllables());
        }

        public void Show(bool fade)
        {
            if (menu != null) Destroy(menu.gameObject);
            saves = SaveRows.Rows(SaveSlots.ReadAll());
            rows = Rows();
            pick = MenuToolkit.Picked(rows, pick);
            motion.Next();
            menu = MenuToolkit.Build(transform, board.art, rows, pick, motion, Press);
            var root = menu.rootVisualElement;
            var screen = root.Q("menu");
            Windows(screen, root.Q<Label>("tip"));
            motion.End(screen);
            if (fade) Fx.FadeIn(root);
        }

        // ui-style.md 5-3 3: one window at the right, over a veil that lies under the list, so another row can still be pressed.
        void Windows(VisualElement screen, Label tip)
        {
            if (settingsOpen || slots.Open) ToolkitKit.Veil(screen, 0.5f, motion, CloseWindow).SendToBack();
            if (settingsOpen) SettingsToolkit.Build(screen, tip, motion, CloseWindow, () => Show(false), () => AskReset(true), App.Campaign.Cleared.Count > 0 || AnySave);
            if (slots.Open) SaveWindowView.Build(screen, tip, motion, slots, PressSlot, CloseWindow);
            if (askingLoad is int slot) ToolkitKit.AskPaper(screen, board.art, "load", motion, SaveWindowView.ProgressText(), () => AskLoad(null), () => App.GoCamp(SlotPicker.Progress(slot)));
            if (askingReset) SettingsToolkit.AskReset(screen, board.art, motion, () => AskReset(false), Reset);
        }

        bool AnySave => saves.Any(r => r.State != SlotState.Empty);

        // main-menu.md 5, top to bottom; the first row is the one picked on entry.
        MenuRow[] Rows()
        {
            var list = new List<MenuRow>();
            if (SaveRows.Unfinished(saves, SaveSlots.Ended) is SaveRow last)
                list.Add(new MenuRow { Name = Loc.T("menu.continue"), Sub = SaveRows.Latest(saves), Big = true, Press = () => Continue(last.Slot) });
            list.Add(new MenuRow { Name = Loc.T("camp.expedition"), Sub = Loc.T("camp.clearedCount", Campaign.Stages.Length, Campaign.Stages.Count(App.Campaign.IsCleared)), Tip = Loc.T("menu.campaignDesc"), Press = Camp });
            var load = new MenuRow { Name = Loc.T("save.load"), Tip = Loc.T(AnySave ? "menu.loadDesc" : "menu.loadNone"), Open = slots.Open };
            // battle-hud.md 6-5 12: the last save may turn out broken and go while its window is up; the row greys only once that is closed.
            if (AnySave || slots.Open) load.Press = () => ShowLoad(true);
            list.Add(load);
            list.Add(new MenuRow { Name = Loc.T("menu.demo"), Tip = Loc.T("menu.demoDesc"), Press = Demo });
            list.Add(new MenuRow { Name = Loc.T("settings.open"), Press = () => Settings(true), Open = settingsOpen });
            list.Add(new MenuRow { Name = Loc.T("menu.quit"), Press = Application.Quit });
            return list.ToArray();
        }

        // Pressing a row picks it (main-menu.md 11).
        void Press(int i)
        {
            pick = i;
            rows[i].Press();
        }

        // main-menu.md 5-1: goes through the load window, which stays open with its notice when the save turns out broken.
        void Continue(int slot)
        {
            settingsOpen = false;
            slots.Show(SlotWindow.Load);
            PressSlot(slot);
        }

        void Demo() => App.GoBattle(GameData.Stages[0], demo: true);

        // docs/ui/tutorial.md 3-2: the prologue stands in for the map until it is won or skipped.
        void Camp()
        {
            var intro = Campaign.IntroStage;
            if (intro != null && GameSettings.Guide && !App.Campaign.Saw(Guide.Intro)) App.GoBattle(intro, demo: false);
            else App.GoCamp(CampNav.FromMenu(App.Campaign, App.Nav));
        }

        void Settings(bool open)
        {
            slots.Show(SlotWindow.Closed);
            settingsOpen = open;
            Show(false);
        }

        void CloseWindow() => Settings(false);

        // settings.md 7-4: the settings stay open behind and after it; the UI sweep opens both directly (1c-menu-reset, 1d-menu-settings).
        public void AskReset(bool open)
        {
            askingReset = open;
            Settings(true);
        }

        void Reset()
        {
            App.ResetCampaign();
            AskReset(false);
        }

        // main-menu.md 14: the battle screen's load window; the UI sweep opens it directly (1b-menu-load).
        public void ShowLoad(bool open)
        {
            settingsOpen = false;
            slots.Show(open ? SlotWindow.Load : SlotWindow.Closed);
            Show(false);
        }

        void AskLoad(int? slot)
        {
            askingLoad = slot;
            Show(false);
        }

        // battle-hud.md 6-5 10: a battle takes nothing away here, so one press loads it; a saved campaign replaces this one and asks.
        void PressSlot(int slot)
        {
            slots.Pick = slot;
            slots.Note = null;
            if (slots.CanPress(slot) && SlotPicker.Progress(slot) != null) { AskLoad(slot); return; }
            var loaded = slots.CanPress(slot) ? slots.Load(slot) : null;
            if (loaded != null) App.GoBattle(loaded, SlotPicker.Said(slot));
            else Show(false);
        }

        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            var esc = keys.Pressed("esc", kb.escapeKey.isPressed);
            var enter = keys.Pressed("enter", kb.enterKey.isPressed || kb.numpadEnterKey.isPressed);
            if (askingReset)
            {
                if (esc) AskReset(false);
                else if (enter) Reset();
                return;
            }
            if (askingLoad is int slot)
            {
                if (esc) AskLoad(null);
                else if (enter) App.GoCamp(SlotPicker.Progress(slot));
                return;
            }
            if (settingsOpen) { if (esc) CloseWindow(); return; }
            var up = keys.Pressed("up", kb.upArrowKey.isPressed);
            var down = keys.Pressed("down", kb.downArrowKey.isPressed);
            if (slots.Open)
            {
                if (esc) CloseWindow();
                else if (up || down) { slots.Step(up ? -1 : 1); Show(false); }
                else if (enter) PressSlot(slots.Pick);
                return;
            }
            if (up || down) MenuToolkit.Pick(menu, pick = MenuToolkit.Step(rows, pick, up ? -1 : 1), motion);
            else if (enter) rows[pick].Press();
        }
    }
}
