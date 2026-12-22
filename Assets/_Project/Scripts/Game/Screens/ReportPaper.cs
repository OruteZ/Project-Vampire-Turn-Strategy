using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using static VampireSpawn.Game.Screens.ToolkitKit;

namespace VampireSpawn.Game.Screens
{
    // battle-hud.md 5-2..5-5 (#207): the expedition report on parchment. Everything hangs on Pose(t), seconds since the result, so the skip is only a late pose.
    // Places are in Battle.uss (.report, .rp-*); font sizes are here because the language scales them (localization.md 19).
    public sealed class ReportPaper
    {
        public static readonly Color Ink = Ui.Rgb(0x2e231b), Faint = Ui.Rgb(0x5b4836), Blood = Ui.Rgb(0x8e1f2c), Gold = Ui.Rgb(0x7d5212);

        const float WipeW = 480f, RowsAt = 2.2f, RowGap = 0.45f;
        public const float ActsAt = RowsAt + 3 * RowGap + 0.3f;

        readonly List<(float At, float Dur, Action<float> Set)> tracks = new List<(float, float, Action<float>)>();
        readonly List<(float At, Action Play)> sounds = new List<(float, Action)>();
        readonly ArtCatalog art;
        readonly float scale;
        float end, heard;

        readonly Action<VisualElement, string, long> tip;
        readonly VisualElement root;

        // next: the stage this win opened, or null.
        public ReportPaper(VisualElement stage, ArtCatalog art, Action<VisualElement, string, long> tip, OverInfo o, Stage next)
        {
            this.art = art;
            this.tip = tip;
            scale = float.TryParse(Loc.T("font.handScale"), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent) ? percent / 100f : 1f;
            root = E(stage, "report hand " + (o.Won ? "win" : "lose"), true);

            Head(o);
            var ok = o.Won && o.BonusOk;
            Row(0, Kit.Icon.Boss, Blood, "battle.objective", Loc.Text(o.Stage.Objective), o.Won);
            Row(1, Kit.Icon.Star, Ink, "battle.bonus", Loc.Text(o.Stage.Bonus.Text), ok);
            Row(2, Kit.Icon.Skulls, Ink, "skeleton.name", o.Kills, Ink);
            var executed = o.Stats.Executed;
            Row(3, Kit.Icon.Dead, executed > 0 ? Blood : Ink, "over.execs", executed, executed > 0 ? Blood : Faint);

            if (o.Won && o.Camp)
            {
                tip(Pay(o.Result.ClearGold + o.Result.BonusGold), Loc.T(o.Result.FirstClear ? "over.firstClear" : "over.replayClear") + "\n"
                    + Loc.T("over.bonus", Loc.Text(o.Stage.Bonus.Text)) + " · " + Loc.T(ok ? "over.done" : "over.failed"), 300);
                if (next != null) Opened(next);
            }
            if (o.Won) Signature();
            E(root, "rp-wear");
            var seal = Seal(o.Won ? 4.95f : 4.05f);

            var drop = 0f;
            Track(1.25f, 0.4f, k =>
            {
                k = 1f - Mathf.Pow(1f - k, 3f);
                drop = 80f * (1f - k);
                root.style.opacity = k;
                root.style.rotate = new Rotate(Mathf.Lerp(-4f, -0.8f, k));
            });
            Track(seal, 0.28f, k =>
            {
                var hit = (1f - k) * Mathf.Sin(k * Mathf.PI * 4f);
                root.style.translate = new Translate(-9f * hit, drop + 5f * hit);
            });
        }

        public void Track(float at, float dur, Action<float> set)
        {
            tracks.Add((at, dur, set));
            end = Mathf.Max(end, at + dur);
        }

        // Draws the moment t and plays what t has just passed; false once nothing moves any more.
        public bool Play(float t)
        {
            Pose(t);
            foreach (var s in sounds) if (s.At > heard && s.At <= t) s.Play();
            heard = t;
            return t < end;
        }

        public void Finish() => Pose(end);

        void Pose(float t)
        {
            foreach (var x in tracks) x.Set(Mathf.Clamp01((t - x.At) / x.Dur));
        }

        // ---------- pieces ----------

        // Text is written from the left: a clip box that widens over content that never moves.
        VisualElement Wipe(VisualElement parent, string classes, float at, float dur)
        {
            var clip = E(parent, "rp-wipe " + classes);
            Track(at, dur, k => clip.style.width = WipeW * k);
            return clip;
        }

