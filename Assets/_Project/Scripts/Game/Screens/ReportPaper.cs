using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using static VampireSpawn.Game.Screens.ToolkitKit;

namespace VampireSpawn.Game.Screens
{
    // battle-hud.md 5-4, 5-6 (#207): what is written on the report, all of it there from the start but the ticks.
    // Places are in Battle.uss (.report, .rp-*); font sizes are here because the language scales them (localization.md 19).
    // Band, Mark and Dots draw the order sheet too (CampToolkit, stage-select.md 3-2).
    public sealed class ReportPaper
    {
        public static readonly Color Ink = Ui.Rgb(0x2e231b), Ink2 = Ui.Rgb(0x38281b), Blood = Ui.Rgb(0x8e1f2c), Gold = Ui.Rgb(0x553205), Doom = Ui.Rgb(0x7a1522);

        readonly StageEnding ending;
        readonly ArtCatalog art;
        readonly float scale = HandScale;
        readonly Action<VisualElement, string, long> tip;
        readonly VisualElement root;

        // next: the stage after this one, or null; first: this win opened it.
        public ReportPaper(StageEnding ending, VisualElement root, ArtCatalog art, Action<VisualElement, string, long> tip, OverInfo o, bool first, Stage next)
        {
            this.ending = ending;
            this.root = root;
            this.art = art;
            this.tip = tip;

            var head = E(root, "rp-head row");
            if (o.Camp) L(head, Loc.Text(o.Stage.Label), "rp-text rp-no display");
            Write(head, Loc.Text(o.Stage.Title), "", 46f, Ink2);
            var verdict = Write(root, Loc.T(o.Won ? "over.won" : "over.lost"), "rp-verdict", 210f, o.Won ? Gold : Doom);
            if (first && next == null) tip(verdict, Loc.T("over.campaignDone"), 300);
            Write(root, Loc.Text(o.Line), "rp-line", 35f, Ink2);
            if (!o.Won) return;

            Row(0, Kit.GoalIcon(o.Stage), Doom, Loc.Text(o.Stage.Objective), true, "camp.objective");
            Row(1, Kit.Icon.Star, Ink, Loc.Text(o.Stage.Bonus.Text), o.BonusOk, "camp.bonusGoal");
            E(root, "rp-dots").generateVisualContent += Dots;
            var stats = E(root, "rp-stats");
            Count(stats, "over.execs", Kit.Icon.Pop, Ink, o.Stats.Executed, Ink);
            Count(stats, "skeleton.name", Kit.Icon.Skulls, Doom, o.Kills, Ink);
            if (o.Camp) tip(Count(stats, "camp.reward", Kit.Icon.Gold, Gold, o.Result.ClearGold + o.Result.BonusGold, Gold), Loc.T(o.Result.FirstClear ? "over.firstClear" : "over.replayClear") + "\n"
                + Loc.T("over.bonus", Loc.Text(o.Stage.Bonus.Text)) + " · " + Loc.T(o.BonusOk ? "over.done" : "over.failed"), 300);
            if (first && next != null) Opened(next);
            E(root, "rp-sign").generateVisualContent += c => { for (var i = 0; i < Strokes.Length; i++) Nib(c.painter2D, Strokes[i], i < 3 ? 0.32f : 0.7f); };
        }

        // ---------- pieces ----------

        Label Write(VisualElement parent, string text, string classes, float size, Color color, bool number = false)
        {
            var l = L(parent, text, "rp-text " + classes, color);
            l.style.fontSize = number ? size : size * scale;
            return l;
        }

        void Pic(VisualElement parent, string icon, Color tint, string classes = "icon")
        {
            var e = E(parent, classes);
            Icon(e, art, icon);
            e.style.unityBackgroundImageTintColor = tint;
        }

