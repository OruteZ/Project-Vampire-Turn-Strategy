using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using static VampireSpawn.Game.Screens.ToolkitKit;

namespace VampireSpawn.Game.Screens
{
    // battle-hud.md 5 (#207): how a stage ends. Everything hangs on Pose(t), seconds since the result, so the skip is only a late pose;
    // the candle and the embers alone run on their own clock and never stop. Places are screen px at 1920x1080 (.over-stage in Battle.uss).
    public sealed class StageEnding
    {
        const float Open = 1f, Grow = 0.55f, PaperAt = 1.45f, Unroll = 1f, Slide = 0.7f, BurnAt = 2.05f, Burning = 1f, BloodAt = 3f;

        public bool Playing { get; private set; } = true;
        public readonly VisualElement Layer;

        readonly List<(float At, float Dur, Action<float> Set)> tracks = new List<(float, float, Action<float>)>();
        readonly List<(float At, Action Play)> sounds = new List<(float, Action)>();
        readonly VisualElement veil, back, table, sheet, page;
        readonly List<VisualElement> live = new List<VisualElement>();
        readonly bool won;
        float end, t, last;

        public StageEnding(VisualElement veil, ArtCatalog art, Action<VisualElement, string, long> tip, OverInfo o, bool first, Stage next)
        {
            this.veil = veil;
            won = o.Won;
            last = Time.unscaledTime;
            Track(0f, 0.3f, k => veil.style.backgroundColor = Ui.Alpha(Ui.Ink, 0.7f * k));
            back = E(veil, "over-stage");
            table = E(veil, "fill");
            Layer = E(veil, "over-stage");
            var burst = E(won ? Layer : back, "fill");
            burst.generateVisualContent += c => { if (won) Sparks(c.painter2D, t - 0.12f); else Smoke(c.painter2D, t - 0.12f); };
            Track(0f, 1.8f, _ => burst.MarkDirtyRepaint());

            if (!won) Blood();
            sheet = E(Layer, "over-sheet");
            if (won) Canvas(sheet, RollBehind);
            var clip = won ? E(sheet, "rp-clip") : sheet;
            page = E(clip, "report hand " + (won ? "win" : "lose"), true);
            if (won) { Paper("rod-lo"); lit = Paper("rod-hi"); }
            else { torn = new[] { Load("torn-lo"), Load("torn-hi"), Load("torn-mask") }; Canvas(page, Glow); Canvas(page, BurntPaper); Canvas(page, Fire); }
            new ReportPaper(this, page, art, tip, o, first, next);
            if (won) Canvas(sheet, RollInFront);

            // Drawn from the start, only see-through: the first draw of the page builds its glyphs, and that must not land on the moment it appears.
            Track(PaperAt, 0.001f, k => sheet.style.opacity = k);
            if (won)
            {
                At(PaperAt, () => Sound.Play(x => x.reportUnroll));
                Track(PaperAt, Unroll, k =>
                {
                    unrolled = k;
                    rollY = Mathf.Lerp(1120f, 12f, k < 0.5f ? 2f * k * k : 1f - 2f * (1f - k) * (1f - k));
                    clip.style.height = k <= 0f ? 1020f : Mathf.Clamp(960f - rollY, 0f, 1020f) + (k >= 1f ? 90f : 0f);
                    Place();
                });
            }
            else
                Track(PaperAt, Slide, k =>
                {
                    k = 1f - Mathf.Pow(1f - k, 3f);
                    rise = 1120f * (1f - k);
                    tilt = Mathf.Lerp(3.5f, -0.8f, k);
                    Place();
                });

            var title = L(Layer, Loc.T(won ? "over.won" : "over.lost"), "over-title display", won ? Ui.Sun : Ui.Blood);
            var hit = 0f;
            Track(0f, 0.12f, k => { hit = k; title.style.scale = new Scale(Vector3.one * Mathf.Lerp(2.2f, 1f, k * k)); });
            Track(Open, 0.22f, k =>
            {
                title.style.opacity = hit * (1f - k);
                title.style.visibility = k < 1f ? Visibility.Visible : Visibility.Hidden;
            });
            Track(0.12f, 0.3f, k =>
            {
                var amp = k <= 0f || k >= 1f ? 0f : 14f * (1f - k);
                shake = new Vector2(amp * Mathf.Sin(k * 60f), amp * Mathf.Cos(k * 47f));
                title.style.translate = new Translate(shake.x, shake.y);
            });
            if (!won)
            {
                Knock(BloodAt, 0.25f, new Vector2(5f, -4f), 5f);
                At(BurnAt, () => Sound.Play(x => x.reportBurn));
                At(BloodAt, () => Sound.Play(x => x.reportBlood));
                Track(BloodAt, 1.7f, _ => { });
            }

            veil.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            veil.RegisterCallback<DetachFromPanelEvent>(_ => Release());
            Pose(0f);
            veil.schedule.Execute(Tick).Every(1);

            VisualElement Paper(string picture)
            {
                var e = E(page, "rp-paper");
                e.style.backgroundImage = new StyleBackground(Load(picture));
                return e;
            }
        }

