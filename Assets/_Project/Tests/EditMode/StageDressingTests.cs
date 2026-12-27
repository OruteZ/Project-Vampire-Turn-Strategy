using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VampireSpawn.Core;
using VampireSpawn.Game;
using Terrain = VampireSpawn.Core.Terrain;

namespace VampireSpawn.Tests
{
    // docs/art/stage-dressing.md 4-8: hand-edited dressing prefabs still keep props off walkable cells and on every rock cell.
    public class StageDressingTests
    {
        static IEnumerable<int> StageIndexes() => Enumerable.Range(0, GameData.Stages.Length);

        [TestCaseSource(nameof(StageIndexes))]
        public void TheStagePrefabKeepsWalkableCellsClearAndCoversRock(int i)
        {
            var stage = GameData.Stages[i];
            var art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
            var s = art.hexSize;
            if (art.DressingTheme(stage.Id)?.bareFloor != null)
            {
                // stage-dressing.md 6-6, 6-7: a bare stage is built from its data; its only props are the pillars, one on every wall or gap cell beside the road and one ring outside the board.
                var built = BoardView.BuildDressing(art, stage);
                try
                {
                    Assert.IsNotNull(built.transform.Find("Floor"), stage.Id + " bare floor (stage-dressing.md 6)");
                    var pillars = built.transform.Find("Props");
                    var bare = new Board(stage.Map);
                    bool Open(Hex h) => bare.At(h) != Terrain.Rock && bare.At(h) != Terrain.Gap;
                    foreach (var h in bare.Cells)
                    {
                        var at = BoardView.Local(h, s);
                        var on = pillars.Cast<Transform>().FirstOrDefault(p => (new Vector2(p.localPosition.x, p.localPosition.z) - new Vector2(at.x, at.z)).magnitude < 0.5f * s);
                        var blocked = !Open(h) && !stage.Doors.Any(d => d.Hexes.Contains(h)) && bare.Neighbors(h).Any(Open);
                        Assert.AreEqual(blocked, on != null, stage.Id + " pillar on " + h);
                        if (on != null) Assert.AreEqual((bare.At(h) == Terrain.Rock ? BoardView.WallHeight : BoardView.GapHeight) * s, on.localScale.y, 0.001f, stage.Id + " pillar height " + h);
                    }
                }
                finally { Object.DestroyImmediate(built); }
                return;
            }
            var prefab = art.Dressing(stage.Id);
            Assert.IsNotNull(prefab, stage.Id + " in ArtCatalog.stageDressings");
            Assert.AreEqual(stage.Id, prefab.GetComponent<StageDressing>()?.stageId, stage.Id + " StageDressing.stageId");
            var props = prefab.transform.Find("Props");
            Assert.IsNotNull(props, stage.Id + " Props");
            var ground = prefab.GetComponentInChildren<UnityEngine.Terrain>();
            Assert.IsNotNull(ground, stage.Id + " Terrain (battle-terrain.md 5)");
            Assert.AreEqual(ground.terrainData, ground.GetComponent<TerrainCollider>()?.terrainData, stage.Id + " TerrainCollider uses the same data");
            float Height(Vector3 local) => ground.terrainData.GetInterpolatedHeight((local.x - ground.transform.localPosition.x) / ground.terrainData.size.x, (local.z - ground.transform.localPosition.z) / ground.terrainData.size.z) + ground.transform.localPosition.y;
            foreach (Transform p in props) Assert.LessOrEqual(p.localPosition.y, Height(p.localPosition) + 0.05f, stage.Id + " " + p.name + " floats above the terrain");
            var board = new Board(stage.Map);
            var spots = props.Cast<Transform>().Select(p => new Vector2(p.localPosition.x, p.localPosition.z)).ToList();
            var footprints = props.Cast<Transform>().Select(p => Footprint(props, p)).ToList();
            for (var r = 0; r < board.Rows; r++)
                for (var c = 0; c < board.Cols; c++)
                {
                    var h = new Hex(c, r);
                    var at = BoardView.Local(h, s);
                    var near = spots.Select(p => (p - new Vector2(at.x, at.z)).magnitude).DefaultIfEmpty(float.MaxValue).Min();
                    var t = board.At(h);
                    var door = stage.Doors.Any(d => d.Hexes.Contains(h));
                    if (t == Terrain.Rock && !door) Assert.IsTrue(near < 0.5f * s || footprints.Any(f => f.Contains(new Vector2(at.x, at.z))), stage.Id + " prop on rock " + h);
                    var look = t == Terrain.Gap ? BoardView.Look(stage, art.DressingTheme(stage.Id), h) : (GapLook?)null;
                    if (look == GapLook.LowWall) Assert.Less(near, 0.5f * s, stage.Id + " low wall on gap " + h + " (stage-dressing.md 8)");
                    if (look == GapLook.Flat) Assert.Greater(near, 0.9f * s, stage.Id + " prop on flat gap " + h);
                    if (look == GapLook.Pit)
                    {
                        Assert.Greater(near, 0.9f * s, stage.Id + " prop on void " + h);
                        Assert.Less(Height(at), -1f, stage.Id + " void " + h + " is a pit");
                    }
                    else if (door) Assert.Greater(near, 0.9f * s, stage.Id + " door " + h + " is a live prop, not baked (triggers.md 1-4)");
                    else if (board.Walkable(h))
                    {
                        Assert.Greater(near, 0.9f * s, stage.Id + " prop stands on walkable " + h);
                        Assert.That(Height(at), Is.InRange(-0.3f, 0.3f), stage.Id + " walkable " + h + " height (battle-terrain.md 1-4)");
                    }
                }
        }

