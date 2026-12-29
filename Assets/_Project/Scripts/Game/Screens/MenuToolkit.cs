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

        public static UIDocument Build(Transform host, ArtCatalog art, IReadOnlyList<MenuRow> rows, int pick, Motion motion, Action<int> press)
        {
            var doc = ToolkitKit.Document(host, "Menu (UI Toolkit)", ToolkitKit.Shared(art.panel), art.menuDocument);
            var root = doc.rootVisualElement;
            // ui-style.md 12-4: the title first, and the list by itself when only the language changed.
            var from = motion.First ? 0.2f : 0f;
            var titles = root.Query(className: "title").ToList();
            for (var i = 0; i < titles.Count; i++) motion.In(titles[i], "title " + i, Fx.Slide(-30f), 0.3f, 0.1f + 0.06f * i);
            var shade = root.Q("shade");
            Shade(shade);
            motion.In(shade, "shade", Fx.Slide(-60f), 0.3f);
            Rows(root.Q("rows"), rows, pick, motion, from, 0.04f, press, root.Q<Label>("tip"));

            var languages = root.Q("languages");
            Languages(languages);
            motion.In(languages, "languages", Fx.Slide(0f, 8f), 0.2f, 0.45f);
            var version = root.Q<Label>("version");
            version.text = "v" + Application.version;
            motion.In(version, "version", Fx.Slide(0f, 8f), 0.2f, 0.45f);
            ToolkitKit.UseFonts(root);
            return doc;
        }

        // 8: 90% at the screen's edge, 72% at 420 px, gone at 940.
        public static void Shade(VisualElement e)
        {
            if (shadeFade == null) shadeFade = ToolkitKit.FadeTexture(64, (u, _) => CampToolkit.Seen(u < 420f / 940f ? Mathf.Lerp(0.9f, 0.72f, u * 940f / 420f) : 0.72f * (1f - u) * 940f / 520f));
            Fade(e, shadeFade, Ui.Rgb(0x0b0c12));
        }

        // 11: the moon's colour, seen as 24% at the left end. Drawn darker at six times the alpha, because so faint an alpha shows steps (ui.md).
        public static VisualElement Band(VisualElement row)
        {
            if (bandFade == null) bandFade = ToolkitKit.FadeTexture(64, (u, _) => 0.51f * Mathf.Pow(1f - u, 0.78f));
            var band = ToolkitKit.E(row, "moon-band");
            Fade(band, bandFade, Ui.Rgb(0x827a6d));
            return band;
        }

        // battle-hud.md 6-3 2: the pause list, over the battle and over the map.
        public static void List(VisualElement layer, string chapter, string title, IReadOnlyList<MenuRow> rows, int pick, Motion motion, Action<int> press, Label tip)
        {
            var shade = ToolkitKit.E(layer, "list-shade");
            Shade(shade);
            motion.In(shade, "shade", Fx.Slide(-60f), 0.2f);
            motion.Out(shade, "shade", Fx.Fade);
            var list = ToolkitKit.E(layer, "battle-list");
            list.name = "List";
            motion.Out(list, "list", Fx.Slide(-24f));
            if (chapter != null) ToolkitKit.L(list, chapter, "list-chapter semi");
            var name = ToolkitKit.L(list, title, "list-title display");
            ToolkitKit.Lines(list.Children(), "list", motion, 0f, 0.03f, -24f);
            Rows(ToolkitKit.E(list, "list-rows"), rows, pick, motion, 0.06f, 0.03f, press, tip);
            ToolkitKit.UseFonts(list);
            ToolkitKit.FitWidth(name, 68f, 44f, 880f);
        }

        // from, step: when the first row comes in and how long after it the next one.
        public static void Rows(VisualElement list, IReadOnlyList<MenuRow> rows, int pick, Motion motion, float from, float step, Action<int> press, Label tip)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var at = i;
                if (row.Line) motion.In(ToolkitKit.E(list, "row-line"), "line " + i, Fx.Spread, 0.16f, from + step * i);
                var e = ToolkitKit.E(list, "menu-row" + (row.Big ? " big" : "") + (row.Red ? " red" : "") + (i == pick ? " pick" : ""), true);
                Band(e);
                ToolkitKit.L(e, row.Name, row.Big ? "row-name display" : "row-name semi");
                if (!string.IsNullOrEmpty(row.Sub)) ToolkitKit.L(e, row.Sub, "row-sub");
                ToolkitKit.Click(e, () => press(at), row.Press != null);
                ToolkitKit.Tip(e, row.Tip, tip, beside: true);
                motion.In(e, "row " + row.Name, Fx.Slide(-24f), 0.2f, from + step * i);
                if (i == pick) Unfold(e, pick, motion, from + step * i);
            }
        }

        // From the half light the row under the pointer already has: from none, a press would blink it.
        static readonly Pose Brighten = (e, k) =>
        {
            e.style.scale = new Scale(new Vector2(Mathf.Lerp(0.7f, 1f, k), 1f));
            e.style.opacity = Mathf.Lerp(0.5f, 1f, k);
        };

        // ui-style.md 12-4: over the row just picked the band spreads, and its name gives way and comes back.
        static void Unfold(VisualElement row, int pick, Motion motion, float from = 0f)
        {
            var band = row.Q(className: "moon-band");
            motion.In(band, "band", Fx.Spread, 0.16f, from);
            motion.Change(band, "band pick", pick, Brighten, 0.16f);
            motion.Change(row.Q(className: "row-name"), "pick", pick, Fx.Nudge(8f));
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

        public static void Pick(UIDocument menu, int pick, Motion motion)
        {
            var i = 0;
            foreach (var row in menu.rootVisualElement.Q("rows").Children())
            {
                row.EnableInClassList("pick", i == pick);
                if (i++ == pick) Unfold(row, pick, motion);
            }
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