        Label Write(VisualElement parent, string text, string classes, float size, Color color, bool number = false)
        {
            var l = L(parent, text, "rp-text " + classes, color);
            l.style.fontSize = number ? size : size * scale;
            return l;
        }

        static void Fade(VisualElement e, float k) => e.style.opacity = k;

        void Head(OverInfo o)
        {
            var name = Wipe(root, "rp-name", 1.65f, 0.3f);
            var number = o.Camp ? Array.IndexOf(Campaign.Stages, o.Stage) + 1 : 0;
            if (number > 0)
            {
                var ring = E(name, "rp-ring");
                ring.generateVisualContent += c => Ring(c.painter2D, c.visualElement.contentRect);
                Write(ring, number.ToString(), "fill rp-mid", 35f, Ink, true);
            }
            Write(name, Loc.Text(o.Stage.Title), number > 0 ? "rp-title" : "rp-title alone", 58f, Ink);
            Write(Wipe(root, "rp-line", 1.8f, 0.35f), Loc.Text(o.Line), "rp-line-text", 34f, Faint);
            E(Wipe(root, "rp-rule", 1.95f, 0.3f), "rp-rule-ink").generateVisualContent += c => Rule(c.painter2D);
        }

        VisualElement RowBox(int i, string icon, Color iconColor, string name, string text)
        {
            var row = E(root, "rp-row r" + i);
            var at = RowsAt + RowGap * i;
            var ink = Wipe(row, "", at, 0.3f);
            E(ink, "rp-dots").generateVisualContent += c => Dots(c.painter2D);
            Pic(ink, art, icon, iconColor, "icon rp-icon");
            if (text == null) Write(ink, Loc.T(name), "rp-solo", 35f, Ink);
            else
            {
                Write(ink, Loc.T(name), "rp-label", 27f, Faint);
                Write(ink, text, "rp-what", 35f, Ink);
            }
            sounds.Add((at, () => Sound.Play(x => x.playerTurn)));
            return row;
        }

        void Row(int i, string icon, Color iconColor, string name, string text, bool done)
        {
            var mark = E(RowBox(i, icon, iconColor, name, text ?? ""), "rp-mark");
            var drawn = 0f;
            mark.generateVisualContent += c => Mark(c.painter2D, done, drawn);
            Track(RowsAt + RowGap * i + 0.22f, 0.18f, k => { drawn = k * k; mark.MarkDirtyRepaint(); });
        }

        void Row(int i, string icon, Color iconColor, string name, int count, Color color)
        {
            var value = Write(RowBox(i, icon, iconColor, name, null), count.ToString(), "rp-value", 54f, color, true);
            Track(RowsAt + RowGap * i + 0.2f, 0.15f, k => { Fade(value, k); Pop(value, 1.4f, k); });
        }

        static void Pop(VisualElement e, float from, float k) => e.style.scale = new Scale(Vector3.one * Mathf.Lerp(from, 1f, k));

        VisualElement Pay(int total)
        {
            var row = E(E(root, "rp-centre rp-reward"), "row", true);
            Write(row, Loc.T("camp.reward"), "", 38f, Faint);
            Pic(row, art, Kit.Icon.Gold, Gold, "icon rp-coin");
            var gold = Write(row, "0", "rp-gold", 72f, Gold, true);
            // Held at the final width, or the centred row creeps while the number grows (the widest digit is 0.44 em).
            gold.style.minWidth = total.ToString().Length * 32f;
            const float Dur = ActsAt - RowsAt;
            Track(RowsAt, 0.2f, k => Fade(row, k));
            Track(RowsAt, Dur, k => gold.text = Mathf.RoundToInt(total * (1f - Mathf.Pow(1f - k, 3f))).ToString());
            if (total == 0) return row;
            Track(ActsAt, 0.2f, k => Pop(gold, k > 0f ? 1.25f : 1f, k));
            sounds.Add((ActsAt, () => Sound.Play(x => x.purchase)));
            return row;
        }

        void Opened(Stage next)
        {
            var row = E(E(root, "rp-centre rp-unlock"), "row", true);
            Pic(row, art, Kit.Icon.Flag, Faint);
            Write(row, Loc.Text(next.Title), "", 29f, Faint);
            foreach (var u in Campaign.UnlocksAt(Array.IndexOf(Campaign.Stages, next))) tip(Pic(row, art, art.Icon(u), Faint, "icon new"), Loc.T("camp.new", GameData.Type(u).Name), 200);
            tip(row, Loc.T("over.nextOpen", next.Label, next.Title), 400);
            Track(3.95f, 0.25f, k => Fade(row, k));
        }

