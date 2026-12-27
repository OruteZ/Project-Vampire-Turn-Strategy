using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VampireSpawn.Core;
using Terrain = VampireSpawn.Core.Terrain;

namespace VampireSpawn.Game
{
    public sealed class BoardView : MonoBehaviour
    {
        public ArtCatalog art;
        public Camera viewCamera;

        public Board Board { get; private set; }
        public Stage Stage { get; private set; }
        float fittedAspect;
        Rect frame = new Rect(0f, 0f, 1f, 1f), fittedFrame;

        // The stage's terrain inside its dressing prefab; null on a stage without one (flat at TileTop).
        public UnityEngine.Terrain Ground { get; private set; }

        // The normalized screen rect the board must fit in; the camera itself draws the whole screen (stage-dressing.md 1-4).
        public Rect Frame => frame;

        // The fitted pose: where the camera sits and the board point it looks at. BattleCamera moves away from it and back.
        public Vector3 BasePosition { get; private set; }
        public Vector3 BaseLook { get; private set; }

        public void FrameInto(Rect r)
        {
            frame = r;
            if (Board != null) FitCamera();
        }

        static readonly float Sqrt3 = Mathf.Sqrt(3f);

        public Vector3 HexToWorld(Hex h) => transform.TransformPoint(Local(h, art.hexSize));

        // Board-local cell centre; stage dressing prefabs use the same frame (stage-dressing.md 4-4).
        public static Vector3 Local(Hex h, float hexSize) =>
            new Vector3(1.5f * hexSize * h.Col, 0f, -Sqrt3 * hexSize * (h.Row + 0.5f * (h.Col & 1)));

        public float TileTop => art.tileHeight;

        // Every standing, drawing and picking height goes through here (battle-terrain.md 4).
        public float Height(Vector3 world) =>
            Ground != null ? Ground.SampleHeight(world) + Ground.transform.position.y : transform.position.y + art.tileHeight;

        public Vector3 OnGround(Vector3 world) { world.y = Height(world); return world; }

        // Along the ground from one standing place to another, rising or sinking evenly when either is a deck.
        public Vector3 Along(Vector3 from, Vector3 to, float t)
        {
            var at = OnGround(Vector3.Lerp(from, to, t));
            at.y += Mathf.Lerp(from.y - Height(from), to.y - Height(to), t);
            return at;
        }

        public Vector3 Stand(Hex h)
        {
            var at = OnGround(HexToWorld(h));
            if (perches.TryGetValue(h, out var top)) at.y = top;
            return at;
        }

        // props.md 7-1: a watchtower's deck, in cell radii above the ground.
        public const float TowerTop = 0.6f;

        // docs/systems/triggers.md 2: tops of the pedestals enemies stand on, and the decks of the towers. The dressing has no colliders to cast a ray at.
        readonly Dictionary<Hex, float> perches = new Dictionary<Hex, float>();

        void FindPerches()
        {
            // The last one: the dressing of the board before this is only gone at the end of the frame.
            var props = transform.Cast<Transform>().LastOrDefault(t => t.name == "Dressing")?.GetComponentsInChildren<Renderer>() ?? new Renderer[0];
            foreach (var h in Stage.Enemies.Select(e => new Hex(e.Col, e.Row)).Where(h => Board.At(h) == Terrain.Gap))
            {
                var at = HexToWorld(h);
                perches[h] = props.Where(r => Vector2.Distance(new Vector2(r.bounds.center.x, r.bounds.center.z), new Vector2(at.x, at.z)) < 0.5f * art.hexSize)
                    .Select(r => r.bounds.max.y).Append(HologramFloor).Max();
            }
        }

        // battle-terrain.md 3: the cell hologram floats on a flat floor just above the board's bumps and only rises with ground that pokes through it.
        public const float HologramRise = 0.15f;

        public float HologramFloor => transform.position.y + (Ground != null ? HologramRise : art.tileHeight);

        public Vector3 OnHologram(Vector3 world, float lift) { world.y = Mathf.Max(HologramFloor, Height(world)) + lift; return world; }

        public void Show(Stage stage)
        {
            Clear();
            Stage = stage;
            Board = new Board(stage.Map);
            Dress(stage.Id);
            perches.Clear();
            foreach (var h in Board.Cells.Where(h => Board.At(h) == Terrain.Tower)) perches[h] = OnGround(HexToWorld(h)).y + TowerTop * art.hexSize;
            foreach (var h in Board.Cells) BuildTile(h);
            FindPerches();
            BuildGrid();
            if (art.overlay != null) RegionOutline.Create(this, "TorchRange", TorchRange());
            FitCamera();
        }

        // battle-terrain.md 3-2: walkable cells a brazier lights; touching ranges merge into one border.
        IEnumerable<Hex> TorchRange() =>
            Board.Cells.Where(h => Board.Walkable(h) && (Board.At(h) == Terrain.Torch || Board.Neighbors(h).Any(n => Board.At(n) == Terrain.Torch)
                || Board.Lamps.Any(l => Hex.Distance(l.Key, h) <= l.Value) || carried.Any(c => Hex.Distance(c, h) <= 1)));