        void Row(int i, string icon, Color iconColor, string text, bool done, string name)
        {
            var row = E(root, "rp-row r" + i);
            Band(row);
            Pic(row, icon, iconColor, "icon rp-icon");
            Write(row, text, "rp-what", 40f, Ink);
            var mark = E(row, "rp-mark");
            var drawn = 0f;
            mark.generateVisualContent += c => Mark(c.painter2D, drawn);
            // The lower rod has just rolled over it.
            if (done) ending.Track(0.78f + 0.04f * i, 0.12f, k => { drawn = k * k; mark.MarkDirtyRepaint(); });
            tip(row, Loc.T(name), 300);
        }

        VisualElement Count(VisualElement stats, string name, string icon, Color iconColor, int count, Color color)
        {
            var cell = E(stats, stats.childCount > 0 ? "rp-stat after" : "rp-stat");
            Write(cell, Loc.T(name), "rp-name", 28f, Ink2);
            var line = E(cell, "row");
            Pic(line, icon, iconColor);
            Write(line, count.ToString(), "rp-count", 66f, color, true);
            return cell;
        }

        void Opened(Stage next)
        {
            E(root, "rp-dots low").generateVisualContent += Dots;
            var row = E(root, "rp-next row");
            var stage = E(row, "row");
            Write(stage, Loc.T("over.next"), "", 28f, Ink2);
            Pic(stage, Kit.Icon.Flag, Ink);
            Write(stage, Loc.Text(next.Title), "", 34f, Ink);
            tip(stage, Loc.T("over.nextOpen", next.Label, next.Title), 300);
            foreach (var u in Campaign.UnlocksAt(Array.IndexOf(Campaign.Stages, next)))
            {
                var name = GameData.Type(u).Name;
                var unit = E(row, "rp-unit row");
                Pic(unit, art.Icon(u), Ink);
                Write(unit, Loc.Text(name), "", 34f, Ink);
                tip(unit, Loc.T("camp.new", name), 300);
            }
        }

        // ---------- ink ----------

        static Texture2D band;

        // Brown over paper is not black: 0.2 looks like the 13% of the spec. FadeTexture squares what it gets.
        public static void Band(VisualElement e)
        {
            e.style.backgroundImage = new StyleBackground(band ??= FadeTexture(64, (u, _) => Mathf.Sqrt(Mathf.InverseLerp(0.3f, 1f, u))));
            e.style.unityBackgroundImageTintColor = Ui.Alpha(Ui.Rgb(0x4a2e18), 0.2f);
        }

