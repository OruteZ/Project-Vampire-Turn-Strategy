using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using static VampireSpawn.Game.Screens.ToolkitKit;

namespace VampireSpawn.Game.Screens
{
    // battle-hud.md 5 (#207): how a stage ends. Everything hangs on Pose(t), seconds since the result, so the skip is only a late pose;
    // the embers alone run on their own clock and never stop. Places are screen px at 1920x1080 (.over-stage in Battle.uss).
    public sealed class StageEnding
    {
        const float PaperAt = 0.35f, Unroll = 0.9f, Slide = 0.55f, BurnAt = 0.4f, Burning = 1.1f, End = 1.9f;

        public bool Playing { get; private set; } = true;
        public readonly VisualElement Layer;

        readonly List<(float At, float Dur, Action<float> Set)> tracks = new List<(float, float, Action<float>)>();
        readonly List<(float At, Action Play)> sounds = new List<(float, Action)>();
        readonly List<VisualElement> live = new List<VisualElement>();
        readonly VisualElement veil, embers;
        readonly Texture2D torn, mask;
        readonly bool won;
        Vector2[] edge;
        float t, last, heldUntil, rollY = 12f, unrolled;

        public StageEnding(VisualElement veil, ArtCatalog art, Action<VisualElement, string, long> tip, OverInfo o, bool first, Stage next)
        {
            this.veil = veil;
            won = o.Won;
            last = Time.unscaledTime;
            Layer = E(veil, "over-stage");
            Canvas(Layer, Dim);
            var sheet = E(Layer, won ? "over-sheet" : "over-sheet lose");
            if (won)
            {
                Canvas(sheet, RollBehind);
                var clip = E(sheet, "rp-clip");
                var page = E(clip, "report hand win", true);
                E(page, "rp-paper bleed").style.backgroundImage = new StyleBackground(Load("rod"));
                new ReportPaper(this, page, art, tip, o, first, next);
                Canvas(sheet, RollInFront);
                At(PaperAt, () => Sound.Play(x => x.reportUnroll));
                Track(PaperAt, Unroll, k =>
                {
                    unrolled = k;
                    rollY = Mathf.Lerp(12f, 886f, k < 0.5f ? 2f * k * k : 1f - 2f * (1f - k) * (1f - k));
                    clip.style.height = t < 0.1f || k >= 1f ? 1040f : rollY + 80f;
                });
            }
            else
            {
                torn = Load("torn");
                mask = Load("torn-mask");
                var page = E(sheet, "report hand lose", true);
                Canvas(page, Glow);
                Canvas(page, BurntPaper);
                embers = Canvas(page, Embers);
                Canvas(page, Fire);
                new ReportPaper(this, page, art, tip, o, first, next);
                Canvas(sheet, RollInFront);
                At(BurnAt, () => Sound.Play(x => x.reportBurn));
                Track(PaperAt, Slide, k =>
                {
                    k = 1f - Mathf.Pow(1f - k, 3f);
                    sheet.style.translate = new Translate(0f, 1000f * (1f - k));
                    sheet.style.rotate = new Rotate(Mathf.Lerp(1.2f, -0.8f, k));
                });
            }
            // Drawn from the start, only see-through: the first draw of the page builds its glyphs, and that must not land on the moment it appears.
            Track(won ? 0.1f : PaperAt, won ? 0.1f : 0.001f, k => sheet.style.opacity = k);

            veil.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            Pose(0f);
            veil.schedule.Execute(Tick).Every(1);
        }

        // 5-8 3: the seal lies where the next screen has its own corner button, so the presses of a hurried skip must not run on into it.
        public bool Held => Time.unscaledTime < heldUntil;
        void Hold() => heldUntil = Time.unscaledTime + 0.4f;

        // Posed at once: the first frame is drawn before the first Tick, and a track added after the constructor would show its end there.
        public void Track(float at, float dur, Action<float> set)
        {
            tracks.Add((at, dur, set));
            set(0f);
        }

        public void At(float at, Action play) => sounds.Add((at, play));

        public void Skip()
        {
            Playing = false;
            Hold();
            Pose(End);
        }