        // One big building may cover several rock cells (stage-dressing.md 4-8): its mesh footprint, 0.3 in from the edge, counts.
        static Rect Footprint(Transform props, Transform p)
        {
            var min = new Vector2(float.MaxValue, float.MaxValue); var max = -min;
            foreach (var mf in p.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var m = props.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var b = mf.sharedMesh.bounds;
                for (var k = 0; k < 8; k++)
                {
                    var q = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1)));
                    min = Vector2.Min(min, new Vector2(q.x, q.z)); max = Vector2.Max(max, new Vector2(q.x, q.z));
                }
            }
            return max.x - min.x < 0.6f || max.y - min.y < 0.6f ? Rect.zero : Rect.MinMaxRect(min.x + 0.3f, min.y + 0.3f, max.x - 0.3f, max.y - 0.3f);
        }

        [TestCase("s1"), TestCase("s2"), TestCase("s3"), TestCase("s4"), TestCase("s5"), TestCase("s6")]
        [TestCase("s7"), TestCase("s8"), TestCase("s9"), TestCase("s10")]
        [TestCase("s11"), TestCase("s12"), TestCase("s13"), TestCase("s14"), TestCase("s15")]
        [TestCase("s16"), TestCase("s17"), TestCase("s18"), TestCase("s19"), TestCase("s20")]
        public void GroundKeepsBothLayersAndPavingSitsBelowTheGrid(string id)
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
            var dressing = art.Dressing(id);
            var ground = dressing.GetComponentInChildren<UnityEngine.Terrain>();
            var data = ground.terrainData;
            var stoneFloor = id is "s9" or "s14" or "s15" or "s16" or "s17" or "s18" or "s19" or "s20";
            CollectionAssert.AreEquivalent(new[] { stoneFloor ? "Stone" : "Grass", "VillageEarth" }, data.terrainLayers.Select(l => l.name));
            Assert.IsTrue(data.terrainLayers.All(l => l.diffuseTexture != null));
            var weights = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
            for (int layer = 0; layer < data.alphamapLayers; layer++)
            {
                bool painted = false;
                for (int z = 0; !painted && z < data.alphamapHeight; z += 4)
                    for (int x = 0; !painted && x < data.alphamapWidth; x += 4)
                        painted = weights[z, x, layer] > 0.5f;
                Assert.IsTrue(painted, id + " missing paint for " + data.terrainLayers[layer].name);
            }
            if (id == "s4") return; // The mountain trail is unpaved.
            var roads = dressing.transform.Find("Roads");
            Assert.IsNotNull(roads);
            Assert.IsEmpty(roads.GetComponentsInChildren<Collider>(true));
            // River and moat crossings include raised bridge rails.
            var paving = roads.GetComponentsInChildren<MeshRenderer>()
                .Where(r => (id != "s2" && id != "s10") || r.name.StartsWith("SM_Prop_Path_Brick_Group")).ToArray();
            Assert.IsNotEmpty(paving);
            foreach (var stone in paving)
            {
                var local = ground.transform.InverseTransformPoint(stone.bounds.center);
                var y = ground.transform.position.y + data.GetInterpolatedHeight(local.x / data.size.x, local.z / data.size.z);
                Assert.Greater(stone.bounds.max.y, y, stone.name);
                Assert.Less(stone.bounds.max.y, BoardView.HologramRise, stone.name);
                // The side marker sits closer to the terrain than the hex overlay.
                if (int.Parse(id.Substring(1)) >= 11)
                    Assert.Less(stone.bounds.max.y - y, UnitView.RingLift, id + " covers a unit ring: " + stone.name);
            }
        }

        [TestCase("s1"), TestCase("s2"), TestCase("s3"), TestCase("s4"), TestCase("s5"), TestCase("s6")]
        [TestCase("s7"), TestCase("s8"), TestCase("s9"), TestCase("s10")]
        [TestCase("s11"), TestCase("s12"), TestCase("s13"), TestCase("s14"), TestCase("s15")]
        [TestCase("s16"), TestCase("s17"), TestCase("s18"), TestCase("s19"), TestCase("s20")]
        public void WallsStandAboveUnitsAndGapsStayLow(string id)
        {
            var stage = GameData.Stages.Single(s => s.Id == id);
            var art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
            var theme = art.DressingTheme(stage.Id);
            var go = new GameObject("ObstacleTest");
            try
            {
                var view = go.AddComponent<BoardView>();
                view.art = art;
                view.Show(stage);
                Assert.IsNotNull(view.Ground);
                var props = go.transform.Find("Dressing/Props").Cast<Transform>().ToArray();
                var board = view.Board;
                bool Street(Hex h) => board.At(h) != Terrain.Rock && board.At(h) != Terrain.Gap;
                foreach (var h in board.Cells.Where(h => !Street(h) && board.Neighbors(h).Any(Street)))
                {
                    var at = view.Stand(h);
                    if (board.At(h) == Terrain.Gap && BoardView.Look(stage, theme, h) == GapLook.Water)
                    {
                        var water = go.transform.Find("Dressing/Water");
                        Assert.IsNotNull(water);
                        // A pedestal rises out of the water (docs/systems/triggers.md 2).
                        if (stage.Enemies.Any(e => e.Col == h.Col && e.Row == h.Row)) Assert.Greater(at.y, water.position.y, "Pedestal under water " + h);
                        else Assert.Less(at.y, water.position.y, "Riverbed above water " + h);
                        continue;
                    }
                    var prop = props.FirstOrDefault(p => Vector3.ProjectOnPlane(p.position - at, Vector3.up).magnitude < 0.5f * art.hexSize);
                    Assert.IsNotNull(prop, "Missing obstacle at " + h);
                    var height = (prop.GetComponentsInChildren<MeshRenderer>().Max(r => r.bounds.max.y) - at.y) / art.hexSize;
                    if (board.At(h) == Terrain.Rock) Assert.Greater(height, art.unitHeight, "Wall " + h);
                    else
                    {
                        Assert.AreEqual(GapLook.LowWall, BoardView.Look(stage, theme, h));
                        Assert.That(height, Is.InRange(0.1f, BoardView.GapHeight), "Gap " + h);
                    }
                }

                foreach (var h in board.Cells.Where(h => board.At(h) == Terrain.Fence).ToList())
                {
                    var fence = go.transform.Find($"Tile {h} Fence").Find(theme.fence.name);
                    Assert.IsNotNull(fence);
                    var layers = fence.parent.Cast<Transform>().Where(t => t.name == theme.fence.name).ToArray();
                    Assert.AreEqual(2, layers.Length);
                    Assert.AreEqual(90f, Quaternion.Angle(layers[0].rotation, layers[1].rotation), 0.01f);
                    Assert.IsEmpty(fence.parent.GetComponentsInChildren<Collider>(true));
                    view.UseProp(h);
                    Assert.IsTrue(fence == null && board.Walkable(h), "Broken fence " + h);
                }
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void VillageRoadKeepsPavingInsideTheBoard()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
            var board = new Board(GameData.Stages.Single(s => s.Id == "s6").Map);
            var paving = art.Dressing("s6").transform.Find("Roads").GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.name.StartsWith("SM_Prop_Path_Brick_Group"));
            Assert.IsTrue(paving.Any(r => board.Cells.Any(h =>
                Vector3.Distance(BoardView.Local(h, art.hexSize), r.bounds.center) < art.hexSize)));
        }

        [Test]
        public void StoneFinishesShareTheSamePavingPattern()
        {
            var tiles = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/LargeFloorTiles.mat");
            var slate = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/FortressSlate.mat");
            Assert.AreEqual("VampireSpawn/StoneFloor", tiles.shader.name);
            Assert.IsFalse(ShaderUtil.ShaderHasError(tiles.shader));
            Assert.AreEqual(tiles.shader, slate.shader);
            foreach (var map in new[] { "_BaseMap", "_BumpMap" })
            {
                Assert.IsNotNull(tiles.GetTexture(map));
                Assert.AreEqual(tiles.GetTexture(map), slate.GetTexture(map));
            }
        }

        [TestCase("s3"), TestCase("s10"), TestCase("s11"), TestCase("s12")]
        [TestCase("s13"), TestCase("s14"), TestCase("s15"), TestCase("s16")]
        [TestCase("s17"), TestCase("s18"), TestCase("s19"), TestCase("s20")]
        public void StoneFloorContinuesPastTheHexGrid(string id)
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
            var roads = art.Dressing(id).transform.Find("Roads");
            var floors = roads.GetComponentsInChildren<MeshRenderer>().Where(r =>
                r.name == "SM_Bld_Base_Floor_Combined_01" || r.name.StartsWith("SM_Bld_Floor_Tile_")).ToArray();
            Assert.IsNotEmpty(floors);
            foreach (var floor in floors)
            {
                var mats = floor.sharedMaterials;
                var top = floor.name == "SM_Bld_Base_Floor_Combined_01" ? 1 : 0;
                Assert.AreEqual("VampireSpawn/StoneFloor", mats[top].shader.name, id + " at " + floor.bounds.center);
                if (top == 0) continue;
                Assert.AreEqual(mats[0].GetTexture("_Albedo_Map"), mats[top].GetTexture("_BaseMap"));
                Assert.AreEqual(mats[0].GetTexture("_Normal_Map"), mats[top].GetTexture("_BumpMap"));
            }
        }

        [TestCase("s6", Terrain.Plain)]
        [TestCase("s17", Terrain.Rough)]
        public void AGravediggerPilesEarthBelowTheHeightOfASolidWall(string id, Terrain terrain)
        {
            var go = new GameObject("MoundTest");
            try
            {
                var view = go.AddComponent<BoardView>();
                view.art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
                view.Show(GameData.Stages.Single(s => s.Id == id));
                var h = view.Board.Cells.First(c => view.Board.At(c) == terrain);
                view.HeapMound(h);
                Assert.AreEqual(Terrain.Mound, view.Board.At(h));
                Assert.IsNull(go.transform.Find($"Tile {h} Rough"), "gravel under mound");
                var mound = go.transform.Find($"Mound {h}").Find(view.art.mound.name);
                Assert.IsNotNull(mound);
                Assert.IsEmpty(mound.GetComponentsInChildren<Collider>(true));
                var bounds = mound.GetComponentInChildren<MeshRenderer>().bounds;
                var ground = view.Stand(h).y;
                Assert.LessOrEqual(bounds.min.y, ground);
                Assert.That((bounds.max.y - ground) / view.art.hexSize, Is.InRange(0.3f, BoardView.GapHeight));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ChapelPewsStopMovementButLeaveShotsOpen()
        {
            var board = new Board(GameData.Stages.Single(s => s.Id == "s15").Map);
            var art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
            var props = art.Dressing("s15").transform.Find("Props");
            foreach (var col in new[] { 1, 3, 7, 9 })
            for (var row = 2; row <= 16; row += 2)
            {
                var seat = new Hex(col, row);
                Assert.AreEqual(Terrain.Gap, board.At(seat), seat.ToString());
                Assert.IsFalse(board.Walkable(seat));
                // On odd columns these two opposite neighbors look across the seat.
                var inward = col < board.Cols / 2 ? 1 : -1;
                Assert.IsTrue(board.Sees(new Hex(col - inward, row), new Hex(col + inward, row + 1)), seat.ToString());
                var gap = props.Find($"Gap {col},{row}");
                Assert.IsNotNull(gap, seat.ToString());
                Assert.IsTrue(gap.GetComponentsInChildren<MeshRenderer>().Any(r => r.name.Contains("Pew")), seat.ToString());
            }
        }

        [Test]
        public void CoffinShotStaysCenteredRegardlessOfPlayerPan()
        {
            var target = new Vector3(5f, 2f, -8f);
            var look = new Vector3(-7f, 0f, 11f);
            var eye = look + new Vector3(4f, 20f, -14f);
            var pan = new Vector3(-21f, 0f, 12f);
            var (at, turn) = BattleCamera.WakePose(target, eye, look);
            var (panned, facing) = BattleCamera.WakePose(target, eye + pan, look + pan);
            Assert.Less((at - panned).magnitude, 1e-4f);
            Assert.Less(Quaternion.Angle(turn, facing), 0.01f);
            Assert.Less((turn * Vector3.forward - (target - at).normalized).magnitude, 1e-4f);
            Assert.AreEqual((eye - look).magnitude * 0.55f, (target - at).magnitude, 1e-3f);
        }

        [Test]
        public void AngleShotKeepsTargetCentered()
        {
            var eye = new Vector3(2f, 10f, -5f);
            var dir = new Vector3(0f, -1f, 1f).normalized;
            var (same, sameTurn) = BattleCamera.Angled(eye, dir, 0f, 0f, 0f);
            Assert.Less((same - eye).magnitude, 1e-4f);
            Assert.Less(Vector3.Angle(sameTurn * Vector3.forward, dir), 0.01f);
            var (moved, turn) = BattleCamera.Angled(eye, dir, 0f, 30f, 20f);
            var pivot = new Vector3(2f, 0f, 5f);
            Assert.AreEqual((eye - pivot).magnitude, (moved - pivot).magnitude, 1e-3f);
            Assert.Less(Vector3.Angle(turn * Vector3.forward, pivot - moved), 0.01f);
            Assert.AreEqual(25f, Vector3.Angle(moved - pivot, Vector3.ProjectOnPlane(moved - pivot, Vector3.up)), 0.01f);
        }

        [Test]
        public void LastBlowLandsBesideTheReport()
        {
            var turn = Quaternion.LookRotation(new Vector3(0.3f, -1f, 1f));
            Vector3 eye = new Vector3(2f, 10f, -5f), blow = new Vector3(6f, 0f, 3f);
            var lens = Matrix4x4.Perspective(40f, 16f / 9f, 0.1f, 100f);
            lens[0, 2] = 0.1f;
            eye += turn * Vector3.right * BattleCamera.Beside(lens, eye, turn, blow, 0.22f);
            var seen = Quaternion.Inverse(turn) * (blow - eye);
            var clip = lens * new Vector4(seen.x, seen.y, -seen.z, 1f);
            Assert.AreEqual(0.22f, clip.x / clip.w * 0.5f + 0.5f, 1e-4f);
        }
    }
}
