using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/settings.md: the window over the main menu or the battle HUD (each screen's USS sizes it). A picked value is saved at once and the screen rebuilds through changed.
    public static class SettingsToolkit
    {
        public static void Build(VisualElement screen, ArtCatalog art, Label tip, Action close, Action changed)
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

            var done = ToolkitKit.Btn(box, art, Loc.T("settings.close"), BtnKind.Normal, "Esc", close);
            done.AddToClassList("settings-close");
            ToolkitKit.KeepClearOfKey(done, "Esc");
            ToolkitKit.UseFonts(screen);
        }

        // 7-3: 0~100 in steps of 5. No rebuild while dragging, which would drop the drag; the sfx row plays one click at the new level on release.
        static void Volume(VisualElement box, Label tip, string key, float now, Action<float> set, bool clickOnRelease)
        {
            var row = ToolkitKit.E(box, "settings-row", true);
            ToolkitKit.L(row, Loc.T(key), "settings-name");
            ToolkitKit.Tip(row, Loc.T(key + "Tip"), tip, 300);
            var values = ToolkitKit.E(row, "settings-values");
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
            var row = ToolkitKit.E(box, "settings-row", true);
            ToolkitKit.L(row, Loc.T(key), "settings-name");
            ToolkitKit.Tip(row, Loc.T(key + "Tip"), tip, 300);
            var chips = ToolkitKit.E(row, "settings-values");
            for (var i = 0; i < values.Length; i++)
            {
                var n = i;
                ToolkitKit.Btn(chips, art, values[i], i == on ? BtnKind.Primary : BtnKind.Normal, null, () => { pick(n); changed(); })
                    .AddToClassList("settings-value");
            }
        }
    }
}