        void Pose(float at)
        {
            t = at;
            foreach (var x in tracks) x.Set(Mathf.Clamp01((t - x.At) / x.Dur));
            if (!won) edge = Edge(Mathf.Clamp01((t - BurnAt) / Burning));
            foreach (var e in live) e.MarkDirtyRepaint();
        }

        void Tick()
        {
            var now = Time.unscaledTime;
            var step = Mathf.Min(now - last, 0.05f);
            last = now;
            if (veil.parent == null || veil.parent.resolvedStyle.display == DisplayStyle.None) { Hold(); return; }
            if (!Playing) { embers?.MarkDirtyRepaint(); return; }
            var heard = t;
            Pose(Mathf.Min(t + step, End));
            foreach (var s in sounds) if (s.At > heard && s.At <= t) s.Play();
            Playing = t < End;
        }

        // The layer undoes the HUD zoom, so the same px mean the same size at every HUD size.
        void Fit()
        {
            var z = veil.layout.width / PanelSize().x;
            if (z > 0f) Layer.style.scale = new Scale(Vector3.one * z);
        }

        static Texture2D Load(string picture) => Resources.Load<Texture2D>("Ending/" + picture);

        VisualElement Canvas(VisualElement parent, Action<MeshGenerationContext> draw)
        {
            var e = E(parent, "fill");
            e.generateVisualContent += draw;
            live.Add(e);
            return e;
        }

        // ---------- faces ----------

        static readonly Color Night = Ui.Rgb(0x0b0c12);

        // Picked as a picture mixes them, but the UI mixes light: a dark layer needs more alpha, a glow a darker colour (less alpha would show rings, ui.md).
        static float Dark(float a) => 1f - Mathf.Pow(1f - a, 2.2f);
        static Color Lit(float r, float g, float b, float a) => new Color(Lit(r, 0.08f, a), Lit(g, 0.09f, a), Lit(b, 0.12f, a), a);
        static float Lit(float c, float under, float a)
        {
            a = Mathf.Max(a, 0.01f);
            return Mathf.LinearToGammaSpace((Mathf.GammaToLinearSpace(Mathf.Lerp(under, c, a)) - Mathf.GammaToLinearSpace(under) * (1f - a)) / a);
        }

        // Low-poly faces with a colour per corner, which Painter2D has no way to fill. One instance is filled and drawn over and over: this runs every frame.
        readonly Faces faces = new Faces();

        sealed class Faces
        {
            readonly List<Vertex> corners = new List<Vertex>();
            readonly List<ushort> order = new List<ushort>();

            // Left x0 from y a0 down to b0, right x1 from a1 down to b1. The texture place is the paper picture's (-190, -70, 1020x1040).
            public void Quad(float x0, float a0, float b0, float x1, float a1, float b1, Color topLeft, Color bottomLeft, Color topRight, Color bottomRight)
            {
                var n = corners.Count;
                Corner(x0, a0, topLeft);
                Corner(x1, a1, topRight);
                Corner(x1, b1, bottomRight);
                Corner(x0, b0, bottomLeft);
                order.Add((ushort)n);
                order.Add((ushort)(n + 1));
                order.Add((ushort)(n + 2));
                order.Add((ushort)(n + 2));
                order.Add((ushort)(n + 3));
                order.Add((ushort)n);
            }

            public void Quad(float x0, float a0, float b0, float x1, float a1, float b1, Color left, Color right) => Quad(x0, a0, b0, x1, a1, b1, left, left, right, right);

            // A soft dark patch: full strength inside, gone `soft` px outside.
            public void Shadow(float x0, float x1, float y0, float y1, float soft, Color color)
            {
                var none = Ui.Alpha(color, 0f);
                Quad(x0, y0 - soft, y0, x1, y0 - soft, y0, none, color, none, color);
                Quad(x0, y0, y1, x1, y0, y1, color, color);
                Quad(x0, y1, y1 + soft, x1, y1, y1 + soft, color, none, color, none);
                Quad(x0 - soft, y0, y1, x0, y0, y1, none, color);
                Quad(x1, y0, y1, x1 + soft, y0, y1, color, none);
            }

