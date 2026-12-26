using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/main-menu.md 5, battle-hud.md 6-3: one row of the list. Without Press it is greyed and the arrows skip it. Line: a rule above it. Open: its window is up.
    public sealed class MenuRow
    {
        public string Name, Sub, Tip;
        public bool Big, Red, Line, Open;
        public Action Press;
    }

    // docs/ui/main-menu.md. Layout and look are Assets/_Project/UI/Menu.uxml and .uss; this fills the rows and the languages and draws the two fades. The battle menu has the same list.
    public static class MenuToolkit
    {
        static Texture2D shadeFade, bandFade;

        public static UIDocument Build(Transform host, ArtCatalog art, IReadOnlyList<MenuRow> rows, int pick, Action<int> press)
        {
            var doc = ToolkitKit.Document(host, "Menu (UI Toolkit)", ToolkitKit.Shared(art.panel), art.menuDocument);
            var root = doc.rootVisualElement;
            Shade(root.Q("shade"));
            Rows(root.Q("rows"), rows, pick, press, root.Q<Label>("tip"));

            Languages(root.Q("languages"));
            root.Q<Label>("version").text = "v" + Application.version;
            ToolkitKit.UseFonts(root);
            return doc;
        }

        // 8: 90% at the screen's edge, 72% at 420 px, gone at 940.
        public static void Shade(VisualElement e)
        {
            if (shadeFade == null) shadeFade = ToolkitKit.FadeTexture(64, (u, _) => CampToolkit.Seen(u < 420f / 940f ? Mathf.Lerp(0.9f, 0.72f, u * 940f / 420f) : 0.72f * (1f - u) * 940f / 520f));
            Fade(e, shadeFade, Ui.Rgb(0x0b0c12));
        }

        // 11: the moon's colour, seen as 24% at the left end. The blend rounds alpha to 8 bits, so that colour itself showed as 11 steps; a quarter of its light at four times the alpha has 66.
        public static void Band(VisualElement row)
        {
            if (bandFade == null) bandFade = ToolkitKit.FadeTexture(64, (u, _) => 0.51f * Mathf.Pow(1f - u, 0.78f));
            Fade(ToolkitKit.E(row, "moon-band"), bandFade, Ui.Rgb(0x7d755c));
        }

        public static void Rows(VisualElement list, IReadOnlyList<MenuRow> rows, int pick, Action<int> press, Label tip)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var at = i;
                if (row.Line) ToolkitKit.E(list, "row-line");
                var e = ToolkitKit.E(list, "menu-row" + (row.Big ? " big" : "") + (row.Red ? " red" : "") + (i == pick ? " pick" : ""), true);
                Band(e);
                ToolkitKit.L(e, row.Name, row.Big ? "row-name display" : "row-name semi");
                if (!string.IsNullOrEmpty(row.Sub)) ToolkitKit.L(e, row.Sub, "row-sub");
                ToolkitKit.Click(e, () => press(at), row.Press != null);
                ToolkitKit.Tip(e, row.Tip, tip, beside: true);
            }
        }

        // ui-style.md 5-3 3: the band shows the row whose window is open; a pick that went grey falls back to the first row.
        public static int Picked(IReadOnlyList<MenuRow> rows, int pick)
        {
            for (var i = 0; i < rows.Count; i++) if (rows[i].Open) return i;
            return pick < rows.Count && rows[pick].Press != null ? pick : 0;
        }

        // 11: arrows skip greyed rows and stop at the ends.
        public static int Step(IReadOnlyList<MenuRow> rows, int pick, int dir)
        {
            for (var i = pick + dir; i >= 0 && i < rows.Count; i += dir)
                if (rows[i].Press != null) return i;
            return pick;
        }

        public static void Pick(UIDocument menu, int pick)
        {
            var i = 0;
            foreach (var row in menu.rootVisualElement.Q("rows").Children()) row.EnableInClassList("pick", i++ == pick);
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
                ToolkitKit.Click(label, () => { if (l != Loc.Current) LocalizationSettings.SelectedLocale = l; });
                row.Add(label);
            }
            // Temporary (#175): removed with Campaign.Trial once the trial stage has been judged.
            if (GameData.Stages.FirstOrDefault(s => s.Id == Campaign.Trial) is Stage trial)
            {
                var play = new Label(Loc.Text(trial.Title));
                play.AddToClassList("lang");
                play.AddToClassList("trial");
                ToolkitKit.Click(play, () => App.GoBattle(trial, demo: true));
                row.Add(play);
            }
        }
    }
}