        // docs/content/units.md 3-2 등불 든 이: where the lamplighters stand as the battle view plays them; their light joins the border.
        readonly List<Hex> carried = new List<Hex>();

        public void Carry(IEnumerable<Hex> at)
        {
            carried.Clear();
            carried.AddRange(at);
            Relight();
        }

        void Relight()
        {
            if (art.overlay == null) return;
            var outline = transform.Find("TorchRange");
            if (outline != null) outline.GetComponent<RegionOutline>().Show(this, TorchRange());
            else RegionOutline.Create(this, "TorchRange", TorchRange());
        }

        void LateUpdate()
        {
            if (Board != null && viewCamera != null && (!Mathf.Approximately(viewCamera.aspect, fittedAspect) || frame != fittedFrame)) FitCamera();
        }

        // The stage's night ambient before the moon tints it (battle-terrain.md 6).
        public Color Ambient { get; private set; }

        // Scene-wide settings a prefab cannot hold, read from the stage's prefab (stage-dressing.md 4-10).
        void Light(StageDressing d)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Ambient = BattleLight.Night(d.ambient);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = d.fog;
            if (viewCamera != null) viewCamera.backgroundColor = d.fog;
        }

        // Stable per-cell number, so a stage looks the same every time (stage-dressing.md 2).
        internal static int Hash(int c, int r)
        {
            unchecked
            {
                var h = c * 73856093 ^ r * 19349663;
                h ^= h >> 13;
                h *= 0x5bd1e995;
                return (h ^ (h >> 15)) & 0x7fffffff;
            }
        }

        // The stage's baked prefab is its look (stage-dressing.md 4-6); the rules below only build its first shape.
        void Dress(string stageId)
        {
            // stage-dressing.md 6-7: a bare stage is built from its data each time, so its look never lags behind the map.
            var bare = art.DressingTheme(stageId)?.bareFloor != null;
            var prefab = bare ? null : art.Dressing(stageId);
            if (!bare && prefab == null) { Debug.LogWarning("꾸미기 프리팹 없음: " + stageId + " (도구 모음 > 전투 보드 > 꾸미기 프리팹 굽기)"); return; }
            var dressing = bare ? BuildDressing(art, Stage) : Instantiate(prefab, transform, false);
            if (bare) dressing.transform.SetParent(transform, false);
            dressing.name = "Dressing";
            Ground = dressing.GetComponentInChildren<UnityEngine.Terrain>();
            Light(dressing.GetComponent<StageDressing>());
            if (dressing.transform.Find("Props") is Transform props) props.gameObject.AddComponent<SeeThrough>();
        }