            void Corner(float x, float y, Color color) => corners.Add(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = color, uv = new Vector2((x + 190f) / 1020f, 1f - (y + 70f) / 1040f) });

            public void Draw(MeshGenerationContext c, Texture texture = null)
            {
                var mesh = c.Allocate(corners.Count, order.Count, texture);
                foreach (var v in corners) mesh.SetNextVertex(v);
                foreach (var i in order) mesh.SetNextIndex(i);
                corners.Clear();
                order.Clear();
            }
        }

        // ---------- the darkened battlefield (5-1 2) ----------

        // The two alphas look like 62% and 85% over a night battle once mixed in linear light. The far quads run past every screen shape.
        void Dim(MeshGenerationContext c)
        {
            var k = Mathf.Clamp01(t / 0.45f);
            k *= 2f - k;
            Color near = Ui.Alpha(Night, 0.77f * k), far = Ui.Alpha(Night, 0.945f * k);
            faces.Quad(-4000f, -4000f, 5000f, 640f, -4000f, 5000f, near, near);
            faces.Quad(640f, -4000f, 5000f, 1180f, -4000f, 5000f, near, far);
            faces.Quad(1180f, -4000f, 5000f, 6000f, -4000f, 5000f, far, far);
            faces.Draw(c);
        }

        // ---------- the rods (5-3) ----------

        // Half the rod of SM_Item_Parchment_04 as measured, cut short: x from the middle, radius.
        static readonly Vector2[] Handle = { new Vector2(322f, 20f), new Vector2(330f, 20f), new Vector2(337f, 29f), new Vector2(352f, 33f), new Vector2(367f, 29f), new Vector2(374f, 18f) };
        static readonly Color Wood = new Color(0.39f, 0.31f, 0.23f), Sheet = new Color(1f, 0.875f, 0.66f);

        void RollBehind(MeshGenerationContext c)
        {
            if (unrolled < 1f) faces.Shadow(28f, 640f, rollY - RollR + 36f, rollY + RollR + 8f, 28f, new Color(0f, 0f, 0f, Dark(0.6f)));
            Rod(12f, 25f, 0f);
            if (unrolled >= 1f) Roll();
            faces.Draw(c);
        }

        void RollInFront(MeshGenerationContext c)
        {
            if (won && unrolled >= 1f) return;
            if (won) Roll(); else Rod(12f, 25f, 0f);
            faces.Draw(c);
        }

        float RollR => Mathf.Sqrt(Mathf.Lerp(59f * 59f, 25f * 25f, (rollY - 12f) / 874f));

        // Rolled true it would turn more than a face a frame and seem to spin backwards, hence 0.3 of it.
        void Roll() => Rod(rollY, RollR, (rollY - 12f) / RollR * 0.3f);

        void Rod(float y, float r, float turn)
        {
            // A defeat's left handle has snapped off.
            var from = won ? -1 : 1;
            // The shadow of the handles, down and right of them. It starts at the roll, not 6 px on, or it would fall on the paper.
            Color dark = Ui.Alpha(Night, Dark(0.55f)), none = Ui.Alpha(Night, 0f);
            for (var side = from; side <= 1; side += 2)
                for (var i = 0; i < Handle.Length; i++)
                {
                    Vector2 a = Handle[i], b = i + 1 < Handle.Length ? Handle[i + 1] : a + new Vector2(12f, 0f);
                    float x0 = 320f + side * a.x + (i > 0 ? 6f : 0f), x1 = 326f + side * b.x, r0 = a.y - 6f, r1 = b.y - 6f, mid = y + 10f;
                    var end = i + 1 < Handle.Length ? dark : none;
                    if (side < 0) (x0, x1, r0, r1) = (x1, x0, r1, r0);
                    Color cl = side < 0 ? end : dark, cr = side < 0 ? dark : end;
                    faces.Quad(x0, mid - r0 - 12f, mid - r0, x1, mid - r1 - 12f, mid - r1, none, cl, none, cr);
                    faces.Quad(x0, mid - r0, mid + r0, x1, mid - r1, mid + r1, cl, cr);
                    faces.Quad(x0, mid + r0, mid + r0 + 12f, x1, mid + r1, mid + r1 + 12f, cl, none, cr, none);
                }
            for (var side = from; side <= 1; side += 2)
                for (var i = 0; i + 1 < Handle.Length; i++)
                {
                    Vector2 a = Handle[i], b = Handle[i + 1];
                    if (side > 0) Prism(a.x, a.y, b.x, b.y, y, turn, Wood);
                    else Prism(-b.x, b.y, -a.x, a.y, y, turn, Wood);
                }
            for (var i = 0; i < 4; i++) Prism(-322f + 161f * i, r, -161f + 161f * i, r, y, turn, Sheet);
        }

