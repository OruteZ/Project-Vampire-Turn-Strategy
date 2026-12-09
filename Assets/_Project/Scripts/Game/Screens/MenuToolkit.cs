using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/main-menu.md. Layout and look are Assets/_Project/UI/Menu.uxml and .uss;
    // this only fills text, pictures and clicks. Pictures come from ArtCatalog by name so tools/assets/scan.mjs still sees them.
    public static class MenuToolkit
    {
        // Crest_*_Large_01 is a demon skull; Large_03 has none, so the hunters' menu wears it (ui-style.md 5-3).
        public const string Crest = "Crest_DarkFantasyMenus_Large_03";

        // selected: 0 campaign, 1 load, 2 demo, top to bottom (main-menu.md 5).
        public static UIDocument Build(Transform host, ArtCatalog art, Campaign campaign, Action demo, Action camp, Action load, SaveRow[] saves, int selected, Action settings)
        {
            var doc = ToolkitKit.Document(host, "Menu (UI Toolkit)", ToolkitKit.Shared(art.panel), art.menuDocument);
            var root = doc.rootVisualElement;
            ToolkitKit.Prefab(root.Q("crest"), art.UiPrefab(Crest));
            ToolkitKit.Prefab(root.Q("break"), art.UiPrefab("Component_DarkFantasyMenus_Section_Break_02"));
            var tip = root.Q<Label>("tip");

            var s0 = GameData.Stages[0];
            var demoMeta = Card(root.Q("demo"), art, Kit.Icon.Sword, Loc.T("menu.demo"), Loc.T("menu.demoDesc"), demo, selected == 2, tip);
            ToolkitKit.Value(demoMeta, art, Kit.Icon.Pop, s0.Pop.ToString(), Ui.Candle, Ui.Candle);
            if (s0.Silver > 0) ToolkitKit.Value(demoMeta, art, Kit.Icon.Silver, s0.Silver.ToString(), Ui.Candle, Ui.Candle);
            var campMeta = Card(root.Q("camp"), art, Kit.Icon.Home, Loc.T("menu.campaign"), Loc.T("menu.campaignDesc"), camp, selected == 0, tip);
            ToolkitKit.Value(campMeta, art, Kit.Icon.Flag, Campaign.Stages.Count(campaign.IsCleared) + "/" + Campaign.Stages.Length, Ui.Steel, Ui.Bone);
            ToolkitKit.Value(campMeta, art, Kit.Icon.Gold, campaign.Gold.ToString(), Ui.Candle, Ui.Candle);
            // main-menu.md 6: with no save the row greys and cannot be pressed, but stays with its tooltip.
            var any = HasSave(saves);
            var loadCard = root.Q("load");
            var loadMeta = Card(loadCard, art, Kit.Icon.Turn, Loc.T("save.load"), Loc.T(any ? "menu.loadDesc" : "menu.loadNone"), any ? load : null, selected == 1, tip);
            loadCard.EnableInClassList("disabled", !any);
            var latest = SaveRows.Latest(saves);
            if (latest.Length > 0) ToolkitKit.Value(loadMeta, art, Kit.Icon.Flag, latest, Ui.Steel, Ui.Bone);

            Shade(root.Q("shade"));
            var row = root.Q("languages");
            var open = new Label(Loc.T("settings.open"));
            open.AddToClassList("lang");
            UiSound.Add(open);
            open.RegisterCallback<ClickEvent>(_ => settings?.Invoke());
            row.Add(open);
            // Temporary (#175): removed with Campaign.Trial once the trial stage has been judged.
            if (GameData.Stages.FirstOrDefault(s => s.Id == Campaign.Trial) is Stage trial)
            {
                var play = new Label(Loc.Text(trial.Title));
                play.AddToClassList("lang");
                UiSound.Add(play);
                play.RegisterCallback<ClickEvent>(_ => App.GoBattle(trial, demo: true));
                row.Add(play);
            }
            Languages(row);
            root.Q<Label>("version").text = "v" + Application.version;
            return doc;
        }

        public static bool HasSave(SaveRow[] saves) => saves.Any(r => r.State != SlotState.Empty);

        static VisualElement Card(VisualElement card, ArtCatalog art, string icon, string title, string desc, Action click, bool on, Label tip)
        {
            card.EnableInClassList("on", on);
            ToolkitKit.Picture(card.Q(className: "card-icon"), art.Ui(icon));
            card.Q<Label>(className: "card-name").text = title;
            UiSound.Add(card);
            card.RegisterCallback<ClickEvent>(_ => click?.Invoke());
            ToolkitKit.Tip(card, desc, tip);
            return card.Q(className: "card-meta");
        }

        static Texture2D leftFade;

        // main-menu.md 8: dark behind the menu column, full under the menu (to 30% of the width), clear from 62% so the castle stays bright.
        static void Shade(VisualElement e)
        {
            e.style.backgroundImage = new StyleBackground(leftFade ??= ToolkitKit.FadeTexture(64, (u, _) => Mathf.Sqrt(1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.62f, u)))));
            e.style.unityBackgroundImageTintColor = Ui.Alpha(Ui.Ink, 0.85f);
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Length) { x = Length.Percent(100), y = Length.Percent(100) };
        }

        static void Languages(VisualElement row)
        {
            foreach (var locale in LocalizationSettings.AvailableLocales.Locales.OrderBy(l => l.SortOrder))
            {
                var label = new Label(locale.LocaleName);
                label.AddToClassList("lang");
                label.EnableInClassList("current", locale == Loc.Current);
                var l = locale;
                UiSound.Add(label);
                label.RegisterCallback<ClickEvent>(_ => { if (l != Loc.Current) LocalizationSettings.SelectedLocale = l; });
                row.Add(label);
            }
        }
    }
}