        // battle-terrain.md 3: a faint draped outline on every walkable cell; light is left to the light sources (3-1).
        void BuildGrid()
        {
            if (art.overlay == null) return;
            var go = new GameObject("Grid");
            go.transform.SetParent(transform, false);
            var lines = new HexLines(p => transform.InverseTransformPoint(OnHologram(transform.TransformPoint(p), 0.04f)));
            var r = art.hexSize;
            var drawn = new HashSet<Vector2Int>();
            foreach (var h in Board.Cells.Where(Board.Walkable))
            {
                var c = Local(h, art.hexSize);
                lines.Fill(c, r, Board.At(h) == Terrain.Rough ? new Color(0.38f, 0.30f, 0.20f, 0.22f) : Screens.Ui.Alpha(Screens.Ui.Steel, 0.07f));
                for (var i = 0; i < 6; i++)
                {
                    var a = HexLines.Corner(c, r, i);
                    var b = HexLines.Corner(c, r, i + 1);
                    // A shared edge drawn twice doubles its alpha.
                    var mid = (a + b) * 50f;
                    if (drawn.Add(new Vector2Int(Mathf.RoundToInt(mid.x), Mathf.RoundToInt(mid.z))))
                        lines.Segment(a, b, 0.05f * art.hexSize, Screens.Ui.Alpha(Screens.Ui.Steel, 0.35f));
                }
            }
            var theme = art.DressingTheme(Stage.Id);
            foreach (var h in Board.Cells.Where(h => !Board.Walkable(h) && Board.Neighbors(h).Any(Board.Walkable)))
            {
                var c = Local(h, art.hexSize);
                if (Board.At(h) == Terrain.Rock) lines.Fill(c, r, Screens.Ui.Alpha(Screens.Ui.Ink, 0.5f));
                else if (Board.At(h) == Terrain.Mound || Board.At(h) == Terrain.Gap && Look(Stage, theme, h) != GapLook.Water)
                    lines.Outline(c, r * 0.96f, 0.025f * art.hexSize, Screens.Ui.Alpha(Screens.Ui.Dim, 0.3f), 0.12f * art.hexSize, 0.1f * art.hexSize);
            }
            var mesh = new Mesh { name = "Grid" };
            lines.Apply(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = art.overlay;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // stage-dressing.md 1-2, 1-3, 1-5, 3: a prop on every rock cell, and a ring of props up to Ring cells past the board; tall ones never on the camera (south) side.
        static bool IsDoor(Stage stage, Hex h) => stage.Doors.Any(d => d.Hexes.Contains(h));

        readonly Dictionary<Hex, GameObject> doors = new Dictionary<Hex, GameObject>();
        readonly Dictionary<Hex, GameObject> used = new Dictionary<Hex, GameObject>();

        void Regrid()
        {
            var grid = transform.Find("Grid");
            if (grid != null) Kill(grid.gameObject);
            BuildGrid();
        }

        // docs/systems/props.md 7: a lit brazier becomes a torch tile; a boulder stays until Roll carries it off; a keg, a fence or a mound is gone.
        public void UseProp(Hex h)
        {
            var kind = Board.At(h);
            var tile = transform.Find(kind == Terrain.Mound ? $"Mound {h}" : $"Tile {h} {kind}");
            if (kind == Terrain.Brazier)
            {
                Board.Kindle(h);
                if (tile != null) Kill(tile.gameObject);
                BuildTile(h);
                Relight();
                return;
            }
            Board.Open(h);
            if (tile != null) { if (kind == Terrain.Boulder) used[h] = tile.gameObject; else Kill(tile.gameObject); }
            Regrid();
        }

        public IEnumerator Roll(Hex from, IReadOnlyList<Hex> path)
        {
            if (!used.TryGetValue(from, out var rock)) yield break;
            used.Remove(from);
            foreach (var h in path)
            {
                Vector3 a = rock.transform.position, b = Stand(h);
                for (var t = 0f; t < 0.12f && rock != null; t += Time.deltaTime) { rock.transform.position = Vector3.Lerp(a, b, t / 0.12f); yield return null; }
            }
            if (rock != null) Kill(rock);
        }

        // docs/systems/triggers.md 1-4: doors are live props, not baked, so they can open.
        public void OpenDoor(Hex h)
        {
            Board.Open(h);
            if (doors.TryGetValue(h, out var door)) { Kill(door); doors.Remove(h); }
            Regrid();
        }

        // docs/content/units.md 5: a lamp looks like a small brazier; a mound like the low-wall gap.
        readonly Dictionary<Hex, GameObject> traps = new Dictionary<Hex, GameObject>();
        readonly HashSet<Hex> sprung = new HashSet<Hex>();

        public void ShowTraps(IEnumerable<Hex> at)
        {
            var now = new HashSet<Hex>(at);
            foreach (var h in traps.Keys.Where(h => !now.Contains(h)).ToList()) { Kill(traps[h]); traps.Remove(h); sprung.Remove(h); }
            if (art.trap == null) return;
            foreach (var h in now.Where(h => !traps.ContainsKey(h)))
            {
                var spot = OnHologram(HexToWorld(h), 0.02f);
                var trap = traps[h] = Prop(art.trap, transform, spot, 1f, 0f);
                CenterOnTile(trap.transform, spot);
                var spikes = Spikes(trap);
                if (spikes != null) spikes.position -= Vector3.up * Height(spikes);
            }
        }

        static Transform Spikes(GameObject trap) => trap.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.Contains("Spikes"));

        public void SpringTrap(Vector3 near)
        {
            foreach (var kv in traps)
            {
                var d = HexToWorld(kv.Key) - near;
                if (kv.Value == null || d.x * d.x + d.z * d.z > art.hexSize * art.hexSize * 0.25f || !sprung.Add(kv.Key)) continue;
                var spikes = Spikes(kv.Value);
                if (spikes != null) StartCoroutine(Pop(spikes, Height(spikes)));
            }
        }

        static float Height(Transform t) => Drawn(t, out var b) ? b.size.y : 0f;

        static IEnumerator Pop(Transform spikes, float rise)
        {
            var down = spikes.position;
            for (var t = 0f; t < 0.2f && spikes != null; t += Time.deltaTime)
            {
                var k = t < 0.08f ? t / 0.08f * 1.3f : Mathf.Lerp(1.3f, 1f, (t - 0.08f) / 0.12f);
                spikes.position = down + Vector3.up * rise * k;
                yield return null;
            }
            if (spikes != null) spikes.position = down + Vector3.up * rise;
        }

        public void PlaceLamp(Hex h, int radius)
        {
            Board.SetLamp(h, radius);
            var top = Stand(h);
            var lamp = new GameObject($"Lamp {h}");
            lamp.transform.SetParent(transform, false);
            lamp.transform.position = top;
            if (art.brazier != null) Prop(art.brazier, lamp.transform, top, 0.6f, 0f);
            if (art.fire != null) Prop(art.fire, lamp.transform, top + Vector3.up * art.hexSize * 0.4f, 0f, 0f);
            if (art.embers != null) Prop(art.embers, lamp.transform, top + Vector3.up * art.hexSize * 0.5f, 0f, 0f);
            AddLight(lamp.transform, top + Vector3.up * art.hexSize * 1.2f, LightType.Point, art.torchLight, 5f, art.hexSize * (3f + radius));
            Relight();
        }

        public void HeapMound(Hex h)
        {
            if (Board.At(h) == Terrain.Rough)
            {
                var rough = transform.Find($"Tile {h} Rough");
                if (rough != null) Kill(rough.gameObject);
            }
            Board.Heap(h);
            var mound = new GameObject($"Mound {h}");
            mound.transform.SetParent(transform, false);
            mound.transform.position = Stand(h);
            if (art.mound != null) Pile(art.mound, mound.transform, new Vector3(1.25f, 0.62f, 1.45f), -15f, -0.09f);
            else Shape(mound, PrimitiveType.Sphere, new Vector3(1.25f, 0.5f, 1.45f), new Color(0.42f, 0.27f, 0.16f));
            Regrid();
        }

        // Keep the visible footprint and height independent of the source model's pivot and aspect ratio.
        void Pile(GameObject prefab, Transform tile, Vector3 size, float yaw, float lift)
        {
            var model = Prop(prefab, tile, tile.position, 0f, 0f);
            if (!Drawn(model.transform, out var bounds)) return;
            var s = bounds.size;
            if (Mathf.Min(s.x, s.y, s.z) <= 0f) return;
            model.transform.localScale = Vector3.Scale(model.transform.localScale, new Vector3(size.x / s.x, size.y / s.y, size.z / s.z)) * art.hexSize;
            CenterOnTile(model.transform, tile.position);
            Drawn(model.transform, out bounds);
            model.transform.position += Vector3.up * (tile.position.y + lift * art.hexSize - bounds.min.y);
            model.transform.RotateAround(tile.position, Vector3.up, yaw);
            RemoveColliders(model);
        }

        // In cell radii; a unit stands 1.5 tall (stage-dressing.md 5-1), so a wall tops its head and a gap sits between knee and waist.
        public const float PillarWidth = 0.96f, WallHeight = 1.8f, GapHeight = 0.6f;

        static Mesh pillarMesh;

        // A flat-top hexagonal prism of radius 1 and height 1 standing on y = 0, flat shaded, no bottom.
        public static Mesh HexPillar()
        {
            if (pillarMesh != null) return pillarMesh;
            var v = new List<Vector3>();
            var t = new List<int>();
            for (var i = 0; i < 6; i++)
            {
                Vector3 a = HexLines.Corner(Vector3.zero, 1f, i), b = HexLines.Corner(Vector3.zero, 1f, i + 1);
                var n = v.Count;
                v.AddRange(new[] { a, b, b + Vector3.up, a + Vector3.up, Vector3.up, a + Vector3.up, b + Vector3.up });
                t.AddRange(new[] { n, n + 2, n + 1, n, n + 3, n + 2, n + 4, n + 6, n + 5 });
            }
            pillarMesh = new Mesh { name = "HexPillar" };
            pillarMesh.SetVertices(v);
            pillarMesh.SetTriangles(t, 0);
            pillarMesh.RecalculateNormals();
            pillarMesh.RecalculateBounds();
            return pillarMesh;
        }

        static GameObject Pillar(string name, Transform parent, Vector3 at, float width, float height, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localScale = new Vector3(width, height, width);
            go.AddComponent<MeshFilter>().sharedMesh = HexPillar();
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        public static GameObject BuildDressing(ArtCatalog art, Stage stage)
        {
            var board = new Board(stage.Map);
            var theme = art.DressingTheme(stage.Id);
            var s = art.hexSize;
            var root = new GameObject(stage.Id);
            var look = root.AddComponent<StageDressing>();
            look.stageId = stage.Id;
            if (theme != null) { look.ambient = theme.ambient; look.fog = theme.fog; }
            var props = new GameObject("Props").transform;
            // Sideways the ring runs twice as far, so 21:9 shows world past the HUD too.
            const int Ring = 4, RingX = 8;
            props.SetParent(root.transform, false);

            if (theme != null && theme.bareFloor != null)
            {
                var first = Local(new Hex(0, 0), s);
                var last = Local(new Hex(board.Cols - 1, board.Rows - 1), s);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Kill(floor.GetComponent<Collider>());
                floor.name = "Floor";
                floor.transform.SetParent(root.transform, false);
                // Top face at TileTop, where Height() stands units when there is no Terrain.
                floor.transform.localPosition = new Vector3((first.x + last.x) * 0.5f, art.tileHeight - 0.25f, (first.z + last.z) * 0.5f);
                floor.transform.localScale = new Vector3(160f, 0.5f, 140f);
                floor.GetComponent<MeshRenderer>().sharedMaterial = theme.bareFloor;
                // stage-dressing.md 6-6: a wall cell is a pillar taller than a unit, a gap cell one a unit sees and shoots over. Wall cells off the road stay bare; tile props are live (BuildTile).
                foreach (var h in board.Cells.Where(h => (board.At(h) == Terrain.Rock || board.At(h) == Terrain.Gap) && !IsDoor(stage, h) && board.Neighbors(h).Any(n => board.At(n) != Terrain.Rock && board.At(n) != Terrain.Gap)))
                {
                    var wall = board.At(h) == Terrain.Rock;
                    Pillar((wall ? "Wall " : "Gap ") + h.Col + "," + h.Row, props, Local(h, s) + Vector3.up * art.tileHeight, PillarWidth * s, (wall ? WallHeight : GapHeight) * s, wall ? theme.pillar : theme.lowPillar);
                }
                // Where the road runs along the board's west, east or north edge there is no cell to carry a wall: one more ring of pillars closes it. The south edge stays open toward the camera (stage-dressing.md 1-5).
                var road = board.Cells.Where(h => board.At(h) != Terrain.Rock && board.At(h) != Terrain.Gap).ToList();
                for (var r = -1; r < board.Rows; r++)
                    for (var c = -1; c <= board.Cols; c++)
                    {
                        var h = new Hex(c, r);
                        if (!board.InBounds(h) && road.Any(w => Hex.Distance(w, h) == 1))
                            Pillar("Edge " + c + "," + r, props, Local(h, s) + Vector3.up * art.tileHeight, PillarWidth * s, WallHeight * s, theme.pillar);
                    }
                return root;
            }

            var themed = theme != null && theme.blockers != null && theme.blockers.Length > 0;
            var blockers = themed ? theme.blockers : art.rockProps;
            for (var r = 0; r < board.Rows; r++)
                for (var c = 0; c < board.Cols; c++)
                {
                    var h = new Hex(c, r);
                    if (board.At(h) == Terrain.Gap && Look(stage, theme, h) == GapLook.LowWall)
                    {
                        var low = theme != null && theme.lowWalls != null && theme.lowWalls.Length > 0 ? theme.lowWalls : art.lowWallProps;
                        // Kept under unit height so the cell reads as something a shot clears.
                        if (low != null && low.Length > 0) Place(low[(c * 7 + r * 13) % low.Length], props, Local(h, s) + Vector3.up * art.tileHeight, 1.6f * s, (c + r) % 2 * 180f, 0.6f * s, true);
                        continue;
                    }
                    if (board.At(h) != Terrain.Rock || blockers == null || blockers.Length == 0 || IsDoor(stage, h)) continue;
                    var yaw = themed && theme.alignBlockers ? (c + r) % 2 * 180f : (c * 53 + r * 97) % 360;
                    Place(blockers[(c * 7 + r * 13) % blockers.Length], props, Local(h, s) + Vector3.up * art.tileHeight, (themed ? theme.blockerWidth : 1.5f) * s, yaw, (themed ? 1.3f : 99f) * s, themed && theme.alignBlockers);
                }

            if (theme == null) return root;
            var lift = Vector3.up * art.tileHeight * 0.5f;
            for (var r = -Ring; r < board.Rows + Ring; r++)
                for (var c = -RingX; c < board.Cols + RingX; c++)
                {
                    if (c >= 0 && c < board.Cols && r >= 0 && r < board.Rows) continue;
                    var h = Hash(c, r);
                    var away = Mathf.Max(c < 0 ? -c : c - board.Cols + 1, r < 0 ? -r : r - board.Rows + 1);
                    var south = r >= board.Rows;
                    var jitter = new Vector3((h % 7 - 3) * 0.08f, 0f, (h / 7 % 7 - 3) * 0.08f) * s;
                    var at = Local(new Hex(c, r), s) + lift + jitter;
                    var tallOk = !south && (r < 0 || away >= 2) && theme.border != null && theme.border.Length > 0;
                    if (tallOk && h % 100 < 40)
                    {
                        var width = r <= -Ring + 1 ? 3f + h % 3 * 0.5f : 1.4f + h % 7 * 0.2f;
                        Place(theme.border[h / 100 % theme.border.Length], props, at, width * s, h % 360, (r <= -Ring + 1 ? 6f : 3.5f) * s);
                    }
                    else if (theme.scatter != null && theme.scatter.Length > 0 && h % 100 >= 40 && h % 100 < 70)
                        Place(theme.scatter[h / 100 % theme.scatter.Length], props, at, (0.35f + h % 4 * 0.07f) * s, h % 360, 0.5f * s);
                }
            return root;
        }

        public static GapLook Look(Stage stage, BoardTheme theme, Hex h)
        {
            var ch = stage.Looks.Length > h.Row && stage.Looks[h.Row].Length > h.Col ? stage.Looks[h.Row][h.Col] : '.';
            return ch == '~' ? GapLook.Water : ch == '_' ? GapLook.Pit : ch == '=' ? GapLook.LowWall : ch == '-' ? GapLook.Flat : theme != null ? theme.gap : GapLook.Pit;
        }

        public void Clear()
        {
            for (var i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                child.transform.SetParent(null, false);
                Kill(child);
            }
            // Without this LateUpdate keeps fitting viewCamera to a board that is gone.
            Board = null;
            Stage = null;
            carried.Clear();
            doors.Clear();
            used.Clear();
            traps.Clear();
            sprung.Clear();
            Ground = null;
            RenderSettings.fog = false;
        }

        internal static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void BuildTile(Hex h)
        {
            var terrain = Board.At(h);
            var tile = new GameObject($"Tile {h} {terrain}");
            tile.transform.SetParent(transform, false);
            var top = Stand(h);
            tile.transform.position = top;
            if (IsDoor(Stage, h) && art.rockProps != null && art.rockProps.Length > 0)
            {
                Prop(art.rockProps[0], tile.transform, top, 1.2f, 0f);
                doors[h] = tile;
                return;
            }
            // docs/systems/boss-gimmicks.md 4: turned earth, and a stone at the far edge so whoever shuts the grave stands in front of it.
            if (art.grave != null && Stage.Boss.Graves.Contains(h))
            {
                if (art.mound != null) Pile(art.mound, tile.transform, new Vector3(1.05f, 0.14f, 1.3f), 0f, 0.01f);
                Prop(art.grave, tile.transform, top + Vector3.forward * art.hexSize * 0.6f, 1.4f, 0f, 1.6f);
            }
            switch (terrain)
            {
                case Terrain.Rough:
                    // Landings rise 0.037 above Stand, just below the unit ring at 0.05.
                    if (art.gravel != null) Pile(art.gravel, tile.transform, new Vector3(1.25f, 0.012f, 1.05f), 0f, 0.036f);
                    break;
                // props.md 7-1: theme props or fallback shapes, sizes in cell radii.
                case Terrain.Tower:
                    var tower = art.DressingTheme(Stage.Id)?.tower;
                    if (tower == null) Shape(tile, PrimitiveType.Cylinder, new Vector3(1.5f, 0.05f, 1.5f), new Color(0.85f, 0.85f, 0.8f));
                    // The scaffold's pole tips stand 0.15 above its planks; its legs sink into the ground.
                    else TileProp(tower, tile.transform, 1.25f, 0.15f);
                    break;
                case Terrain.Brazier: if (art.brazier != null) Prop(art.brazier, tile.transform, top, 0.9f, 0f); break;
                case Terrain.Boulder:
                    var boulder = art.DressingTheme(Stage.Id)?.boulder;
                    if (boulder == null) Shape(tile, PrimitiveType.Sphere, Vector3.one * 1.2f, new Color(0.5f, 0.5f, 0.52f));
                    else TileProp(boulder, tile.transform, 1.2f);
                    break;
                case Terrain.Keg:
                    var keg = art.DressingTheme(Stage.Id)?.keg;
                    if (keg == null) Shape(tile, PrimitiveType.Cylinder, new Vector3(0.75f, 0.45f, 0.75f), new Color(0.7f, 0.25f, 0.15f));
                    // Red stain distinguishes interactive kegs from the dark wood of scenery barrels.
                    else TileProp(keg, tile.transform, 0.75f, tint: new Color(1.95f, 0.58f, 0.5f));
                    break;
                case Terrain.Fence:
                    var fence = art.DressingTheme(Stage.Id)?.fence;
                    if (fence == null) Shape(tile, PrimitiveType.Cylinder, new Vector3(1.25f, 0.35f, 1.25f), new Color(0.55f, 0.4f, 0.22f));
                    else
                    {
                        Pile(fence, tile.transform, new Vector3(1.4f, 0.44f, 1.0f), -20f, -0.03f);
                        Pile(fence, tile.transform, new Vector3(1.35f, 0.42f, 0.86f), 70f, 0.29f);
                    }
                    break;
                case Terrain.Torch:
                    if (art.brazier != null) Prop(art.brazier, tile.transform, top, 0.9f, 0f);
                    if (art.fire != null) Prop(art.fire, tile.transform, top + Vector3.up * art.hexSize * 0.55f, 0f, 0f);
                    if (art.embers != null) Prop(art.embers, tile.transform, top + Vector3.up * art.hexSize * 0.7f, 0f, 0f);
                    // ponytail: guessed distances (full volume within 6 hexes, silent past 25); retune once the battle camera's height is heard.
                    Sound.Loop(tile, s => s.brazier, art.hexSize * 6f, art.hexSize * 25f);
                    AddLight(tile.transform, top + Vector3.up * art.hexSize * 1.2f, LightType.Point, art.torchLight, 5f, art.hexSize * 4f);
                    break;
                case Terrain.Sun:
                    // battle-terrain.md 3-1: a narrow spot from high above whose hard-edged disc covers just this cell.
                    const float sunHeight = 6f, sunDisc = 0.95f;
                    var sun = AddLight(tile.transform, top + Vector3.up * art.hexSize * sunHeight, LightType.Spot, art.sunLight, 40f, art.hexSize * (sunHeight + 2f));
                    sun.transform.rotation = Quaternion.LookRotation(Vector3.down);
                    sun.spotAngle = 2f * Mathf.Atan(sunDisc / sunHeight) * Mathf.Rad2Deg;
                    sun.innerSpotAngle = sun.spotAngle * 0.85f;
                    sun.shadows = LightShadows.Soft;
                    SunBeam(tile.transform, top, sunHeight, sunDisc);
                    break;
            }
        }

        // Keep the tile itself at Stand(h) for movement and Roll. Sink thick decks below the unit's feet.
        void TileProp(GameObject prefab, Transform tile, float width, float maxRise = float.PositiveInfinity, Color? tint = null)
        {
            var model = Prop(prefab, tile, tile.position, width, 0f);
            if (tint.HasValue)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", tint.Value);
                foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>()) renderer.SetPropertyBlock(block);
            }
            if (Drawn(model.transform, out var b))
            {
                var baseY = Mathf.Max(b.min.y, b.max.y - maxRise * art.hexSize);
                model.transform.position += tile.position - new Vector3(b.center.x, baseY, b.center.z);
            }
            RemoveColliders(model);
        }