        // The faces of a six-sided rod that look up, from the top down, each with a faded px over the one above: UI Toolkit does not smooth mesh edges.
        void Prism(float x0, float r0, float x1, float r1, float y, float turn, Color color)
        {
            const float Side = Mathf.PI / 3f;
            x0 += 320f;
            x1 += 320f;
            float bottom = 0f;
            Color l = default, r = default;
            for (var p = Mathf.Repeat(turn, Side) - Side; p < Mathf.PI; p += Side)
            {
                var m = p + Side / 2f;
                if (Mathf.Sin(m) <= 0.01f) continue;
                var top = -Mathf.Cos(p);
                bottom = -Mathf.Cos(p + Side);
                l = Hue(color, m, x0, y);
                r = Hue(color, m, x1, y);
                faces.Quad(x0, y + top * r0, y + bottom * r0, x1, y + top * r1, y + bottom * r1, l, r);
                faces.Quad(x0, y + top * r0 - 1f, y + top * r0, x1, y + top * r1 - 1f, y + top * r1, Ui.Alpha(l, 0f), l, Ui.Alpha(r, 0f), r);
            }
            faces.Quad(x0, y + bottom * r0, y + bottom * r0 + 1f, x1, y + bottom * r1, y + bottom * r1 + 1f, l, Ui.Alpha(l, 0f), r, Ui.Alpha(r, 0f));
        }

        // The light on a face that leans m around the rod; the same sum as light() in tools/ui/ending/make.py, or rod and paper would not match.
        static Color Hue(Color c, float m, float x, float y)
        {
            float dx = -166f - x, dy = y - 26f, far = Mathf.Sqrt(dx * dx + 330f * 330f + dy * dy), up = Mathf.Sin(m), top = Mathf.Cos(m);
            var warm = Mathf.Max(0f, (up * 330f + top * dy) / far) * Mathf.Clamp(1.5f - far / 1500f, 0.35f, 1.2f) * 0.335f;
            var moon = Mathf.Max(0f, up * 0.665f + top * 0.557f);
            return new Color(Mathf.Clamp01(c.r * (0.44f + warm * 0.78f + moon * 0.24f)), Mathf.Clamp01(c.g * (0.43f + warm * 0.60f + moon * 0.28f)), Mathf.Clamp01(c.b * (0.46f + warm * 0.40f + moon * 0.36f)));
        }

        // ---------- fire (5-5 1) ----------

        const int Teeth = 30;

        // Fixed scatter (no randomness, overview.md); in double, since float loses the very digits it lives on.
        static float Rnd(int i, int s)
        {
            var v = Math.Sin(i * 127.1 + s * 311.7) * 43758.5453;
            return (float)(v - Math.Floor(v));
        }

        static float Tooth(int i)
        {
            var a = (25f * i - 560f) / 60f;
            return 386f + (Rnd(i, 1) - 0.5f) * 46f + 34f * Mathf.Exp(-a * a);
        }

        // Where the paper ends once a part b of the fire has passed; it starts on the left.
        static Vector2[] Edge(float b)
        {
            var e = new Vector2[Teeth];
            for (var i = 0; i < Teeth; i++)
            {
                var x = -40f + 25f * i;
                var k = Mathf.Clamp01(b * 1.47f - ((x + 40f) / 725f * 0.35f + Rnd(i, 2) * 0.12f));
                e[i] = new Vector2(x, b <= 0f ? 970f : Mathf.Lerp(872f, Tooth(i), k * k * (3f - 2f * k)) + (1f - k) * k * 280f * (Rnd(i, 3) - 0.5f));
            }
            return e;
        }

