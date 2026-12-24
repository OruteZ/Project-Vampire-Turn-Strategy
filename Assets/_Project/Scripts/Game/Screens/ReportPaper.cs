using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using static VampireSpawn.Game.Screens.ToolkitKit;

namespace VampireSpawn.Game.Screens
{
    // battle-hud.md 5-4, 5-6 (#207): what is written on the report, all of it there from the start but the ticks and the seal.
    // Places are in Battle.uss (.report, .rp-*); font sizes are here because the language scales them (localization.md 19).
    public sealed class ReportPaper
    {
        public static readonly Color Ink = Ui.Rgb(0x2e231b), Faint = Ui.Rgb(0x4a3828), Blood = Ui.Rgb(0x8e1f2c), Gold = Ui.Rgb(0x6a410a), Doom = Ui.Rgb(0x7a1522);

        readonly StageEnding ending;
        readonly ArtCatalog art;
        readonly float scale;
        readonly Action<VisualElement, string, long> tip;
        readonly VisualElement root;

        // next: the stage after this one, or null; first: this win opened it.
        public ReportPaper(StageEnding ending, VisualElement root, ArtCatalog art, Action<VisualElement, string, long> tip, OverInfo o, bool first, Stage next)
        {
            this.ending = ending;
            this.root = root;
            this.art = art;
            this.tip = tip;
            scale = float.TryParse(Loc.T("font.handScale"), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent) ? percent / 100f : 1f;

            Head(o, first && next == null);
            if (!o.Won) return;
            Row(0, Kit.Icon.Boss, Blood, "battle.objective", Loc.Text(o.Stage.Objective), true);
            Row(1, Kit.Icon.Star, Ink, "battle.bonus", Loc.Text(o.Stage.Bonus.Text), o.BonusOk);
            Row(2, Kit.Icon.Skulls, Ink, "skeleton.name", o.Kills, Ink);
            var executed = o.Stats.Executed;
            Row(3, Kit.Icon.Dead, executed > 0 ? Blood : Ink, "over.execs", executed, executed > 0 ? Blood : Faint);
            if (o.Camp)
            {
                tip(Pay(o.Result.ClearGold + o.Result.BonusGold), Loc.T(o.Result.FirstClear ? "over.firstClear" : "over.replayClear") + "\n"
                    + Loc.T("over.bonus", Loc.Text(o.Stage.Bonus.Text)) + " · " + Loc.T(o.BonusOk ? "over.done" : "over.failed"), 300);
                if (first && next != null) Opened(next);
            }
            E(root, "rp-sign").generateVisualContent += c => { for (var i = 0; i < Strokes.Length; i++) Nib(c.painter2D, Strokes[i], i < 3 ? 0.32f : 0.7f); };
            Seal();
        }

        // ---------- pieces ----------

        Label Write(VisualElement parent, string text, string classes, float size, Color color, bool number = false)
        {
            var l = L(parent, text, "rp-text " + classes, color);
            l.style.fontSize = number ? size : size * scale;
            return l;
        }

        void Head(OverInfo o, bool last)
        {
            var verdict = Write(root, Loc.T(o.Won ? "over.won" : "over.lost"), "rp-mid rp-verdict", 156f, o.Won ? Gold : Doom);
            if (last) tip(verdict, Loc.T("over.campaignDone"), 300);
            var number = o.Camp ? Array.IndexOf(Campaign.Stages, o.Stage) + 1 : 0;
            if (number > 0)
            {
                var ring = E(root, "rp-ring");
                ring.generateVisualContent += c => Ring(c.painter2D, c.visualElement.contentRect);
                Write(ring, number.ToString(), "fill rp-mid", 35f, Ink, true);
            }
            Write(root, Loc.Text(o.Stage.Title), number > 0 ? "rp-title" : "rp-title alone", 58f, Ink);
            Write(root, Loc.Text(o.Line), "rp-line", 34f, Faint);
            E(root, "rp-rule").generateVisualContent += c => Rule(c.painter2D);
        }