        static Vector2[] Line(params float[] xy)
        {
            var p = new Vector2[xy.Length / 2];
            for (var i = 0; i < p.Length; i++) p[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
            return p;
        }

        // A start point, then two handles and an end point per cubic.
        static Vector2[] Curve(params float[] xy)
        {
            var c = Line(xy);
            var p = new List<Vector2> { c[0] };
            for (var i = 0; i + 3 < c.Length; i += 3)
                for (var n = 1; n <= 16; n++)
                {
                    float t = n / 16f, u = 1f - t;
                    p.Add(u * u * u * c[i] + 3f * u * u * t * c[i + 1] + 3f * u * t * t * c[i + 2] + t * t * t * c[i + 3]);
                }
            return p.ToArray();
        }

        static Vector2[] Circle(float x, float y, float r)
        {
            var p = new Vector2[41];
            for (var i = 0; i < p.Length; i++) p[i] = new Vector2(x + r * Mathf.Cos(i * Mathf.PI / 20f), y + r * Mathf.Sin(i * Mathf.PI / 20f));
            return p;
        }

        // battle-hud.md 5-6 1.
        static readonly Vector2[][][] Strokes =
        {
            new[] { Line(50, 12, 50, 88), Line(20, 44, 80, 44) },
            new[] { Circle(50, 12, 7), Circle(20, 44, 7), Circle(80, 44, 7) },
            new[] { Line(50, 31, 63, 44, 50, 57, 37, 44, 50, 31), Line(27, 88, 73, 88), Line(33, 98, 67, 98), Line(40, 108, 60, 108) },
            new[] { Curve(106, 72, 112, 34, 138, 20, 138, 48, 138, 84, 106, 88, 120, 62, 132, 38, 160, 30, 160, 58, 160, 82, 172, 78, 180, 58, 186, 44, 198, 48, 196, 62,
                194, 80, 208, 76, 218, 58, 228, 42, 242, 50, 234, 66, 226, 84, 254, 76, 294, 34) },
            new[] { Curve(288, 54, 250, 90, 160, 104, 112, 98, 150, 84, 230, 84, 292, 74) },
        };

        // Two halves: one closed band would fill its own hole.
        static readonly Vector2[][] Box = { Line(3, 4, 31, 2, 32, 31), Line(32, 31, 4, 32, 3, 4) };
        static readonly Vector2[] Yes = Line(-1, 17, 12, 29, 36, 0);

        // The first part (0..1 of the length) of a line.
        static List<Vector2> Drawn(Vector2[] line, float part)
        {
            var left = 0f;
            for (var i = 1; i < line.Length; i++) left += Vector2.Distance(line[i - 1], line[i]);
            left *= part;
            var p = new List<Vector2> { line[0] };
            for (var i = 1; i < line.Length && left > 0f; i++)
            {
                var d = Vector2.Distance(line[i - 1], line[i]);
                p.Add(d <= left ? line[i] : Vector2.Lerp(line[i - 1], line[i], left / d));
                left -= d;
            }
            return p;
        }

        // A broad nib held at 45 degrees: the same line seven times along the nib, so the width follows the direction.
        static void Nib(Painter2D p, Vector2[][] lines, float spread)
        {
            p.strokeColor = Ink;
            p.lineWidth = 2.2f;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            foreach (var line in lines)
                for (var n = -3; n <= 3; n++)
                {
                    var off = new Vector2(n * spread, -n * spread);
                    p.BeginPath();
                    p.MoveTo(line[0] + off);
                    for (var i = 1; i < line.Length; i++) p.LineTo(line[i] + off);
                    p.Stroke();
                }
        }

        // One brush line as a filled band whose edges wander by a fixed amount (no randomness, overview.md).
        static void Rough(Painter2D p, IReadOnlyList<Vector2> line, float width, Color color)
        {
            var at = new List<Vector2>();
            for (var i = 1; i < line.Count; i++)
            {
                var steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(line[i - 1], line[i]) / 3f));
                for (var n = i == 1 ? 0 : 1; n <= steps; n++) at.Add(Vector2.Lerp(line[i - 1], line[i], n / (float)steps));
            }
            Vector2 Edge(int i, float side)
            {
                var dir = (at[Mathf.Min(i + 1, at.Count - 1)] - at[Mathf.Max(i - 1, 0)]).normalized;
                var wander = 0.35f * Mathf.Sin(i * 2.3f + side) + 0.35f * Mathf.Sin(i * 5.1f + side * 4f);
                return at[i] + new Vector2(-dir.y, dir.x) * side * (width / 2f + wander);
            }
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(Edge(0, 1f));
            for (var i = 1; i < at.Count; i++) p.LineTo(Edge(i, 1f));
            for (var i = at.Count - 1; i >= 0; i--) p.LineTo(Edge(i, -1f));
            p.ClosePath();
            p.Fill(FillRule.NonZero);
        }

        // The box, and the first part (0..1) of its tick.
        public static void Mark(Painter2D p, float part)
        {
            foreach (var half in Box) Rough(p, half, 2.6f, Ui.Alpha(Ink, 0.85f));
            if (part > 0f) Rough(p, Drawn(Yes, part), 6f, Blood);
        }

        public static void Dots(MeshGenerationContext c)
        {
            var p = c.painter2D;
            p.strokeColor = Ui.Alpha(Ink, 0.55f);
            p.lineWidth = 2f;
            p.BeginPath();
            for (var x = 0f; x < c.visualElement.contentRect.width; x += 4f)
            {
                p.MoveTo(new Vector2(x, 1f));
                p.LineTo(new Vector2(x + 2f, 1f));
            }
            p.Stroke();
        }
    }
}
