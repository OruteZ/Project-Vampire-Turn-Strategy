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
        readonly SlotPicker slots = new SlotPicker();
        SaveRow[] saves = new SaveRow[0];
        MenuRow[] rows;
        int pick;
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
        void OnLocaleChanged(UnityEngine.Localization.Locale _) => Show(false);

        public void Show(bool fade)
        {
            if (menu != null) Destroy(menu.gameObject);
            saves = SaveRows.Rows(SaveSlots.ReadAll());
            rows = Rows();
            if (pick >= rows.Length || rows[pick].Press == null) pick = 0;
            menu = MenuToolkit.Build(transform, board.art, rows, pick);
            var root = menu.rootVisualElement;
            if (settingsOpen) SettingsToolkit.Build(root.Q("menu"), board.art, root.Q<Label>("tip"), () => Settings(false), () => Show(false),
                () => AskReset(true), App.Campaign.Cleared.Count > 0 || AnySave);
            if (askingReset) SettingsToolkit.AskReset(root.Q("menu"), board.art, () => AskReset(false), Reset);
            if (slots.Open) SaveWindowView.Build(root.Q("menu"), board.art, root.Q<Label>("tip"), SaveWindowView.InMenu, slots, PressSlot, () => ShowLoad(false));
            if (fade) Fx.FadeIn(menu.rootVisualElement);
        }

        bool AnySave => saves.Any(r => r.State != SlotState.Empty);

        // main-menu.md 5, top to bottom; the first row is the one picked on entry.
        MenuRow[] Rows()
        {
            var list = new List<MenuRow>();
            if (SaveRows.Unfinished(saves, SaveSlots.Ended) is SaveRow last)
                list.Add(new MenuRow { Name = Loc.T("menu.continue"), Sub = SaveRows.Latest(saves), Big = true, Press = () => Continue(last.Slot) });
            list.Add(new MenuRow { Name = Loc.T("camp.expedition"), Sub = Loc.T("camp.clearedCount", Campaign.Stages.Length, Campaign.Stages.Count(App.Campaign.IsCleared)), Tip = Loc.T("menu.campaignDesc"), Press = Camp });
            var load = new MenuRow { Name = Loc.T("save.load"), Tip = Loc.T(AnySave ? "menu.loadDesc" : "menu.loadNone") };
            if (AnySave) load.Press = () => ShowLoad(true);
            list.Add(load);
            list.Add(new MenuRow { Name = Loc.T("menu.demo"), Tip = Loc.T("menu.demoDesc"), Press = Demo });
            list.Add(new MenuRow { Name = Loc.T("settings.open"), Press = () => Settings(true) });
            list.Add(new MenuRow { Name = Loc.T("menu.quit"), Press = Application.Quit });
            return list.ToArray();
        }

        // main-menu.md 5-1: goes through the load window, which stays open with its notice when the save turns out broken.
        void Continue(int slot)
        {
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

        void Settings(bool open) { settingsOpen = open; Show(false); }

        // settings.md 7-4: the settings stay open behind and after it; the UI sweep opens it directly (1c-menu-reset).
        public void AskReset(bool open)
        {
            settingsOpen = true;
            askingReset = open;
            Show(false);
        }

        void Reset()
        {
            App.ResetCampaign();
            pick = 0;
            AskReset(false);
        }

        // main-menu.md 14: the battle screen's load window; the UI sweep opens it directly (1b-menu-load).
        public void ShowLoad(bool open)
        {
            slots.Show(open ? SlotWindow.Load : SlotWindow.Closed);
            Show(false);
        }

        // battle-hud.md 6-5 10: from the menu nothing is lost, so one press loads into that stage's battle.
        void PressSlot(int slot)
        {
            slots.Pick = slot;
            slots.Note = null;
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
            if (settingsOpen) { if (esc) Settings(false); return; }
            var up = keys.Pressed("up", kb.upArrowKey.isPressed);
            var down = keys.Pressed("down", kb.downArrowKey.isPressed);
            if (slots.Open)
            {
                if (esc) ShowLoad(false);
                else if (up || down) { slots.Step(up ? -1 : 1); Show(false); }
                else if (enter) PressSlot(slots.Pick);
                return;
            }
            // main-menu.md 11: arrows skip greyed rows and stop at the ends.
            var dir = (down ? 1 : 0) - (up ? 1 : 0);
            var next = pick + dir;
            while (dir != 0 && next >= 0 && next < rows.Length && rows[next].Press == null) next += dir;
            if (dir != 0 && next >= 0 && next < rows.Length) MenuToolkit.Pick(menu, pick = next);
            else if (enter) rows[pick].Press();
        }
    }
}