        static void RemoveColliders(GameObject model)
        {
            foreach (var collider in model.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
                Kill(collider);
            }
        }

        void Shape(GameObject tile, PrimitiveType type, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            Kill(go.GetComponent<Collider>());
            go.transform.SetParent(tile.transform, false);
            go.transform.localScale = size * art.hexSize;
            go.transform.localPosition = Vector3.up * go.GetComponent<MeshRenderer>().bounds.extents.y;
            var mr = go.GetComponent<MeshRenderer>();
            var pillar = art.DressingTheme(Stage.Id)?.pillar;
            if (pillar != null) mr.sharedMaterial = pillar;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", color);
            mr.SetPropertyBlock(tint);
        }

        // battle-terrain.md 3-1: a see-through cone along the spot, brightest a third of the way down, with dust drifting in it.
        void SunBeam(Transform parent, Vector3 ground, float height, float disc)
        {
            const int sides = 24;
            float[] at = { 1f, 0.7f, 0f }, alpha = { 0f, 1f, 0.55f };
            if (art.lightBeam != null)
            {
                var verts = new List<Vector3>(); var normals = new List<Vector3>(); var colors = new List<Color>(); var tris = new List<int>();
                var slope = disc / height;
                for (var ring = 0; ring < at.Length; ring++)
                    for (var i = 0; i <= sides; i++)
                    {
                        var a = i * Mathf.PI * 2f / sides;
                        var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        var h = at[ring] * height;
                        verts.Add((dir * (disc - h * slope + 0.12f) + Vector3.up * h) * art.hexSize);
                        normals.Add((dir + Vector3.up * slope).normalized);
                        colors.Add(new Color(1f, 1f, 1f, alpha[ring]));
                    }
                for (var ring = 0; ring + 1 < at.Length; ring++)
                    for (var i = 0; i < sides; i++)
                    {
                        int a = ring * (sides + 1) + i, b = a + sides + 1;
                        tris.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                    }
                var mesh = new Mesh { name = "Sun Beam" };
                mesh.SetVertices(verts); mesh.SetNormals(normals); mesh.SetColors(colors); mesh.SetTriangles(tris, 0);
                var go = new GameObject("Sun Beam");
                go.transform.SetParent(parent, false);
                go.transform.position = ground;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = new Material(art.lightBeam) { color = new Color(art.sunLight.r, art.sunLight.g, art.sunLight.b, 0.35f) };
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            if (art.dust == null) return;
            // The pack's dust fills a 10x10x30 box at 100 a second with motes ~0.01 wide; squeezed into the beam and 5x larger they read from the battle camera.
            var dust = Prop(art.dust, parent, ground + Vector3.up * art.hexSize * height * 0.4f, 0f, 0f);
            foreach (var ps in dust.GetComponentsInChildren<ParticleSystem>())
            {
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.rotation = new Vector3(90f, 0f, 0f);
                shape.position = Vector3.zero;
                shape.scale = Vector3.one;
                shape.angle = 0f;
                shape.radius = art.hexSize * disc * 0.6f;
                shape.length = art.hexSize * height * 0.4f;
                var emission = ps.emission;
                emission.rateOverTime = 8f;
                var main = ps.main;
                main.maxParticles = 40;
                main.startSizeMultiplier = 5f;
            }
        }

        // fitWidth 0 keeps the prefab's own scale (used for particle FX whose bounds are meaningless).
        // stretch: a wall piece keeps its length along the row (x) while the height cap squashes only y and z, so walls stay walls instead of shrinking to stubs.
        GameObject Prop(GameObject prefab, Transform parent, Vector3 at, float fitWidth, float yaw, float maxHeight = 99f, bool stretch = false) =>
            Place(prefab, parent, at, fitWidth * art.hexSize, yaw, maxHeight * art.hexSize, stretch);

        // Shared with CampaignMapView (campaign-map.md 2-5): sizes are in world units.
        internal static GameObject Place(GameObject prefab, Transform parent, Vector3 at, float fitWidth, float yaw, float maxHeight = 99f, bool stretch = false)
        {
            var go = Spawn(prefab, parent);
            go.name = prefab.name;
            go.transform.position = at;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (fitWidth <= 0f || !Drawn(go.transform, out var b)) return go;
            var size = Mathf.Max(b.size.x, b.size.z);
            if (size <= 0.001f) return go;
            var byWidth = fitWidth / size;
            var byHeight = b.size.y > 0.001f ? maxHeight / b.size.y : float.MaxValue;
            var k = Mathf.Min(byWidth, byHeight);
            go.transform.localScale = Vector3.Scale(go.transform.localScale, stretch && b.size.x > 0.001f ? new Vector3(fitWidth / b.size.x, k, k) : Vector3.one * k);
            return go;
        }

        // Dark Fortress traps and barricades pivot on an edge. Keep the prefab's authored ground height.
        static void CenterOnTile(Transform prop, Vector3 at)
        {
            if (Drawn(prop, out var b)) prop.position += new Vector3(at.x - b.center.x, 0f, at.z - b.center.z);
        }

        // World bounds of every renderer under root; false when it draws nothing.
        internal static bool Drawn(Transform root, out Bounds b)
        {
            var rs = root.GetComponentsInChildren<Renderer>();
            b = rs.Length > 0 ? rs[0].bounds : default;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return rs.Length > 0;
        }

        // Out of play mode (baking) keep the prefab link, so a baked stage or map can swap or update a prop later.
        static GameObject Spawn(GameObject prefab, Transform parent)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying && UnityEditor.PrefabUtility.IsPartOfPrefabAsset(prefab) && UnityEditor.PrefabUtility.InstantiatePrefab(prefab, parent) is GameObject linked) return linked;
#endif
            return Instantiate(prefab, parent);
        }

        internal static Light AddLight(Transform parent, Vector3 at, LightType type, Color color, float intensity, float range)
        {
            var go = new GameObject(type + " Light");
            go.transform.SetParent(parent, false);
            go.transform.position = at;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            return l;
        }

        // battle-camera.md 1-1: a board longer than a screen is not fitted whole. The fit frames this many rows around the deployment zone and the player pans along the rest.
        public const int ViewRows = 10, WholeRows = 12;

        // How far the player may pull back, as a multiple of the fitted distance: far enough to see the whole board.
        public float FarDistance { get; private set; } = 1f;

        void FitCamera()
        {
            if (viewCamera == null || Board == null) return;
            var pitch = 55f;
            var rot = Quaternion.Euler(pitch, 0f, 0f);
            viewCamera.transform.rotation = rot;
            fittedAspect = viewCamera.aspect;
            fittedFrame = frame;
            // Shift the projection so the camera axis lands on the frame's centre. The axis lands at NDC -p[0,2], hence the minus.
            viewCamera.ResetProjectionMatrix();
            var p = viewCamera.projectionMatrix;
            p[0, 2] = -2f * (frame.center.x - 0.5f);
            p[1, 2] = -2f * (frame.center.y - 0.5f);
            viewCamera.projectionMatrix = p;

            var cells = Board.Cells.ToList();
            var distance = Fit(cells, rot, out var center);
            FarDistance = 1f;
            if (Board.Rows > WholeRows)
            {
                var deploy = cells.Where(h => Board.At(h) == Terrain.Deploy).Select(h => h.Row).DefaultIfEmpty(Board.Rows - 1).ToList();
                var top = Mathf.Clamp(Mathf.RoundToInt((deploy.Min() + deploy.Max() - ViewRows + 1) * 0.5f), 0, Board.Rows - ViewRows);
                var near = Fit(cells.Where(h => h.Row >= top && h.Row < top + ViewRows).ToList(), rot, out center);
                FarDistance = distance / near;
                distance = near;
            }
            BasePosition = viewCamera.transform.position;
            BaseLook = center;
            RenderSettings.fogStartDistance = distance * 1.1f;
            RenderSettings.fogEndDistance = distance * 2.4f * FarDistance;
        }

        // Leaves the camera at the nearest distance where every corner of the cells is inside the frame, looking at center.
        float Fit(List<Hex> cells, Quaternion rot, out Vector3 center)
        {
            var a = HexToWorld(new Hex(cells.Min(h => h.Col), cells.Min(h => h.Row)));
            var b = HexToWorld(new Hex(cells.Max(h => h.Col), cells.Max(h => h.Row)));
            center = (a + b) * 0.5f + Vector3.back * art.hexSize * 0.6f;
            var corners = cells.SelectMany(c => Enumerable.Range(0, 6).Select(i => HexLines.Corner(HexToWorld(c), art.hexSize, i))).ToArray();
            var depth = Mathf.Abs(b.z - a.z) + art.hexSize * 2f;
            var distance = 0f;
            for (var pass = 0; ; pass++)
            {
                // Start too close and back off in small steps, so the fit ends where the first cell corner touches the frame.
                distance = Vector3.Distance(a, b) * 0.3f;
                for (var i = 0; i < 300; i++)
                {
                    viewCamera.transform.position = center - rot * Vector3.forward * distance;
                    if (System.Array.TrueForAll(corners, c => frame.Contains(viewCamera.WorldToViewportPoint(c)))) break;
                    distance *= 1.01f;
                }
                if (pass == 3) break;
                // Perspective draws the near rows larger, so the fitted board sits off the frame's centre: slide the look point to even the gaps and fit again.
                float lo = 1f, hi = 0f;
                foreach (var c in corners) { var y = viewCamera.WorldToViewportPoint(c).y; lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
                center.z += ((lo + hi) * 0.5f - frame.center.y) / Mathf.Max(0.01f, hi - lo) * depth;
            }
            return distance;
        }
    }
}