        // When the buttons may come: they wait for the rows or the blood, not for the seal.
        public float ActsAt => won ? ReportPaper.RowsAt + 3f * ReportPaper.RowGap + 0.3f : BloodAt + 0.4f;

        public void Track(float at, float dur, Action<float> set)
        {
            tracks.Add((at, dur, set));
            end = Mathf.Max(end, at + dur);
        }

        public void At(float at, Action play) => sounds.Add((at, play));

        // The paper jolts and settles.
        public void Knock(float at, float dur, Vector2 far, float swings) => Track(at, dur, k => { knock = far * ((1f - k) * Mathf.Sin(k * Mathf.PI * swings)); Place(); });

        public void Skip()
        {
            Playing = false;
            Pose(end);
        }

        void Pose(float at)
        {
            t = at;
            foreach (var x in tracks) x.Set(Mathf.Clamp01((t - x.At) / x.Dur));
            Light();
        }

        void Tick()
        {
            var now = Time.unscaledTime;
            var step = Mathf.Min(now - last, 0.05f);
            last = now;
            if (veil.parent == null || veil.parent.resolvedStyle.display == DisplayStyle.None) return;
            if (!Playing) { Light(); return; }
            var heard = t;
            Pose(Mathf.Min(t + step, end));
            foreach (var s in sounds) if (s.At > heard && s.At <= t) s.Play();
            Playing = t < end;
        }

        // The layers undo the HUD zoom, so the same px mean the same size at every HUD size.
        void Fit()
        {
            var z = veil.layout.width / PanelSize().x;
            if (z > 0f) back.style.scale = Layer.style.scale = new Scale(Vector3.one * z);
        }

        static Texture2D Load(string picture) => Resources.Load<Texture2D>("Ending/" + picture);

        VisualElement Canvas(VisualElement parent, Action<MeshGenerationContext> draw)
        {
            var e = E(parent, "fill");
            e.generateVisualContent += draw;
            live.Add(e);
            return e;
        }

        // ---------- the sheet ----------

        float rise, tilt = -0.8f, rollY = 1120f, unrolled;
        Vector2 knock, shake;

        void Place()
        {
            sheet.style.translate = new Translate(knock.x, rise + knock.y);
            sheet.style.rotate = new Rotate(tilt);
        }

        // ---------- candle and table (5-1, 5-2) ----------

        VisualElement lit;
        RenderTexture hole;
        Material material;
        float candle = 1f, sway;

