using System;
using UnityEngine;
using UnityEngine.UIElements;
using static VampireSpawn.Game.Screens.ToolkitKit;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/settings.md: the window over the main menu or the battle. A picked value is saved at once and the screen rebuilds through changed.
    public static class SettingsToolkit
    {
        // reset: only the main menu's window has that row (7-4); canReset is whether there is anything to erase.
        public static void Build(VisualElement screen, Label tip, Motion motion, Action close, Action changed, Action reset = null, bool canReset = false)
        {
            var board = Window(screen, "mat-board", "Settings", motion, close);
            if (reset == null) Planks(board, 834f, 421f, 589f);
            else Planks(board, 920f, 421f, 589f, 819f);
            L(board, Loc.T("settings.title"), "win-title display");
            var body = E(board, "win-body");

            Group(body, "view");
            Row(body, tip, motion, "settings.camera", new[] { Loc.T("settings.on"), Loc.T("settings.off") },
                GameSettings.CameraFx ? 0 : 1, i => GameSettings.CameraFx = i == 0, changed);
            Row(body, tip, motion, "settings.shake", new[] { Loc.T("settings.off"), Loc.T("settings.weak"), Loc.T("settings.normal") },
                Array.IndexOf(GameSettings.Shakes, GameSettings.Shake), i => GameSettings.Shake = GameSettings.Shakes[i], changed);
            Row(body, tip, motion, "settings.hud", new[] { Loc.T("settings.hudSmall"), Loc.T("settings.normal"), Loc.T("settings.hudLarge") },
                Array.IndexOf(GameSettings.HudZooms, GameSettings.HudZoom), i => GameSettings.HudZoom = GameSettings.HudZooms[i], changed);
            Row(body, tip, motion, "settings.fps", Array.ConvertAll(GameSettings.FrameRates, f => f.ToString()),
                Array.IndexOf(GameSettings.FrameRates, GameSettings.FrameRate), i => GameSettings.FrameRate = GameSettings.FrameRates[i], changed);

            Group(body, "sound");
            Volume(body, tip, "settings.music", GameSettings.Music, v => GameSettings.Music = v, false);
            Volume(body, tip, "settings.sfx", GameSettings.Sfx, v => GameSettings.Sfx = v, true);

            Group(body, "battle");
            Row(body, tip, motion, "settings.speed", Array.ConvertAll(GameSettings.Speeds, s => "×" + s),
                Array.IndexOf(GameSettings.Speeds, GameSettings.Speed), i => GameSettings.Speed = GameSettings.Speeds[i], changed);
            Row(body, tip, motion, "settings.guide", new[] { Loc.T("settings.on"), Loc.T("settings.off") },
                GameSettings.Guide ? 0 : 1, i => GameSettings.Guide = i == 0, changed);
            // The cell lights once nothing is left to forget, which is the only feedback the press gets.
            Row(body, tip, motion, "settings.guideAgain", new[] { Loc.T("settings.guideAgainDo") },
                App.Campaign.SeenRules.Count == 0 ? 0 : -1, _ => { App.Campaign.ForgetSeen(); CampaignStore.Save(App.Campaign); }, changed);

            if (reset != null)
            {
                var values = Values(body, tip, "camp.reset", "camp.resetWarn");
                values.parent.AddToClassList("reset");
                Cell(values, Loc.T("camp.resetOk"), false, "camp.reset", motion, reset, canReset);
            }
            UseFonts(board.parent);
            Lines(body.Children(), "Settings", motion);
        }

        // ui-style.md 6: the confirm window, over the settings window it came from.
        public static VisualElement AskReset(VisualElement screen, ArtCatalog art, Motion motion, Action cancel, Action ok) =>
            AskPaper(screen, art, "reset", motion, (Loc.T("camp.reset"), Loc.T("camp.resetConfirm"), Loc.T("camp.resetWarn"), Loc.T("camp.resetOk")), cancel, ok);

        static void Group(VisualElement body, string id) => L(E(body, "set-group"), Loc.T("settings.group." + id), "semi");

        // One row with its name on the left; the caller fills the returned right side.
        static VisualElement Values(VisualElement body, Label tip, string name, string about)
        {
            var row = E(body, "set-row", true);
            L(row, Loc.T(name), "set-name semi");
            Tip(row, Loc.T(about), tip, 300, beside: true);
            return E(row, "set-values");
        }

        // 7-3: 0~100 in steps of 5. No rebuild while dragging, which would drop the drag; the sfx row plays one click at the new level on release.
        static void Volume(VisualElement body, Label tip, string key, float now, Action<float> set, bool clickOnRelease)
        {
            var values = Values(body, tip, key, key + "Tip");
            var slider = new Slider(0f, 100f) { fill = true };
            slider.AddToClassList("set-slider");
            slider.SetValueWithoutNotify(Mathf.Round(now * 20f) * 5f);
            values.Add(slider);
            // 11: the knob is the full moon of the end-turn button.
            slider.Q("unity-dragger").style.backgroundImage = new StyleBackground(BattleHud.Face(true, false));
            var num = L(values, slider.value.ToString("0"), "set-num");
            slider.RegisterValueChangedCallback(e =>
            {
                var v = Mathf.Round(e.newValue / 5f) * 5f;
                slider.SetValueWithoutNotify(v);
                if (num.text != v.ToString("0")) Fx.Run(num, 0.2f, Fx.Kick);
                num.text = v.ToString("0");
                set(v / 100f);
            });
            if (clickOnRelease) slider.RegisterCallback<PointerUpEvent>(_ => Sound.Play(s => s.click), TrickleDown.TrickleDown);
        }

        static void Row(VisualElement body, Label tip, Motion motion, string key, string[] values, int on, Action<int> pick, Action changed)
        {
            var cells = Values(body, tip, key, key + "Tip");
            for (var i = 0; i < values.Length; i++)
            {
                var n = i;
                Cell(cells, values[i], i == on, key + n, motion, () => { pick(n); changed(); });
            }
        }
    }
}
