using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/settings.md: the window over the main menu or the battle HUD (each screen's USS sizes it). A picked value is saved at once and the screen rebuilds through changed.
    public static class SettingsToolkit
    {
        // reset: only the main menu's window has that row (7-4); canReset is whether there is anything to erase.
        public static void Build(VisualElement screen, ArtCatalog art, Label tip, Action close, Action changed, Action reset = null, bool canReset = false)
        {
            var veil = ToolkitKit.E(screen, "settings-veil", true);
            if (tip != null && tip.parent == screen) veil.PlaceBehind(tip);
            veil.RegisterCallback<ClickEvent>(e => { if (e.target == veil) close(); });
            var box = ToolkitKit.E(veil, "settings", true);
            ToolkitKit.Frame(box, art, Ui.Steel);
            ToolkitKit.L(box, Loc.T("settings.title"), "settings-title display");

            Row(box, art, tip, "settings.camera", new[] { Loc.T("settings.on"), Loc.T("settings.off") },
                GameSettings.CameraFx ? 0 : 1, i => GameSettings.CameraFx = i == 0, changed);
            Row(box, art, tip, "settings.shake", new[] { Loc.T("settings.off"), Loc.T("settings.weak"), Loc.T("settings.normal") },
                Array.IndexOf(GameSettings.Shakes, GameSettings.Shake), i => GameSettings.Shake = GameSettings.Shakes[i], changed);
            Row(box, art, tip, "settings.speed", Array.ConvertAll(GameSettings.Speeds, s => "×" + s),
                Array.IndexOf(GameSettings.Speeds, GameSettings.Speed), i => GameSettings.Speed = GameSettings.Speeds[i], changed);
            Row(box, art, tip, "settings.hud", new[] { Loc.T("settings.hudSmall"), Loc.T("settings.normal"), Loc.T("settings.hudLarge") },
                Array.IndexOf(GameSettings.HudZooms, GameSettings.HudZoom), i => GameSettings.HudZoom = GameSettings.HudZooms[i], changed);
            Volume(box, tip, "settings.music", GameSettings.Music, v => GameSettings.Music = v, false);
            Volume(box, tip, "settings.sfx", GameSettings.Sfx, v => GameSettings.Sfx = v, true);
            Row(box, art, tip, "settings.guide", new[] { Loc.T("settings.on"), Loc.T("settings.off") },
                GameSettings.Guide ? 0 : 1, i => GameSettings.Guide = i == 0, changed);
            // The chip lights once nothing is left to forget, which is the only feedback the press gets.
            Row(box, art, tip, "settings.guideAgain", new[] { Loc.T("settings.guideAgainDo") },
                App.Campaign.SeenRules.Count == 0 ? 0 : -1, _ => { App.Campaign.ForgetSeen(); CampaignStore.Save(App.Campaign); }, changed);
            if (reset != null)
            {
                ToolkitKit.E(box, "settings-line");
                ToolkitKit.Btn(Values(box, tip, "camp.reset", "camp.resetWarn"), art, Loc.T("camp.resetOk"), BtnKind.Danger, reset, canReset).AddToClassList("settings-value");
            }

            var done = ToolkitKit.Btn(box, art, Loc.T("settings.close"), BtnKind.Normal, close);
            done.AddToClassList("settings-close");
            ToolkitKit.UseFonts(screen);
        }

        // ui-style.md 6: the confirm window, over the settings window it came from.
        public static void AskReset(VisualElement screen, ArtCatalog art, Action cancel, Action ok)
        {
            var veil = ToolkitKit.E(screen, "dialog-veil", true);
            veil.RegisterCallback<ClickEvent>(e => { if (e.target == veil) cancel(); });
            var box = ToolkitKit.E(veil, "dialog window", true);
            box.name = "Ask reset";
            ToolkitKit.Frame(box, art, Ui.Steel, 1f);
            ToolkitKit.L(box, Loc.T("camp.reset"), "dialog-name display");
            ToolkitKit.L(box, Loc.T("camp.resetConfirm"), "dialog-ask");
            ToolkitKit.L(box, Loc.T("camp.resetWarn"), "dialog-warn");
            ToolkitKit.Btn(box, art, Loc.T("camp.cancel"), BtnKind.Normal, cancel).AddToClassList("dialog-cancel");
            ToolkitKit.Btn(box, art, Loc.T("camp.resetOk"), BtnKind.Danger, ok).AddToClassList("dialog-ok");
            ToolkitKit.UseFonts(screen);
            Fx.Appear(box);
        }

        // One row with its name on the left; the caller fills the returned right side.
        static VisualElement Values(VisualElement box, Label tip, string name, string about)
        {
            var row = ToolkitKit.E(box, "settings-row", true);
            ToolkitKit.L(row, Loc.T(name), "settings-name");
            ToolkitKit.Tip(row, Loc.T(about), tip, 300);
            return ToolkitKit.E(row, "settings-values");
        }

        // 7-3: 0~100 in steps of 5. No rebuild while dragging, which would drop the drag; the sfx row plays one click at the new level on release.
        static void Volume(VisualElement box, Label tip, string key, float now, Action<float> set, bool clickOnRelease)
        {
            var values = Values(box, tip, key, key + "Tip");
            var slider = new Slider(0f, 100f);
            slider.AddToClassList("settings-slider");
            slider.SetValueWithoutNotify(Mathf.Round(now * 20f) * 5f);
            values.Add(slider);
            var num = ToolkitKit.L(values, slider.value.ToString("0"), "settings-num");
            slider.RegisterValueChangedCallback(e =>
            {
                var v = Mathf.Round(e.newValue / 5f) * 5f;
                slider.SetValueWithoutNotify(v);
                num.text = v.ToString("0");
                set(v / 100f);
            });
            if (clickOnRelease) slider.RegisterCallback<PointerUpEvent>(_ => Sound.Play(s => s.click), TrickleDown.TrickleDown);
        }

        static void Row(VisualElement box, ArtCatalog art, Label tip, string key, string[] values, int on, Action<int> pick, Action changed)
        {
            var chips = Values(box, tip, key, key + "Tip");
            for (var i = 0; i < values.Length; i++)
            {
                var n = i;
                ToolkitKit.Btn(chips, art, values[i], i == on ? BtnKind.Primary : BtnKind.Normal, () => { pick(n); changed(); })
                    .AddToClassList("settings-value");
            }
        }
    }
}