        // Slow breaths and now and then a dip as if it were going out; a defeat burns at half, and flinches as the blood lands.
        void Light()
        {
            var s = Time.unscaledTime;
            var n = Mathf.Sin(s * 2.1f) * 0.5f + Mathf.Sin(s * 5.3f + 1f) * 0.3f + Mathf.Sin(s * 11.7f + 2f) * 0.2f;
            var dip = Mathf.Max(0f, Mathf.Sin(s * 0.9f) * Mathf.Sin(s * 2.3f + 0.6f) - 0.72f) * 1.5f;
            sway = Mathf.Sin(s * 1.7f) * 0.5f + Mathf.Sin(s * 4.1f + 1f) * 0.35f + n * 0.2f;
            candle = 1f + n * 0.07f - dip * 0.6f;
            var since = t - BloodAt;
            if (!won && since > 0f && since < 0.7f) candle *= 1f - 0.6f * Mathf.Sin(Mathf.PI * Mathf.Sqrt(since / 0.7f));
            var tall = (won ? 1f : 0.66f) * (1f + (candle - 1f) * 1.4f);
            if (!won) candle *= 0.5f;

            DrawTable(tall);
            if (lit != null) lit.style.opacity = Lit;
            if (!won) edge = Edge(Mathf.Clamp01((t - BurnAt) / Burning));
            foreach (var e in live) e.MarkDirtyRepaint();
        }

        // How far the paper stands between its dim (-lo) and bright (-hi) picture.
        float Lit => Mathf.Clamp01((candle - 0.3f) / 0.85f);

        void DrawTable(float tall)
        {
            var wipe = Mathf.Clamp01((t - 0.06f) / 0.18f);
            table.style.visibility = wipe > 0f ? Visibility.Visible : Visibility.Hidden;
            if (Screen.width <= 0 || Screen.height <= 0) return;
            if (material == null)
            {
                material = new Material(Resources.Load<Shader>("Shaders/EndingTable"));
                material.SetTexture("_Moon", Load("table-moon"));
                material.SetTexture("_Candle", Load("table-candle"));
            }
            if (hole == null || hole.width != Screen.width || hole.height != Screen.height)
            {
                if (hole != null) UnityEngine.Object.Destroy(hole);
                hole = new RenderTexture(Screen.width, Screen.height, 0) { name = "Ending table" };
                table.style.backgroundImage = Background.FromRenderTexture(hole);
            }
            var k = Mathf.Clamp01((t - Open) / Grow);
            k = k * k * (1.6f - 0.6f * k);
            var size = PanelSize();
            var cover = Mathf.Max(size.x / 1920f, size.y / 1080f);
            material.SetVector("_Panel", size);
            material.SetVector("_Window", new Vector4(Mathf.Lerp(800f, 1600f * cover, k), Mathf.Lerp(104f, 690f * cover, k), shake.x, shake.y));
            material.SetVector("_Open", new Vector4(1f - (1f - wipe) * (1f - wipe), k));
            material.SetVector("_Flame", new Vector4(candle, sway, tall));
            var was = RenderTexture.active;
            Graphics.Blit(null, hole, material);
            RenderTexture.active = was;
        }

        void Release()
        {
            if (hole != null) UnityEngine.Object.Destroy(hole);
            if (material != null) UnityEngine.Object.Destroy(material);
        }

        // ---------- faces ----------

        // Alphas are picked for how they look, but the UI mixes in linear light: a dark layer needs more, a glow less.
        static float Dark(float a) => 1f - Mathf.Pow(1f - a, 2.2f);
        static float Bright(float a) => Mathf.Pow(a, 2.2f);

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

        // ---------- the rolling rods (5-3 1) ----------

        // Half the rod of SM_Item_Parchment_04 as measured: x from the middle, radius.
        static readonly Vector2[] Handle = { new Vector2(322f, 20f), new Vector2(333f, 20f), new Vector2(340f, 29f), new Vector2(355f, 33f), new Vector2(370f, 29f), new Vector2(377f, 18f), new Vector2(473f, 22f), new Vector2(510f, 14f) };
        static readonly Color Wood = new Color(0.39f, 0.31f, 0.23f), Sheet = new Color(1f, 0.875f, 0.66f), Night = Ui.Rgb(0x080914);

