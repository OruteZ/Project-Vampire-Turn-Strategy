using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VampireSpawn.Core;

namespace VampireSpawn.Game
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class OverlayView : MonoBehaviour
    {
        public BoardView board;
        public Material material;

        // Sizes are the prototype's SVG units, where the hex corner radius R is 30.
        const float R = 30f;

        static readonly Color Ally = Screens.Ui.Steel, Enemy = Screens.Ui.Blood, Bone = Screens.Ui.Bone, Spawn = Screens.Ui.Spawn;

        struct Style
        {
            public Color Fill, Stroke;
            public float Radius, Width, Dash, Gap;
        }

        static Style S(Color fill, float fa, Color stroke, float sa, float radius, float width, float dash = 0f, float gap = 0f) =>
            new Style { Fill = Screens.Ui.Alpha(fill, fa), Stroke = Screens.Ui.Alpha(stroke, sa), Radius = radius, Width = width, Dash = dash, Gap = gap };

        // docs/art/ui-style.md 8-2. Widths are in R units; one unit is about 1 px at 1080p.
        static readonly Dictionary<Mark, Style> Styles = new Dictionary<Mark, Style>
        {
            [Mark.Deploy] = S(Ally, 0.1f, Ally, 0f, R, 0f),
            [Mark.Move] = S(Ally, 0.08f, Ally, 1f, R - 2.5f, 2f),
            [Mark.Atk] = S(Enemy, 0f, Enemy, 1f, R - 3f, 2f),
            [Mark.Exec] = S(Enemy, 0f, Enemy, 1f, R - 3f, 2f, 4f, 4f),
            [Mark.Bury] = S(Spawn, 0f, Spawn, 1f, R - 3f, 2f, 4f, 4f),
            [Mark.Mend] = S(Screens.Ui.Candle, 0.12f, Screens.Ui.Candle, 1f, R - 3f, 2.5f),
            [Mark.MendNo] = S(Screens.Ui.Muted, 0f, Screens.Ui.Muted, 1f, R - 3f, 2f),
            [Mark.TrapSpot] = S(Ally, 0f, Ally, 1f, R - 3f, 2f, 4f, 4f),
            [Mark.Silver] = S(Screens.Ui.Candle, 0f, Screens.Ui.Candle, 1f, R - 3f, 2f, 4f, 4f),
            [Mark.Sel] = S(Ally, 0f, Ally, 1f, R - 3f, 3f),
            [Mark.Hold] = S(Screens.Ui.Candle, 0.12f, Screens.Ui.Candle, 1f, R - 1f, 2f),
            [Mark.Goal] = S(Ally, 0.12f, Ally, 1f, R - 1f, 2f),
            [Mark.Arrive] = S(Enemy, 0.1f, Enemy, 1f, R - 2f, 2f, 4f, 4f),
            [Mark.Reinforce] = S(Screens.Ui.Candle, 0.1f, Screens.Ui.Candle, 0f, R, 0f),
            [Mark.Trigger] = S(Screens.Ui.Candle, 0.08f, Screens.Ui.Candle, 1f, R - 2f, 2f, 4f, 4f),
        };
        // ui-style.md 8-2 role icons: colour alone did not tell these cells apart (#101).
        static readonly Dictionary<Mark, (string Icon, Color Tint)> Icons = new Dictionary<Mark, (string, Color)>
        {
            [Mark.Deploy] = (Screens.Kit.Icon.Pop, Ally),
            [Mark.Reinforce] = (Screens.Kit.Icon.Up, Ally),
            [Mark.Hold] = (Screens.Kit.Icon.Home, Screens.Ui.Candle),
            [Mark.Goal] = (Screens.Kit.Icon.Flag, Ally),
            [Mark.Trigger] = (Screens.Kit.Icon.Star, Screens.Ui.Candle),
        };
        readonly List<SpriteRenderer> icons = new List<SpriteRenderer>();

        // ui-style.md 8-2: ally zones are one outlined region; the role icon stays but lighter than the units on it.
        static readonly Mark[] Zones = { Mark.Deploy, Mark.Reinforce };
        static readonly Style Camp = S(Screens.Ui.Candle, 0.25f, Screens.Ui.Candle, 1f, R - 2.5f, 2.5f);
        readonly Dictionary<Mark, RegionOutline> zones = new Dictionary<Mark, RegionOutline>();
        static readonly Style EnemyMove = S(Color.Lerp(Enemy, Screens.Ui.Candle, 0.72f), 0.36f, Enemy, 0f, R - 4f, 0f);
        static readonly Style EnemyAttack = S(Enemy, 0.06f, Color.Lerp(Enemy, Bone, 0.15f), 1f, R - 7f, 2f, 5f, 6.5f);
        static readonly Style Hazard = S(Enemy, 0.24f, Enemy, 1f, R - 5f, 2f);
        static readonly Style Influence = S(Screens.Ui.Candle, 0.17f, Screens.Ui.Candle, 1f, R - 5f, 2f);
        // docs/systems/boss-gimmicks.md: where the boss goes next, the ally it will trade places with, the open and shut graves.
        static readonly Style Perch = S(Enemy, 0.08f, Enemy, 1f, R - 2f, 2f, 4f, 4f);
        static readonly Style Dance = S(Screens.Ui.Candle, 0.12f, Screens.Ui.Candle, 1f, R - 2f, 2.5f);
        static readonly Style GraveOpen = S(Enemy, 0.2f, Enemy, 1f, R - 5f, 2.5f), GraveShut = S(Screens.Ui.Muted, 0.08f, Screens.Ui.Muted, 1f, R - 5f, 1.5f);
        // Inside the red ring a foe in reach already has, or the two read as one striped line.
        static readonly Style Pull = S(Screens.Ui.Candle, 0f, Screens.Ui.Candle, 1f, R - 9f, 3f, 5f, 4f);
        static readonly Style HoverCell = S(Bone, 0f, Bone, 1f, R - 1f, 2f);
        static readonly Style DropIn = S(Ally, 0.25f, Ally, 1f, R - 2.5f, 2.5f);
        static readonly Style DropOut = S(Enemy, 0.25f, Enemy, 1f, R - 2.5f, 2.5f);

        HexLines lines;
        Mesh mesh;

        BattleSession last;
        Hex? lastDrop, hover;
        bool alt;

        float Scale => board.art.hexSize / R;
        // Above the board's grid lines (battle-terrain.md 3).
        const float Lift = 0.06f;

        void Initialize()
        {
            mesh = new Mesh { name = "Overlay" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            GetComponent<MeshRenderer>().sharedMaterial = material;
            GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lines = new HexLines(p => transform.InverseTransformPoint(board.OnHologram(transform.TransformPoint(p), Lift)));
            // Drawn over walls and units so the arc is never cut by the scenery it flies over.
            aimMaterial = new Material(material);
            aimMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            arc = AimLine("AimArc");
            head = AimLine("AimHead");
            head.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            x1 = AimLine("AimX");
            x2 = AimLine("AimX");
            // Same queue as the arc, so without this the camera distance decides which one is drawn last.
            x1.sortingOrder = x2.sortingOrder = 1;
        }

        void OnDestroy()
        {
            BoardView.Kill(aimMaterial);
            Shader.SetGlobalFloat(MarksHidden, 0f);
        }

        static readonly int MarksHidden = Shader.PropertyToID("_MarksHidden");
        bool hidden;

        // battle-hud.md 5-1: every mark on the floor is drawn by the overlay shader, so one number fades them all. The icons are sprites and go at once.
        public void Hide(float k)
        {
            Shader.SetGlobalFloat(MarksHidden, k);
            if (hidden == k > 0f) return;
            hidden = k > 0f;
            if (last != null) Draw();
        }

        // Redraw before the turn advances. During playback the model is already on the next turn.
        public void EndSelection(BattleSession session)
        {
            session.Escape();
            hover = null;
            alt = false;
            Show(session);
            // The boss walks during playback; Show draws the new front once it is over.
            shielded = dance = null;
            course = null;
            Draw();
        }

        public void SetHover(Hex? h, bool showEnemyRange)
        {
            if (h == hover && alt == showEnemyRange) return;
            hover = h;
            alt = showEnemyRange;
            if (last != null) Draw();
        }

        List<Hex> swept = new List<Hex>();

        // The allies inside the box being dragged, ringed like the selection they are about to become.
        public void Sweep(List<Hex> cells)
        {
            if (swept.SequenceEqual(cells)) return;
            swept = cells;
            if (last != null) Draw();
        }

        List<MarkedHex> marks;
        Hex? shielded, perch, dance, bossAt;
        List<Hex> front, roost;
        (Hex Boss, Hex By)? proxy;
        (Hex From, Hex To, bool Blocked)? course;
        readonly List<(Hex At, bool Shut)> graves = new List<(Hex, bool)>();

        RegionOutline range, alert;

        public void Show(BattleSession session, Hex? drop = null)
        {
            if (mesh == null) Initialize();
            last = session;
            lastDrop = drop;
            marks = session.Overlay();
            var boss = session.Battle.Vampire;
            shielded = boss?.Facing == null ? (Hex?)null : boss.Pos;
            front = shielded == null ? null : Battle.Front(boss).ToList();
            var b = session.Battle;
            perch = b.NextPerch;
            bossAt = boss?.Pos;
            roost = b.Roost().Select(u => u.Pos).ToList();
            dance = b.Phase == Phase.Player ? b.DancePartner?.Pos : null;
            proxy = boss != null && b.Struck(boss) is Unit by && by != boss ? (boss.Pos, by.Pos) : ((Hex, Hex)?)null;
            course = b.Phase != Phase.Over && b.Course() is (Hex to, _, var blocked) ? (b.Escort.Pos, to, blocked) : ((Hex, Hex, bool)?)null;
            graves.Clear();
            if (b.Gimmick == Gimmick.Graves) graves.AddRange(b.Stage.Boss.Graves.Select(h => (h, b.GraveShut(h))));
            board.ShowTraps(session.Battle.Traps.Select(t => t.Pos));
            if (range == null) range = RegionOutline.Create(board, "AttackRange", Enumerable.Empty<Hex>());
            range.color = session.Mode == SelectMode.Mend ? Screens.Ui.Candle : Enemy;
            range.Show(board, session.RangeCells());
            Draw();
        }

        // Hover redraws the marks of the last Show: during playback the model is already at the turn's end (#125, #126).
        void Draw()
        {
            var session = last;
            var drop = lastDrop;
            lines.Clear();
            var group = session.GroupPath(hover);
            DrawEnemyRange(alt && !drop.HasValue ? session.EnemyRange(hover) : null, group?.Alert);
            if (!drop.HasValue && hover is Hex at && session.Battle.Board.InBounds(at))
            {
                var harmful = session.Battle.Board.At(at) is Core.Terrain.Keg or Core.Terrain.Boulder;
                foreach (var cell in session.PropRange(at)) Hexagon(Center(cell), harmful ? Hazard : Influence);
            }
            var shown = 0;
            var iconed = new HashSet<Hex>();
            foreach (var m in marks)
            {
                // The rings show the line-up after the click, so one that walks gives up the ring it stands in.
                if (m.Mark == Mark.Sel && group != null && group.Stops.Exists(x => x.Unit.Pos == m.Hex)) continue;
                Hexagon(Center(m.Hex), Styles[m.Mark]);
                if (Icons.TryGetValue(m.Mark, out var ic) && iconed.Add(m.Hex)) Icon(shown++, m.Hex, ic.Icon, ic.Tint, System.Array.IndexOf(Zones, m.Mark) >= 0);
            }
            foreach (var h in swept) Hexagon(Center(h), Styles[Mark.Sel]);
            if (group != null)
                foreach (var (unit, to) in group.Stops)
                {
                    Hexagon(Center(to), Styles[Mark.Sel]);
                    Icon(shown++, to, board.art.Icon(unit.Type), Ally, false);
                }
            foreach (var z in Zones)
            {
                var cells = marks.Where(m => m.Mark == z).Select(m => m.Hex);
                if (zones.TryGetValue(z, out var o) && o != null) { o.Show(board, cells); continue; }
                zones[z] = RegionOutline.Create(board, z + "Zone", cells, RegionOutline.Look.Solid, z == Mark.Reinforce ? Screens.Ui.Candle : Ally);
            }
            // ui-style.md 8-2: a camp may lie in two parts, so pointing at one cell lights all of it.
            if (hover is Hex on && marks.Contains(new MarkedHex(Mark.Reinforce, on)))
                foreach (var h in session.Battle.Upcoming.First(r => r.Hexes.Contains(on)).Hexes) Hexagon(Center(h), Camp);
            // docs/systems/boss-gimmicks.md 2-5: the three edges its shield covers.
            if (shielded is Hex b)
                foreach (var n in front)
                {
                    var way = (Center(n) - Center(b)).normalized;
                    var mid = Center(b) + way * (0.78f * R * Scale);
                    var half = Vector3.Cross(Vector3.up, way) * (0.45f * R * Scale);
                    lines.Segment(mid - half, mid + half, 5f * Scale, Ally);
                }
            void Spot(Hex h, Style s, string icon, Color tint)
            {
                Hexagon(Center(h), s);
                if (iconed.Add(h)) Icon(shown++, h, icon, tint, false);
            }
            void Arrow(Vector3 tail, Vector3 tip, Color tint)
            {
                lines.Segment(tail, tip, 5f * Scale, tint);
                foreach (var turn in new[] { 145f, -145f }) lines.Segment(tip, tip + Quaternion.Euler(0f, turn, 0f) * (tip - tail).normalized * (12f * Scale), 5f * Scale, tint);
            }
            foreach (var g in graves) Spot(g.At, g.Shut ? GraveShut : GraveOpen, g.Shut ? Screens.Kit.Icon.Lock : Screens.Kit.Icon.Dead, g.Shut ? Screens.Ui.Muted : Enemy);
            if (perch is Hex next) Spot(next, Perch, Screens.Kit.Icon.Boss, Enemy);
            // boss-gimmicks.md 1-1 6: who wakes when the boss next falls back.
            if (perch is Hex lands && (hover == lands || hover == bossAt))
                foreach (var h in roost)
                {
                    lines.Segment(Center(lands), Center(h), 4f * Scale, Enemy);
                    Hexagon(Center(h), DropOut);
                }
            if (dance is Hex far) Spot(far, Dance, Screens.Kit.Icon.Loop, Screens.Ui.Candle);
            foreach (var h in session.ChainFrom(hover)) Hexagon(Center(h), Pull);
            // units.md 3-4: aiming the silver chain marks the two hexes that would trade.
            if (session.TradeAt(hover) is (Hex here, Hex there))
            {
                Hexagon(Center(here), Dance);
                Hexagon(Center(there), Dance);
                var clear = (Center(there) - Center(here)).normalized * (0.55f * R * Scale);
                Arrow(Center(here) + clear, Center(there) - clear, Screens.Ui.Candle);
                Arrow(Center(there) - clear, Center(here) + clear, Screens.Ui.Candle);
            }
            // docs/systems/goals.md 3-6: the hex the ram enters when the turn ends, and whether something stands in it.
            if (course is (Hex From, Hex To, bool Blocked) c)
            {
                var tint = c.Blocked ? Enemy : Ally;
                Hexagon(Center(c.To), c.Blocked ? DropOut : DropIn);
                Arrow(Vector3.Lerp(Center(c.From), Center(c.To), 0.3f), Vector3.Lerp(Center(c.From), Center(c.To), 0.75f), tint);
                if (c.Blocked && iconed.Add(c.To)) Icon(shown++, c.To, Screens.Kit.Icon.Lock, Enemy, false);
            }
            for (var i = shown; i < icons.Count; i++) icons[i].enabled = false;
            // boss-gimmicks.md 6-4: aiming at the boss points out the minion that takes the hit for it.
            if (proxy is (Hex Boss, Hex By) p && hover == p.Boss && marks.Exists(m => m.Mark == Mark.Atk && m.Hex == p.Boss))
            {
                lines.Segment(Center(p.Boss), Center(p.By), 4f * Scale, Enemy);
                Hexagon(Center(p.By), DropOut);
            }
            // ui-style.md 8-2: the way the selected ally would walk to the hovered move cell.
            if (session.MovePath(hover) is List<Hex> path)
                for (var i = 1; i < path.Count; i++)
                {
                    lines.Segment(Center(path[i - 1]), Center(path[i]), 4f * Scale, Ally);
                    lines.Fill(Center(path[i]), (i == path.Count - 1 ? 0.25f * R : 2f) * Scale, Ally);
                }
            if (hover is Hex hv && session.Battle.Board.InBounds(hv)) Hexagon(Center(hv), HoverCell);
            if (drop is Hex d && session.Battle.Board.InBounds(d)) Hexagon(Center(d), session.Battle.InDeploy(d) ? DropIn : DropOut);
            lines.Apply(mesh);
            Aim(session.AimAt(hover));
        }

        void DrawEnemyRange(EnemyPreview preview, List<Hex> turned)
        {
            var watched = preview?.Alert.Count > 0 ? preview.Alert : turned;
            if (alert != null) alert.gameObject.SetActive(watched?.Count > 0);
            if (watched?.Count > 0)
            {
                if (alert == null) alert = RegionOutline.Create(board, "GuardAlert", watched, RegionOutline.Look.Solid, Screens.Ui.Candle);
                else alert.Show(board, watched);
            }
            if (preview == null) return;
            foreach (var h in preview.Moves) Hexagon(Center(h), EnemyMove);
            foreach (var h in preview.Attacks) Hexagon(Center(h), EnemyAttack);
        }

        Material aimMaterial;
        LineRenderer arc, head, x1, x2;
        bool crossed, stopped;

        public bool AimShown => arc.enabled;
        public bool AimCrossed => crossed;
        public bool AimStopped => stopped;

        LineRenderer AimLine(string name)
        {
            var l = new GameObject(name).AddComponent<LineRenderer>();
            l.transform.SetParent(transform, false);
            l.sharedMaterial = aimMaterial;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            l.enabled = false;
            return l;
        }

        static void Set(LineRenderer l, Vector3[] points, float width, Color color)
        {
            l.positionCount = points.Length;
            l.SetPositions(points);
            l.widthMultiplier = width;
            l.startColor = l.endColor = color.linear;
            l.enabled = true;
        }

        static Vector3 Bezier(Vector3 a, Vector3 c, Vector3 b, float t) => (1 - t) * (1 - t) * a + 2 * (1 - t) * t * c + t * t * b;

        // ui-style.md 8-6. Lengths are in hex sizes.
        void Aim((Hex From, Hex To, AimBlock Why, Hex? Wall)? aim)
        {
            arc.enabled = head.enabled = x1.enabled = x2.enabled = false;
            aimEnds = null;
            crossed = stopped = false;
            if (aim == null) return;
            var (from, to, why, wall) = aim.Value;
            var s = board.art.hexSize;
            var a = board.Stand(from) + Vector3.up * (0.6f * s);
            // ui-style.md 8-6 4 (#156): a walled shot stops on the wall, with the X there and no head.
            stopped = wall.HasValue;
            var b = stopped ? board.Stand(wall.Value) + Vector3.up * (0.6f * s) : board.Stand(to) + Vector3.up * (0.3f * s);
            if (!stopped)
            {
                var flat = b - a;
                flat.y = 0f;
                b -= flat.normalized * (0.35f * s);
            }
            aimEnds = (a, b);
            var clear = why == AimBlock.None;
            var color = clear ? Screens.Ui.Alpha(Enemy, 0.95f) : Screens.Ui.Alpha(Screens.Ui.Muted, 0.65f);
            Set(arc, new[] { a, b }, 0.2f * s, color);
            if (!stopped) Set(head, new[] { a, b }, 0.6f * s, color);
            // ui-style.md 8-6 4: out of range is the grey arrow alone; the X is for a shot that is blocked.
            if (!clear && why != AimBlock.Range)
            {
                crossed = true;
                Set(x1, new[] { a, b }, 0.18f * s, Enemy);
                Set(x2, new[] { a, b }, 0.18f * s, Enemy);
            }
            LateUpdate();
        }

        (Vector3 A, Vector3 B)? aimEnds;
        readonly Vector3[] arcPoints = new Vector3[26];

        // Rebuilt every frame so the arc and the X follow the camera as it turns.
        void LateUpdate()
        {
            var cam = board.viewCamera != null ? board.viewCamera : Camera.main;
            if (!(aimEnds is (Vector3 a, Vector3 b)) || cam == null) return;
            var s = board.art.hexSize;
            // Bulge across the chord as seen on screen, not along world up: under the 55° board camera a world-up arc falls almost along the view ray and the head folds into a hook.
            var bulge = Vector3.Cross(cam.transform.forward, b - a).normalized;
            if (Vector3.Dot(bulge, cam.transform.up) < 0f) bulge = -bulge;
            var c = (a + b) * 0.5f + bulge * (2f * Mathf.Min(0.12f * Vector3.Distance(a, b), 0.5f * s));
            var headLength = stopped ? 0f : 0.6f * s;
            var neck = b - (b - c).normalized * headLength;
            var n = 0;
            for (var i = 0; i <= 24; i++)
            {
                var p = Bezier(a, c, b, i / 24f);
                if (Vector3.Distance(p, b) > headLength) arcPoints[n++] = p;
            }
            arcPoints[n++] = neck;
            arc.positionCount = n;
            for (var i = 0; i < n; i++) arc.SetPosition(i, arcPoints[i]);
            head.SetPosition(0, neck);
            head.SetPosition(1, b);
            if (!crossed) return;
            var x = stopped ? b : Bezier(a, c, b, 0.5f);
            // Half of a 0.7-long stroke along the screen diagonal.
            var k = 0.35f / Mathf.Sqrt(2f) * s;
            var r = cam.transform.right * k;
            var u = cam.transform.up * k;
            x1.SetPosition(0, x - r - u);
            x1.SetPosition(1, x + r + u);
            x2.SetPosition(0, x - r + u);
            x2.SetPosition(1, x + r - u);
        }

        Vector3 Center(Hex h) => transform.InverseTransformPoint(board.HexToWorld(h));

        void Icon(int i, Hex h, string name, Color tint, bool zone)
        {
            if (i == icons.Count)
            {
                var go = new GameObject("Icon");
                go.transform.SetParent(transform, false);
                icons.Add(go.AddComponent<SpriteRenderer>());
            }
            var sr = icons[i];
            sr.sprite = board.art.Ui(name);
            sr.color = Screens.Ui.Alpha(tint, zone ? 0.4f : 0.85f);
            sr.enabled = sr.sprite != null && !hidden;
            if (!sr.enabled) return;
            var size = (zone ? 0.45f : 0.9f) * board.art.hexSize;
            var t = sr.transform;
            t.position = board.OnHologram(board.HexToWorld(h), Lift + 0.01f);
            t.rotation = Quaternion.Euler(90f, 0f, 0f);
            var b = sr.sprite.bounds.size;
            t.localScale = Vector3.one * (size / Mathf.Max(b.x, b.y)) / transform.lossyScale.x;
        }

        void Hexagon(Vector3 c, Style s)
        {
            var r = s.Radius * Scale;
            if (s.Fill.a > 0f) lines.Fill(c, r, s.Fill);
            if (s.Width > 0f && s.Stroke.a > 0f) lines.Outline(c, r, s.Width * Scale, s.Stroke, s.Dash * Scale, s.Gap * Scale);
        }
    }
}