        // What the scorch leaves of the paper's colour, from the fire outwards.
        static readonly (float Width, Color Tint)[] Scorch = { (15f, new Color(0.121f, 0.097f, 0.104f)), (31f, new Color(0.487f, 0.371f, 0.309f)), (50f, new Color(0.844f, 0.764f, 0.694f)) };

        void BurntPaper(MeshGenerationContext c)
        {
            var on = Mathf.Clamp01((t - BurnAt) / Burning * 6f);
            var lines = new float[Teeth, 4];
            for (var i = 0; i < Teeth; i++)
            {
                lines[i, 0] = edge[i].y;
                for (var n = 0; n < 3; n++) lines[i, n + 1] = Mathf.Min(lines[i, n], edge[i].y - Scorch[n].Width * on * (0.55f + 0.9f * Rnd(i, (int)Scorch[n].Width)));
            }
            for (var i = -1; i < Teeth; i++)
            {
                int l = Mathf.Max(i, 0), r = Mathf.Min(i + 1, Teeth - 1);
                float x0 = i < 0 ? -190f : edge[l].x, x1 = i + 1 == Teeth ? 830f : edge[r].x;
                for (var n = 0; n < 4; n++)
                {
                    var tint = n < 3 ? Scorch[n].Tint : Color.white;
                    faces.Quad(x0, n < 3 ? lines[l, n + 1] : -70f, lines[l, n], x1, n < 3 ? lines[r, n + 1] : -70f, lines[r, n], tint, tint);
                }
            }
            faces.Draw(c, torn);
        }

        // The glowing rim. The mask is the paper's own outline: the edge runs on past the tears, where there is nothing left to glow.
        void Embers(MeshGenerationContext c)
        {
            var heat = Heat(t - BurnAt);
            if (heat <= 0f) return;
            for (var i = 0; i + 1 < Teeth; i++)
            {
                Vector2 a = edge[i], b = edge[i + 1];
                float la = Lean(i), lb = Lean(i + 1), wa = Wide(i) * la, wb = Wide(i + 1) * lb;
                Color ca = Tint(i), cb = Tint(i + 1), na = Ui.Alpha(ca, 0f), nb = Ui.Alpha(cb, 0f);
                faces.Quad(a.x, a.y - wa - la, a.y - wa, b.x, b.y - wb - lb, b.y - wb, na, ca, nb, cb);
                faces.Quad(a.x, a.y - wa, a.y, b.x, b.y - wb, b.y, ca, cb);
                faces.Quad(a.x, a.y, a.y + la, b.x, b.y, b.y + lb, ca, na, cb, nb);
            }
            faces.Draw(c, mask);

            float Glow(int i) { var s = Mathf.Sin(Time.unscaledTime * (2f + Rnd(i, 4) * 3f) + i * 1.7f); return heat * (0.45f + 0.55f * s * s); }
            float Wide(int i) => 1.5f + 2.5f * Glow(i);
            Color Tint(int i) => Lit(1f, (90f + 60f * Glow(i)) / 255f, 0.12f, Glow(i));
            // Widths are across the edge but quads grow straight up, so a steep edge needs taller ones.
            float Lean(int i) => Mathf.Min(3f, (edge[Mathf.Min(i + 1, Teeth - 1)] - edge[Mathf.Max(i - 1, 0)]).magnitude / (i == 0 || i == Teeth - 1 ? 25f : 50f));
        }