        float RollR => Mathf.Sqrt(Mathf.Lerp(59f * 59f, 25f * 25f, Mathf.Clamp01((1000f - rollY) / 988f)));

        void RollBehind(MeshGenerationContext c)
        {
            if (unrolled <= 0f) return;
            var f = faces;
            if (unrolled < 0.96f) f.Shadow(28f, 640f, rollY + 30f - RollR, rollY + RollR + 2f, 28f, new Color(0f, 0f, 0f, Dark(0.6f)));
            // The lower rod comes up stuck to the roll and stays where the paper ends.
            Rod(f, Mathf.Max(886f, rollY + RollR + 30f), 25f, 0f);
            f.Draw(c);
        }

        void RollInFront(MeshGenerationContext c)
        {
            if (unrolled <= 0f) return;
            var f = faces;
            var shade = 0.62f * (1f - Mathf.Clamp01((unrolled - 0.9f) / 0.1f));
            var y = rollY + RollR - 6f;
            for (var i = 0; i < 4 && shade > 0f; i++)
            {
                Color At(int n) => new Color(0.149f, 0.078f, 0.031f, Dark(shade * (1f - n / 4f)));
                float a = y + 14.5f * i, b = a + 14.5f;
                Color dark = At(i), next = At(i + 1), none = At(4);
                f.Quad(4f, a, b, 636f, a, b, dark, next, dark, next);
                f.Quad(-8f, a, b, 4f, a, b, none, none, dark, next);
                f.Quad(636f, a, b, 648f, a, b, dark, next, none, none);
            }
            // Rolled true it would turn more than a face a frame and seem to spin backwards, hence 0.3 of it.
            Rod(f, rollY, RollR, (rollY - 12f) / RollR * 0.3f);
            f.Draw(c);
        }

        void Rod(Faces f, float y, float r, float turn)
        {
            // The shadow of the handles, down and right of them. It starts at the roll, not 6 px on, or it would fall on the paper.
            Color dark = Ui.Alpha(Night, Dark(0.55f)), none = Ui.Alpha(Night, 0f);
            for (var side = -1; side <= 1; side += 2)
                for (var i = 0; i < Handle.Length; i++)
                {
                    Vector2 a = Handle[i], b = i + 1 < Handle.Length ? Handle[i + 1] : a + new Vector2(12f, 0f);
                    float x0 = 320f + side * a.x + (i > 0 ? 6f : 0f), x1 = 326f + side * b.x, r0 = a.y - 6f, r1 = b.y - 6f, mid = y + 10f;
                    var end = i + 1 < Handle.Length ? dark : none;
                    if (side < 0) (x0, x1, r0, r1) = (x1, x0, r1, r0);
                    Color cl = side < 0 ? end : dark, cr = side < 0 ? dark : end;
                    f.Quad(x0, mid - r0 - 12f, mid - r0, x1, mid - r1 - 12f, mid - r1, none, cl, none, cr);
                    f.Quad(x0, mid - r0, mid + r0, x1, mid - r1, mid + r1, cl, cr);
                    f.Quad(x0, mid + r0, mid + r0 + 12f, x1, mid + r1, mid + r1 + 12f, cl, none, cr, none);
                }
            for (var side = -1; side <= 1; side += 2)
                for (var i = 0; i + 1 < Handle.Length; i++)
                {
                    Vector2 a = Handle[i], b = Handle[i + 1];
                    if (side > 0) Prism(f, a.x, a.y, b.x, b.y, y, turn, Wood);
                    else Prism(f, -b.x, b.y, -a.x, a.y, y, turn, Wood);
                }
            for (var i = 0; i < 4; i++) Prism(f, -322f + 161f * i, r, -161f + 161f * i, r, y, turn, Sheet);
        }

