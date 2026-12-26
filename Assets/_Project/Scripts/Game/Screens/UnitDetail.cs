using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static VampireSpawn.Game.Screens.ToolkitKit;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/unit-detail.md: the one window that shows a unit in full, drawn above whichever screen opened it. Read-only.
    // The opening screen owns the keys (T, Esc, arrows) and checks IsOpen to hold its own input back.
    public sealed class UnitDetail
    {
        static readonly Color SpawnInk = Ui.Rgb(0x6a2f80), SpawnIcon = Ui.Rgb(0xb56bd0);

        public static bool IsOpen { get; private set; }

        static Texture2D shade;

        readonly ArtCatalog art;
        readonly VisualElement layer;
        readonly Label tip;
        readonly Action changed;
        IReadOnlyList<string> kinds;
        Func<string, DetailModel> page;
        Action<int> onPage;
        int index;

        // changed: told when the window opens and closes, for a screen that hides its own words behind it (ui-style.md 5-3 7).
        public UnitDetail(Transform host, ArtCatalog art, Action changed = null)
        {
            this.art = art;
            this.changed = changed;
            // Its own panel one order above, so it covers both the shared camp panel and the battle's zoomed copy.
            var panel = Zoomed(art.panel, 1f);
            panel.sortingOrder = art.panel.sortingOrder + 10f;
            var root = Document(host, "Unit Detail (UI Toolkit)", panel, art.detailDocument).rootVisualElement.Q("detail");
            layer = root.Q("layer");
            tip = root.Q<Label>("tip");
            root.RegisterCallback<DetachFromPanelEvent>(_ => IsOpen = false);
            IsOpen = false;
        }

        public void Show(DetailModel m)
        {
            kinds = null;
            Open(m);
        }

        // A unit type opened from a list: the arrows walk that list (unit-detail.md 12).
        public void Browse(IReadOnlyList<string> list, int at, Func<string, DetailModel> page, Action<int> onPage = null)
        {
            kinds = list;
            index = Mathf.Clamp(at, 0, list.Count - 1);
            this.page = page;
            this.onPage = onPage;
            Open(page(list[index]));
        }

        public void Step(int by)
        {
            if (!IsOpen || kinds == null) return;
            var next = Mathf.Clamp(index + by, 0, kinds.Count - 1);
            if (next == index) return;
            index = next;
            Fill(page(kinds[index]));
            onPage?.Invoke(index);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            tip.style.display = DisplayStyle.None;
            layer.Clear();
            changed?.Invoke();
        }

        void Open(DetailModel m)
        {
            var win = Fill(m);
            if (IsOpen) return;
            IsOpen = true;
            Fx.Appear(win);
            changed?.Invoke();
        }

        VisualElement Fill(DetailModel m)
        {
            tip.style.display = DisplayStyle.None;
            layer.Clear();
            var veil = Veil(layer, 0.22f, Close);
            // ui-style.md 5-3 6: nothing 296 left of the paper, all of it from 64 inside; Detail.uss starts it there and runs it to the screen's edge.
            var dark = E(veil, "detail-shade");
            dark.style.backgroundImage = new StyleBackground(shade ??= FadeTexture(64, (u, _) => CampToolkit.Seen(0.72f * Mathf.Clamp01(u * 1160f / 360f))));
            dark.style.unityBackgroundImageTintColor = Ui.Rgb(0x09080c);

            var paper = Window(veil, m.Ally ? "mat-page detail-paper" : "mat-black detail-paper", "Detail " + m.Icon, Close);
            var icons = m.Ally ? ReportPaper.Ink2 : m.Enemy ? Ui.Rgb(0xe0475f) : SpawnIcon;
            var first = m.Ally ? ReportPaper.Ink2 : m.Enemy ? Ui.Rgb(0xf39aa7) : Ui.Rgb(0xd3a0ea);

            var head = E(paper, "detail-head");
            if (!m.Ally)
            {
                var look = art.Icon(m.Icon);
                Pic(head, string.IsNullOrEmpty(look) || art.Ui(look) == null ? m.Fallback : look, first);
            }
            L(head, m.RoleText, m.Ally ? "detail-role" : "detail-role semi", first);
            Cost(head, Kit.Icon.Pop, "battle.pop", m.Pop, first);
            Cost(head, Kit.Icon.Silver, "battle.silver", m.Silver, first);
            foreach (var s in m.States)
            {
                var c = m.Ally ? OnPage(s.Color) : BattleHud.OnDark(s.Color);
                var chip = E(head, "detail-chip", true);
                chip.name = "State " + s.Id;
                chip.style.borderTopColor = chip.style.borderBottomColor = chip.style.borderLeftColor = chip.style.borderRightColor = Ui.Alpha(c, m.Ally ? 0.7f : 0.31f);
                E(chip, "detail-dot").style.backgroundColor = c;
                L(chip, s.Name, null, c);
                Tip(chip, Titled(s.Name, BattleHud.OnDark(s.Color), s.Desc), tip, 500, true);
            }
            if (kinds != null && kinds.Count > 1) L(head, Loc.T("detail.browse"), "detail-browse", first);
            var name = L(paper, m.Name, "detail-name hand");

            var stats = E(paper, "detail-stats");
            foreach (var s in m.Stats)
            {
                var cell = E(stats, "detail-stat");
                Pic(cell, s.Icon, icons);
                var value = L(cell, s.Value, "detail-value extra");
                if (s.Low) value.style.color = ReportPaper.Doom;
                else if (s.Changed) value.style.color = ReportPaper.Gold;
                L(cell, s.Label, "detail-label");
                if (s.Tip != null) Tip(cell, Titled(s.Label, Ui.Candle, s.Tip), tip, 500, true);
            }
            var line = E(paper, "detail-line");
            if (m.Ally) line.generateVisualContent += Scrawl;

            var body = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            body.AddToClassList("detail-body");
            paper.Add(body);
            if (m.Skills.Count > 0)
            {
                var part = E(body, "detail-part");
                if (m.Ally) L(part, Loc.T("detail.sec.skills"), "detail-title");
                foreach (var s in m.Skills) Skill(part, s, icons);
            }
            if (m.Upgrades != null)
            {
                var part = E(body, m.Skills.Count > 0 ? "detail-part next" : "detail-part");
                L(part, Loc.T("detail.sec.upgrades"), "detail-title");
                foreach (var u in m.Upgrades) Upgrade(part, u);
            }
            if (m.Spawn != null) Strip(paper.parent, m.Spawn);
            UseFonts(layer);
            FitWidth(name, 100f * HandScale, 56f * HandScale, 642f);
            return paper.parent;
        }

        VisualElement Pic(VisualElement parent, string sprite, Color tint)
        {
            var e = E(parent, "icon");
            Icon(e, art, sprite);
            e.style.unityBackgroundImageTintColor = tint;
            return e;
        }

        void Cost(VisualElement head, string icon, string word, int n, Color c)
        {
            if (n <= 0) return;
            var cost = E(head, "detail-cost");
            Pic(cost, icon, c);
            L(cost, Loc.T(word) + " " + n, null, c);
        }

        // unit-detail.md 9, 11: a skill, or an enemy's trait, which has no tag.
        void Skill(VisualElement part, DetailModel.Skill s, Color icons)
        {
            var row = E(part, part.Q(className: "detail-skill") == null ? "detail-skill" : "detail-skill next");
            Pic(row, s.Icon, icons);
            var text = E(row, "detail-skill-text");
            var head = E(text, "detail-skill-head");
            L(head, s.Name, "detail-skill-name");
            if (s.Key != null) L(head, s.Key, "key-box semi");
            if (s.Tag != null) L(head, s.Tag, "detail-tag");
            L(text, s.Desc, "detail-desc");
        }

        // 10.
        void Upgrade(VisualElement part, DetailModel.Up u)
        {
            var row = E(part, "detail-up");
            var ring = E(row, u.Own ? "detail-ring own" : "detail-ring");
            if (u.Own) ring.generateVisualContent += Tick;
            L(row, u.Name, "detail-up-name");
            L(row, u.Effect, "detail-up-effect semi");
            if (!u.Inherit) return;
            Pic(row, Kit.Icon.Fang, SpawnInk);
            L(row, Loc.T("camp.inheritTag"), "detail-keep", SpawnInk);
        }

        static void Tick(MeshGenerationContext c)
        {
            var p = c.painter2D;
            p.lineWidth = 2.5f;
            p.strokeColor = Ui.Rgb(0xf3e8d2);
            p.BeginPath();
            p.MoveTo(new Vector2(4.5f, 9.5f));
            p.LineTo(new Vector2(8f, 13f));
            p.LineTo(new Vector2(13.5f, 5.5f));
            p.Stroke();
        }

        // 8: hp, atk, def, mov, rng of the spawn this unit would rise as, on a piece of the enemy's paper.
        void Strip(VisualElement win, int[] spawn)
        {
            var strip = Mat(win, "mat-black detail-strip", true);
            var title = E(strip, "row");
            Pic(title, Kit.Icon.Fang, SpawnIcon);
            L(title, Loc.T("detail.sec.spawn"), null, Ui.Rgb(0xd3a0ea));
            var stats = E(strip, "row stats");
            var icons = new[] { Kit.Icon.Hp, Kit.Icon.Atk, Kit.Icon.Def, Kit.Icon.Mov, Kit.Icon.Rng };
            for (var i = 0; i < icons.Length; i++)
            {
                Pic(stats, icons[i], SpawnIcon);
                L(stats, spawn[i].ToString(), "extra");
            }
            Tip(strip, Loc.T("detail.ifSpawn"), tip, 500);
        }

        // unit-detail.md 4-1: a state's colour as ink.
        static Color OnPage(Color c) => c == Ui.Blood ? ReportPaper.Doom : c == Ui.Candle ? ReportPaper.Gold : c == Ui.Spawn ? SpawnInk : ReportPaper.Ink2;

        static string Titled(string name, Color c, string text) => "<b><color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + name + "</color></b>\n" + text;
    }
}