        VisualElement RowBox(int i, string icon, Color iconColor, string name, string text)
        {
            var row = E(root, "rp-row r" + i);
            E(row, "rp-dots").generateVisualContent += c => Dots(c.painter2D);
            Pic(row, art, icon, iconColor, "icon rp-icon");
            if (text == null) Write(row, Loc.T(name), "rp-solo", 35f, Ink);
            else
            {
                Write(row, Loc.T(name), "rp-label", 27f, Faint);
                Write(row, text, "rp-what", 35f, Ink);
            }
            return row;
        }

        void Row(int i, string icon, Color iconColor, string name, string text, bool done)
        {
            var mark = E(RowBox(i, icon, iconColor, name, text ?? ""), "rp-mark");
            var drawn = 0f;
            mark.generateVisualContent += c => Mark(c.painter2D, drawn);
            // The lower rod has just rolled over it.
            if (done) ending.Track(0.79f + 0.04f * i, 0.12f, k => { drawn = k * k; mark.MarkDirtyRepaint(); });
        }

        void Row(int i, string icon, Color iconColor, string name, int count, Color color) =>
            Write(RowBox(i, icon, iconColor, name, null), count.ToString(), "rp-value", 54f, color, true);

        VisualElement Pay(int total)
        {
            var row = E(E(root, "rp-centre rp-reward"), "row", true);
            Write(row, Loc.T("camp.reward"), "", 38f, Faint);
            Pic(row, art, Kit.Icon.Gold, Gold, "icon rp-coin");
            Write(row, total.ToString(), "", 72f, Gold, true);
            return row;
        }

        void Opened(Stage next)
        {
            var row = E(E(root, "rp-centre rp-unlock"), "row", true);
            Pic(row, art, Kit.Icon.Flag, Faint);
            Write(row, Loc.Text(next.Title), "", 29f, Faint);
            foreach (var u in Campaign.UnlocksAt(Array.IndexOf(Campaign.Stages, next))) tip(Pic(row, art, art.Icon(u), Faint, "icon new"), Loc.T("camp.new", GameData.Type(u).Name), 200);
            tip(row, Loc.T("over.nextOpen", next.Label, next.Title), 400);
        }

        void Seal()
        {
            const float Drop = 1.4f, Fall = 0.14f;
            var seal = E(root, "rp-seal");
            ending.Track(Drop, Fall, k =>
            {
                seal.style.opacity = k;
                seal.style.scale = new Scale(Vector3.one * Mathf.Lerp(1.45f, 1f, k * k));
            });
            ending.At(Drop + Fall, () => Sound.Play(x => x.place));
        }

        // ---------- ink ----------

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

        // The box in two halves, like the ring.
        static readonly Vector2[][] Box = { Line(10, 8, 37, 6, 39, 34), Line(39, 34, 11, 36, 10, 8) };
        static readonly Vector2[] Yes = Line(4, 22, 16, 34, 40, 5);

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

        static void Mark(Painter2D p, float part)
        {
            foreach (var half in Box) Rough(p, half, 2.6f, Ui.Alpha(Ink, 0.78f));
            if (part > 0f) Rough(p, Drawn(Yes, part), 6f, Blood);
        }

        static void Ring(Painter2D p, Rect r)
        {
            // Two halves: one closed band would fill its own hole.
            var all = Circle(r.center.x, r.center.y, r.width / 2f - 1.5f);
            Rough(p, new ArraySegment<Vector2>(all, 0, 21), 3f, Ink);
            Rough(p, new ArraySegment<Vector2>(all, 20, 21), 3f, Ink);
        }

        static void Rule(Painter2D p)
        {
            var line = new List<Vector2>();
            for (var x = 0f; x <= 464f; x += 8f) line.Add(new Vector2(x, 7f + 1.6f * Mathf.Sin(x * 0.021f) + 0.9f * Mathf.Sin(x * 0.067f + 1f)));
            Rough(p, line, 2.6f, Ui.Alpha(Ink, 0.88f));
        }

        static void Dots(Painter2D p)
        {
            p.strokeColor = Ui.Alpha(Ink, 0.45f);
            p.lineWidth = 1.5f;
            p.BeginPath();
            for (var x = 0f; x < 464f; x += 5f)
            {
                p.MoveTo(new Vector2(x, 1f));
                p.LineTo(new Vector2(x + 2f, 1f));
            }
            p.Stroke();
        }
    }
}