        // The faces of a six-sided rod that look up, from the top down, each with a faded px over the one above: UI Toolkit does not smooth mesh edges.
        void Prism(Faces f, float x0, float r0, float x1, float r1, float y, float turn, Color color)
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
                f.Quad(x0, y + top * r0, y + bottom * r0, x1, y + top * r1, y + bottom * r1, l, r);
                f.Quad(x0, y + top * r0 - 1f, y + top * r0, x1, y + top * r1 - 1f, y + top * r1, Ui.Alpha(l, 0f), l, Ui.Alpha(r, 0f), r);
            }
            f.Quad(x0, y + bottom * r0, y + bottom * r0 + 1f, x1, y + bottom * r1, y + bottom * r1 + 1f, l, Ui.Alpha(l, 0f), r, Ui.Alpha(r, 0f));
        }

        // Candle and moon on a face that leans m around the rod; the same sum as light() in tools/ui/ending/make.py, or rod and paper would not match.
        Color Hue(Color c, float m, float x, float y)
        {
            float dx = -499f - x, dy = y - 26f, far = Mathf.Sqrt(dx * dx + 330f * 330f + dy * dy), up = Mathf.Sin(m), top = Mathf.Cos(m);
            var warm = Mathf.Max(0f, (up * 330f + top * dy) / far) * Mathf.Clamp(1.5f - far / 1500f, 0.35f, 1.2f) * candle;
            var moon = Mathf.Max(0f, up * 0.665f + top * 0.557f);
            return new Color(Mathf.Clamp01(c.r * (0.44f + warm * 0.78f + moon * 0.24f)), Mathf.Clamp01(c.g * (0.43f + warm * 0.60f + moon * 0.28f)), Mathf.Clamp01(c.b * (0.46f + warm * 0.40f + moon * 0.36f)));
        }

        // ---------- fire (5-5 1) ----------

        const int Teeth = 30;
        Vector2[] edge;
        Texture2D[] torn;

        // Fixed scatter (no randomness, overview.md); in double, since float loses the very digits it lives on.
        static float Rnd(int i, int s)
        {
            var v = Math.Sin(i * 127.1 + s * 311.7) * 43758.5453;
            return (float)(v - Math.Floor(v));
        }

        // The low corner on the left is as wide as the paper above the tear: any wider and scraps of paper are left burning under it.
        static float Tooth(int i)
        {
            float x = -40f + 25f * i, a = (x - 70f) / 45f, b = (x - 520f) / 60f;
            return 386f + (Rnd(i, 1) - 0.5f) * 46f + 50f * Mathf.Exp(-a * a) + 34f * Mathf.Exp(-b * b);
        }

        // Where the paper ends once a part b of the fire has passed; it starts on the candle's side.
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
            Picture(torn[0], 1f);
            Picture(torn[1], Lit);
            Embers(c);

            void Picture(Texture2D picture, float alpha)
            {
                for (var i = -1; i < Teeth; i++)
                {
                    int l = Mathf.Max(i, 0), r = Mathf.Min(i + 1, Teeth - 1);
                    float x0 = i < 0 ? -190f : edge[l].x, x1 = i + 1 == Teeth ? 830f : edge[r].x;
                    for (var n = 0; n < 4; n++)
                    {
                        var tint = Ui.Alpha(n < 3 ? Scorch[n].Tint : Color.white, alpha);
                        faces.Quad(x0, n < 3 ? lines[l, n + 1] : -70f, lines[l, n], x1, n < 3 ? lines[r, n + 1] : -70f, lines[r, n], tint, tint);
                    }
                }
                faces.Draw(c, picture);
            }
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
            faces.Draw(c, torn[2]);

            float Glow(int i) { var s = Mathf.Sin(Time.unscaledTime * (2f + Rnd(i, 4) * 3f) + i * 1.7f); return heat * (0.45f + 0.55f * s * s); }
            float Wide(int i) => 1.5f + 2.5f * Glow(i);
            Color Tint(int i) => new Color(1f, (90f + 60f * Glow(i)) / 255f, 0.12f, Bright(Glow(i)));
            // Widths are across the edge but quads grow straight up, so a steep edge needs taller ones.
            float Lean(int i) => Mathf.Min(3f, (edge[Mathf.Min(i + 1, Teeth - 1)] - edge[Mathf.Max(i - 1, 0)]).magnitude / (i == 0 || i == Teeth - 1 ? 25f : 50f));
        }

        // The firelight on the table behind the paper.
        void Glow(MeshGenerationContext c)
        {
            var s = t - BurnAt;
            if (s <= 0f) return;
            var strength = 0.34f * Mathf.Max(Blaze(s), Heat(s) * 0.16f);
            const int Rings = 5, Sides = 28;
            var mesh = c.Allocate(Rings * Sides + 1, (Rings * 2 - 1) * Sides * 3);
            var centre = new Vector2(320f, edge[14].y);
            Vertex At(Vector2 p, float k) => new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = new Color(1f, Mathf.Lerp(0.35f, 0.47f, k), 0.12f, Bright(strength * k)) };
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
        static float Heat(float s) => Mathf.Clamp01(s / Burning * 6f) * Mathf.Lerp(1f, 0.5f, Mathf.Clamp01((s - Burning) / 1.3f));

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
                if (torn[2].GetPixelBilinear((edge[i].x + 190f) / 1020f, 1f - (edge[i].y + 66f) / 1040f).a < 0.5f) continue; // a tear: nothing to burn
                float h = (34f + Rnd(i, 5) * 52f) * blaze * (0.65f + 0.35f * Mathf.Sin(now * 17f + i * 2.3f)), w = (9f + Rnd(i, 6) * 8f) * Mathf.Min(1f, blaze * 1.4f), lean = Mathf.Sin(now * 9f + i) * 9f;
                foreach (var (k, color) in Tongue)
                    Shape(p, color, edge[i], new Vector2(-w * k * 0.5f, 3f), new Vector2(-w * k, -h * k * 0.32f), new Vector2(lean * k, -h * k), new Vector2(w * k, -h * k * 0.38f), new Vector2(w * k * 0.5f, 3f));
            }
            for (var i = 0; i < 34; i++)
            {
                var u = (s - Rnd(i, 7) * 1.15f) / (0.7f + Rnd(i, 8) * 0.6f);
                if (u <= 0f || u >= 1f) continue;
                var j = 2 + i * 7 % 26;
                var at = new Vector2(edge[j].x + Mathf.Sin(u * 5f + i) * 18f + 30f * u, Mathf.Lerp(872f, Tooth(j), Mathf.Clamp01(Rnd(i, 7) * 1.2f)) - 190f * u);
                Diamond(p, i % 3 == 0 ? Ui.Rgb(0x1c1512) : Ui.Rgb(0xff9a3c), 1f - u, at, (3f + Rnd(i, 9) * 4f) * (1f - u * 0.5f), 0.7f);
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

        static void Diamond(Painter2D p, Color color, float alpha, Vector2 at, float size, float wide) =>
            Shape(p, Ui.Alpha(color, alpha), at, new Vector2(0f, -size), new Vector2(size * wide, 0f), new Vector2(0f, size), new Vector2(-size * wide, 0f));

        // ---------- blood (5-5 2) ----------

        // Seconds after the first, where it lands, the picture's size (printed by tools/ui/ending/make.py) and the blood's radius.
        static readonly (float At, float X, float Y, float W, float H, float R)[] Drops =
        {
            (0f, 890f, 650f, 872f, 568f, 116f), (0.09f, 1236f, 790f, 240f, 200f, 46f), (0.15f, 676f, 776f, 192f, 136f, 34f),
            (0.58f, 1096f, 560f, 56f, 64f, 13f), (0.92f, 812f, 872f, 48f, 48f, 11f), (1.06f, 1330f, 664f, 56f, 32f, 9f),
        };

        void Blood()
        {
            for (var i = 0; i < Drops.Length; i++)
            {
                var d = Drops[i];
                var e = E(Layer, "over-blood");
                e.style.left = d.X - d.W / 2f;
                e.style.top = d.Y - d.H / 2f;
                e.style.width = d.W;
                e.style.height = d.H;
                e.style.backgroundImage = new StyleBackground(Load("blood-" + i));
                Track(BloodAt + d.At, 0.6f, k =>
                {
                    e.style.opacity = k > 0f ? 1f : 0f;
                    var spread = 1f - Mathf.Pow(1f - Mathf.Clamp01(k * 5f), 3f);
                    e.style.scale = new Scale(Vector3.one * (spread * (0.96f + 0.04f * (1f - (1f - k) * (1f - k)))));
                });
            }
            var falling = E(Layer, "fill");
            falling.generateVisualContent += c =>
            {
                foreach (var d in Drops)
                {
                    var k = (BloodAt + d.At - t) / 0.12f;
                    if (k <= 0f || k >= 1f) continue;
                    var z = d.R * (0.16f + 0.34f * k);
                    var q = new Vector2[7];
                    for (var j = 0; j < 7; j++) q[j] = Quaternion.Euler(0f, 0f, 57f) * new Vector2(Mathf.Cos(j * 0.8976f) * z * (j == 0 ? 1.6f : 1.3f), Mathf.Sin(j * 0.8976f) * z);
                    Shape(c.painter2D, Ui.Rgb(0x68131a), new Vector2(d.X - k * 70f, d.Y - k * 120f), q);
                }
            };
            Track(BloodAt - 0.12f, 1.3f, _ => falling.MarkDirtyRepaint());
        }

        // ---------- sparks and smoke (5-1) ----------

        static void Sparks(Painter2D p, float t)
        {
            if (t <= 0f || t >= 0.9f) return;
            for (var i = 0; i < 36; i++)
            {
                var ang = i * 2.39996f;
                var speed = 380f + (i * 73 % 5) * 90f;
                var at = new Vector2(960f + ((i * 37 % 100) / 100f - 0.5f) * 600f + Mathf.Cos(ang) * speed * t, 540f + Mathf.Sin(ang) * speed * t + 700f * t * t);
                Diamond(p, i % 2 == 0 ? Ui.Candle : Ui.Sun, 1f - t / 0.9f, at, 8f + i % 5 * 2f, 0.6f);
            }
        }

        // Each puff is three discs, each disc three rings of falling alpha, since flat colours are all we may use (ui.md).
        static void Smoke(Painter2D p, float t)
        {
            for (var i = 0; i < 22; i++)
            {
                var life = (t - i * 0.02f) / 1.4f;
                if (life <= 0f || life >= 1f) continue;
                var grow = 1f - (1f - life) * (1f - life);
                var x = 960f + ((i * 13 % 22) / 21f - 0.5f) * 1417f + (i % 2 == 0 ? 50f : -50f) * grow;
                var y = i % 3 == 0 ? 630f + 50f * grow : 450f - (150f + i % 3 * 50f) * grow;
                var size = 60f + i % 4 * 12f + (90f + i % 3 * 30f) * grow;
                var alpha = 0.5f * Mathf.Min(1f, life / 0.12f) * Mathf.Pow(1f - life, 2.5f);
                var tone = i % 2 == 0 ? Ui.Rgb(0x6b6274) : Ui.Rgb(0x8a8090);
                for (var k = 0; k < 3; k++)
                {
                    var ang = i + k * 2.1f;
                    var at = new Vector2(x, y) + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * size * 0.35f;
                    for (var ring = 2; ring >= 0; ring--)
                    {
                        p.fillColor = Ui.Alpha(tone, alpha * (ring == 0 ? 0.5f : ring == 1 ? 0.3f : 0.15f));
                        p.BeginPath();
                        p.Arc(at, size * (0.45f + k * 0.08f) * (1f + ring * 0.3f), 0f, 360f);
                        p.Fill();
                    }
                }
            }
        }
    }
}