        // The firelight behind the paper.
        void Glow(MeshGenerationContext c)
        {
            var s = t - BurnAt;
            if (s <= 0f) return;
            var strength = 0.34f * Mathf.Max(Blaze(s), Heat(s) * 0.16f);
            const int Rings = 5, Sides = 28;
            var mesh = c.Allocate(Rings * Sides + 1, (Rings * 2 - 1) * Sides * 3);
            var centre = new Vector2(320f, edge[14].y);
            Vertex At(Vector2 p, float k) => new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = Lit(1f, Mathf.Lerp(0.35f, 0.47f, k), 0.12f, strength * k) };
            mesh.SetNextVertex(At(centre, 1f));
            for (var r = 1; r <= Rings; r++)
                for (var i = 0; i < Sides; i++) mesh.SetNextVertex(At(centre + 430f * r / Rings * new Vector2(Mathf.Cos(i * Mathf.PI * 2f / Sides), Mathf.Sin(i * Mathf.PI * 2f / Sides)), 1f - r / (float)Rings));
            for (var i = 0; i < Sides; i++)
            {
                int j = (i + 1) % Sides;
                mesh.SetNextIndex(0);
                mesh.SetNextIndex((ushort)(1 + i));
                mesh.SetNextIndex((ushort)(1 + j));
                for (var r = 1; r < Rings; r++)
                {
                    int a = 1 + (r - 1) * Sides, b = a + Sides;
                    foreach (var n in new[] { a + i, b + i, b + j, b + j, a + j, a + i }) mesh.SetNextIndex((ushort)n);
                }
            }
        }

        static float Blaze(float s) => Mathf.Clamp01(s / Burning * 6f) * Mathf.Clamp01((1f - s / Burning) * 3.5f);
        static float Heat(float s) => Mathf.Clamp01(s / Burning * 6f) * Mathf.Lerp(1f, 0.5f, Mathf.Clamp01((s - Burning) / 0.4f));

        static readonly (float Size, Color Color)[] Tongue = { (1f, Ui.Rgb(0xf0661a)), (0.72f, Ui.Rgb(0xffa42e)), (0.42f, Ui.Rgb(0xffe7a0)) };

        void Fire(MeshGenerationContext c)
        {
            var s = t - BurnAt;
            if (s <= 0f) return;
            var p = c.painter2D;
            var now = Time.unscaledTime;
            var blaze = Blaze(s);
            for (var i = 3; i < 27 && blaze > 0f; i++)
            {
                if (mask.GetPixelBilinear((edge[i].x + 190f) / 1020f, 1f - (edge[i].y + 66f) / 1040f).a < 0.5f) continue; // a tear: nothing to burn
                float h = (24f + Rnd(i, 5) * 36f) * blaze * (0.65f + 0.35f * Mathf.Sin(now * 17f + i * 2.3f)), w = (9f + Rnd(i, 6) * 8f) * Mathf.Min(1f, blaze * 1.4f), lean = Mathf.Sin(now * 9f + i) * 9f;
                foreach (var (k, color) in Tongue)
                    Shape(p, color, edge[i], new Vector2(-w * k * 0.5f, 3f), new Vector2(-w * k, -h * k * 0.32f), new Vector2(lean * k, -h * k), new Vector2(w * k, -h * k * 0.38f), new Vector2(w * k * 0.5f, 3f));
            }
            // Sparks and ash, all gone by the end, where nothing moves them any more.
            for (var i = 0; i < 12; i++)
            {
                var u = (s - Rnd(i, 7) * 1.15f * Burning) / (0.7f + Rnd(i, 8) * 0.6f);
                if (u <= 0f || u >= 1f) continue;
                var j = 2 + i * 7 % 26;
                var at = new Vector2(edge[j].x + Mathf.Sin(u * 5f + i) * 18f + 30f * u, Mathf.Lerp(872f, Tooth(j), Mathf.Clamp01(Rnd(i, 7) * 1.2f)) - 190f * u);
                var size = (3f + Rnd(i, 9) * 4f) * (1f - u * 0.5f);
                Shape(p, Ui.Alpha(i % 3 == 0 ? Ui.Rgb(0x1c1512) : Ui.Rgb(0xff9a3c), (1f - u) * Mathf.Clamp01((End - t) / 0.3f)), at, new Vector2(0f, -size), new Vector2(size * 0.7f, 0f), new Vector2(0f, size), new Vector2(-size * 0.7f, 0f));
            }
        }

        static void Shape(Painter2D p, Color color, Vector2 at, params Vector2[] points)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(at + points[0]);
            for (var i = 1; i < points.Length; i++) p.LineTo(at + points[i]);
            p.ClosePath();
            p.Fill();
        }
    }
}
