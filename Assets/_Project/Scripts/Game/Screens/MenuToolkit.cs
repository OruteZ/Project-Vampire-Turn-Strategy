using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/main-menu.md 5: one row of the list. Without Press it is greyed and the arrows skip it.
    public sealed class MenuRow
    {
        public string Name, Sub, Tip;
        public bool Big;
        public Action Press;
    }

    // docs/ui/main-menu.md. Layout and look are Assets/_Project/UI/Menu.uxml and .uss; this fills the rows and the languages and draws the two fades.
    public static class MenuToolkit
    {
        static Texture2D shadeFade, bandFade;

        public static UIDocument Build(Transform host, ArtCatalog art, IReadOnlyList<MenuRow> rows, int pick)
        {
            var doc = ToolkitKit.Document(host, "Menu (UI Toolkit)", ToolkitKit.Shared(art.panel), art.menuDocument);
            var root = doc.rootVisualElement;
            // 8: 90% at the screen's edge, 72% at 420 px, gone at 940.
            shadeFade ??= ToolkitKit.FadeTexture(64, (u, _) => CampToolkit.Seen(u < 420f / 940f ? Mathf.Lerp(0.9f, 0.72f, u * 940f / 420f) : 0.72f * (1f - u) * 940f / 520f));
            Fade(root.Q("shade"), shadeFade, Ui.Rgb(0x0b0c12));
            // 11: 24% at the left end. Light adds in linear space, so the seen a needs a^2.2; FadeTexture squares what it gets.
            bandFade ??= ToolkitKit.FadeTexture(64, (u, _) => Mathf.Pow(0.24f * (1f - u), 1.1f));

            var list = root.Q("rows");
            var tip = root.Q<Label>("tip");
            foreach (var row in rows)
            {
                var e = ToolkitKit.E(list, row.Big ? "menu-row big" : "menu-row", true);
                e.EnableInClassList("disabled", row.Press == null);
                Fade(ToolkitKit.E(e, "band"), bandFade, Ui.Sun);
                ToolkitKit.L(e, row.Name, row.Big ? "row-name display" : "row-name semi");
                ToolkitKit.L(e, row.Sub, "row-sub");
                Clickable(e, () => row.Press?.Invoke());
                ToolkitKit.Tip(e, row.Tip, tip, beside: true);
            }
            Pick(doc, pick);

            Languages(root.Q("languages"));
            root.Q<Label>("version").text = "v" + Application.version;
            ToolkitKit.UseFonts(root);
            return doc;
        }

        public static void Pick(UIDocument menu, int pick)
        {
            var i = 0;
            foreach (var row in menu.rootVisualElement.Q("rows").Children()) row.EnableInClassList("on", i++ == pick);
        }

        static void Clickable(VisualElement e, Action click)
        {
            UiSound.Add(e);
            e.RegisterCallback<ClickEvent>(_ => click());
        }

        static void Fade(VisualElement e, Texture2D fade, Color tint)
        {
            e.style.backgroundImage = new StyleBackground(fade);
            e.style.unityBackgroundImageTintColor = tint;
        }

        static void Languages(VisualElement row)
        {
            foreach (var locale in LocalizationSettings.AvailableLocales.Locales.OrderBy(l => l.SortOrder))
            {
                var label = new Label(locale.LocaleName);
                label.AddToClassList("lang");
                if (locale == Loc.Current) { label.AddToClassList("current"); label.AddToClassList("display"); }
                var l = locale;
                Clickable(label, () => { if (l != Loc.Current) LocalizationSettings.SelectedLocale = l; });
                row.Add(label);
            }
            // Temporary (#175): removed with Campaign.Trial once the trial stage has been judged.
            if (GameData.Stages.FirstOrDefault(s => s.Id == Campaign.Trial) is Stage trial)
            {
                var play = new Label(Loc.Text(trial.Title));
                play.AddToClassList("lang");
                play.AddToClassList("trial");
                Clickable(play, () => App.GoBattle(trial, demo: true));
                row.Add(play);
            }
        }
    }
}