        void Signature()
        {
            var sign = E(root, "rp-sign");
            var drawn = new float[Strokes.Length];
            sign.generateVisualContent += c => { for (var i = 0; i < drawn.Length; i++) Nib(c.painter2D, Strokes[i], drawn[i], i < 3 ? 0.32f : 0.7f); };
            for (var i = 0; i < drawn.Length; i++)
            {
                var n = i;
                Track(4.05f + 0.12f * i, 0.3f, k => { drawn[n] = Mathf.SmoothStep(0f, 1f, k); sign.MarkDirtyRepaint(); });
            }
        }

        // Returns when the seal lands.
        float Seal(float at)
        {
            const float Fall = 0.14f;
            var seal = E(root, "rp-seal");
            Track(at, Fall, k => { Fade(seal, k); Pop(seal, 1.7f, k * k); });
            sounds.Add((at + Fall, () => Sound.Play(x => x.place)));
            return at + Fall;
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

        // battle-hud.md 5-4 1, in the order they are drawn.
        static readonly Vector2[][][] Strokes =
        {
            new[] { Line(50, 12, 50, 88), Line(20, 44, 80, 44) },
            new[] { Circle(50, 12, 7), Circle(20, 44, 7), Circle(80, 44, 7) },
            new[] { Line(50, 31, 63, 44, 50, 57, 37, 44, 50, 31), Line(27, 88, 73, 88), Line(33, 98, 67, 98), Line(40, 108, 60, 108) },
            new[] { Curve(106, 72, 112, 34, 138, 20, 138, 48, 138, 84, 106, 88, 120, 62, 132, 38, 160, 30, 160, 58, 160, 82, 172, 78, 180, 58, 186, 44, 198, 48, 196, 62,
                194, 80, 208, 76, 218, 58, 228, 42, 242, 50, 234, 66, 226, 84, 254, 76, 294, 34) },
            new[] { Curve(288, 54, 250, 90, 160, 104, 112, 98, 150, 84, 230, 84, 292, 74) },
        };

        static readonly Vector2[][] Yes = { Line(4, 22, 16, 34, 40, 5) }, No = { Line(8, 6, 36, 34), Line(36, 6, 8, 34) };

        // The first part (0..1 of the whole length) of a few lines drawn one after another.
        static IEnumerable<List<Vector2>> Drawn(Vector2[][] lines, float part)
        {
            var left = 0f;
            foreach (var l in lines) for (var i = 1; i < l.Length; i++) left += Vector2.Distance(l[i - 1], l[i]);
            left *= part;
            foreach (var l in lines)
            {
                if (left <= 0f) yield break;
                var p = new List<Vector2> { l[0] };
                for (var i = 1; i < l.Length && left > 0f; i++)
                {
                    var d = Vector2.Distance(l[i - 1], l[i]);
                    p.Add(d <= left ? l[i] : Vector2.Lerp(l[i - 1], l[i], left / d));
                    left -= d;
                }
                yield return p;
            }
        }

        // A broad nib held at 45 degrees: the same line seven times along the nib, so the width follows the direction.
        static void Nib(Painter2D p, Vector2[][] lines, float part, float spread)
        {
            p.strokeColor = Ink;
            p.lineWidth = 2.2f;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            foreach (var line in Drawn(lines, part))
                for (var n = -3; n <= 3; n++)
                {
                    var off = new Vector2(n * spread, -n * spread);
                    p.BeginPath();
                    p.MoveTo(line[0] + off);
                    for (var i = 1; i < line.Count; i++) p.LineTo(line[i] + off);
                    p.Stroke();
                }
        }

        // One brush line as a filled band whose edges wander by a fixed amount (no randomness, overview.md).
        static void Rough(Painter2D p, List<Vector2> line, float width, Color color)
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

        static void Mark(Painter2D p, bool done, float part)
        {
            foreach (var line in Drawn(done ? Yes : No, part)) Rough(p, line, done ? 6f : 5f, done ? Blood : Ui.Alpha(Ink, 0.92f));
        }

        static void Ring(Painter2D p, Rect r)
        {
            // Two halves: one closed band would fill its own hole.
            var all = Circle(r.center.x, r.center.y, r.width / 2f - 1.5f);
            Rough(p, new List<Vector2>(new ArraySegment<Vector2>(all, 0, 21)), 3f, Ink);
            Rough(p, new List<Vector2>(new ArraySegment<Vector2>(all, 20, 21)), 3f, Ink);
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
