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
    public class BoardViewTests
    {
        static IEnumerable<int> StageIndexes() => Enumerable.Range(0, GameData.Stages.Length);

        [Test]
        public void TheVampireBitesFromTheOpenHexNearestItsOwn()
        {
            Hex prey = new Hex(2, 2), home = new Hex(2, 0), ahead = new Hex(2, 1), next = new Hex(3, 1), back = new Hex(2, 3);
            var board = new Board(new[] { ".....", ".....", ".....", "....." });
            Assert.AreEqual(ahead, board.Beside(prey, home, h => false));
            Assert.AreEqual(next, board.Beside(prey, home, h => h == ahead), "an ally stands on the way");
            Assert.AreEqual(next, new Board(new[] { ".....", "..=..", ".....", "....." }).Beside(prey, home, h => false), "a fence stands on the way");
            Assert.AreEqual(back, board.Beside(prey, home, h => h != back), "only the far side is open");
            Assert.IsNull(board.Beside(prey, home, h => true));
        }

        [Test]
        public void CemeteryFenceCanBePickedButTheSceneryBeyondItCannot()
        {
            var go = new GameObject("CemeteryPickTest");
            try
            {
                var view = go.AddComponent<BoardView>();
                view.art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
                view.Show(GameData.Stages.Single(s => s.Id == "s5"));
                var input = go.AddComponent<BoardInput>();
                input.battle = go.AddComponent<BattleView>();
                input.battle.board = view;
                var camera = input.viewCamera = new GameObject("PickCamera").AddComponent<Camera>();
                camera.transform.SetParent(go.transform);
                camera.orthographic = true;
                camera.orthographicSize = 4f;
                var fence = new Hex(11, 15);
                var a = view.HexToWorld(fence);
                var b = view.HexToWorld(new Hex(12, 15));
                camera.transform.SetPositionAndRotation((a + b) * 0.5f + Vector3.up * 10f, Quaternion.Euler(90f, 0f, 0f));
                Hex? Pick(float t) => input.HexAt(camera.WorldToScreenPoint(Vector3.Lerp(a, b, t)));
                Assert.AreEqual(fence, Pick(0.48f));
                Assert.IsNull(Pick(0.52f), "just beyond the fence, still within its corner radius");
                Assert.IsNull(Pick(1f));
                var edge = new Hex(0, 19);
                var last = view.HexToWorld(edge);
                camera.transform.position = last + Vector3.up * 10f;
                Hex? South(float t) => input.HexAt(camera.WorldToScreenPoint(last + Vector3.back * (view.art.hexSize * t)));
                Assert.AreEqual(edge, South(0.85f));
                Assert.IsNull(South(0.9f), "past the flat edge of the last hex");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [TestCaseSource(nameof(StageIndexes))]
        public void EveryMapCellBecomesOneTileWithItsTerrain(int i)
        {
            var stage = GameData.Stages[i];
            var go = new GameObject("BoardViewTest");
            try
            {
                var view = go.AddComponent<BoardView>();
                view.art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
                Assert.IsNotNull(view.art, "ArtCatalog asset");
                Assert.IsNotNull(view.art.gravel);
                view.Show(stage);
                var children = Enumerable.Range(0, go.transform.childCount).Select(k => go.transform.GetChild(k)).ToList();
                Assert.AreEqual(1, children.Count(c => c.name == "Dressing"), stage.Id + " baked dressing (stage-dressing.md 4-6)");
                var bare = view.art.DressingTheme(stage.Id)?.bareFloor != null;
                Assert.AreEqual(!bare, view.Ground != null, stage.Id + " terrain unless a bare blockout floor (battle-terrain.md 1-1, stage-dressing.md 6)");
                var dressing = children.First(c => c.name == "Dressing");
                var look = dressing.GetComponent<StageDressing>();
                Assert.AreEqual(look.fog, RenderSettings.fogColor, stage.Id + " fog from the stage prefab (stage-dressing.md 4-10)");
                Assert.AreEqual(BattleLight.Night(look.ambient), RenderSettings.ambientLight, stage.Id + " night ambient from the stage prefab (battle-terrain.md 6)");
                var board = new Board(stage.Map);
                bool Wet(Hex h) => board.At(h) == Terrain.Gap && BoardView.Look(stage, view.art.DressingTheme(stage.Id), h) == GapLook.Water;
                var every = board.Cells.ToList();
                Assert.AreEqual(!bare && every.Any(Wet), dressing.Find("Water") != null, stage.Id + " water plane only where the stage has water (battle-terrain.md 2-2)");
                var tiles = children.Where(c => c.name.StartsWith("Tile ")).ToList();
                var theme = view.art.Theme(stage.Id);
                CollectionAssert.Contains(theme.stages, stage.Id, stage.Id + " has its own theme (stage-dressing.md 2)");
                Assert.AreEqual(stage.Map.Sum(line => line.Count(ch => ch != 'X')), tiles.Count, stage.Id + " tile count");
                foreach (var t in tiles)
                {
                    var parts = t.name.Split(' ');
                    var h = new Hex(int.Parse(parts[1].Split(',')[0]), int.Parse(parts[1].Split(',')[1]));
                    var terrain = board.At(h);
                    Assert.AreNotEqual(Terrain.Outside, terrain, stage.Id + " " + t.name);
                    Assert.AreEqual(terrain.ToString(), parts[2], stage.Id + " " + t.name);
                    if (!Wet(h)) Assert.AreEqual(view.Stand(h).y, t.position.y, 0.001f, stage.Id + " " + t.name + " stands on the terrain");
                    Assert.AreEqual(terrain == Terrain.Torch || terrain == Terrain.Brazier, t.Cast<Transform>().Any(c => c.name == view.art.brazier.name), stage.Id + " brazier on " + t.name + " only on torch and unlit brazier");
                    var gravel = t.Find(view.art.gravel.name);
                    Assert.AreEqual(terrain == Terrain.Rough, gravel != null, stage.Id + " gravel on " + t.name);
                    if (gravel != null)
                    {
                        Assert.IsEmpty(gravel.GetComponentsInChildren<Collider>(true), t.name);
                        var stones = gravel.GetComponentsInChildren<MeshRenderer>();
                        var bounds = stones.First().bounds;
                        foreach (var stone in stones) bounds.Encapsulate(stone.bounds);
                        Assert.AreEqual(t.position.x, bounds.center.x, 0.001f, t.name);
                        Assert.AreEqual(t.position.z, bounds.center.z, 0.001f, t.name);
                        Assert.Less(bounds.extents.magnitude, 0.86f * view.art.hexSize, t.name);
                        Assert.That(bounds.max.y - t.position.y, Is.InRange(0.04f, UnitView.RingLift), t.name);
                    }
                    if (terrain >= Terrain.Tower && terrain != Terrain.Brazier) Assert.IsNotNull(t.GetComponentInChildren<MeshRenderer>(), stage.Id + " prop on " + t.name + " (props.md 7-1)");
                    if (!bare && (terrain == Terrain.Tower || terrain == Terrain.Boulder || terrain == Terrain.Keg))
                    {
                        var prefab = terrain == Terrain.Tower ? theme.tower : terrain == Terrain.Boulder ? theme.boulder : theme.keg;
                        Assert.IsNotNull(prefab, stage.Id + " theme prop for " + t.name);
                        var model = t.Find(prefab.name);
                        Assert.IsNotNull(model, stage.Id + " expected prefab on " + t.name);
                        Assert.IsEmpty(model.GetComponentsInChildren<Collider>(true), t.name);
                        var bounds = model.GetComponentInChildren<MeshRenderer>().bounds;
                        Assert.AreEqual(t.position.x, bounds.center.x, 0.001f, t.name);
                        Assert.AreEqual(t.position.z, bounds.center.z, 0.001f, t.name);
                        var rise = (bounds.max.y - t.position.y) / view.art.hexSize;
                        if (terrain == Terrain.Tower) Assert.That(rise, Is.InRange(0.05f, 0.101f), t.name);
                        else if (terrain == Terrain.Keg)
                        {
                            Assert.That(rise, Is.InRange(0.7f, 1.2f), t.name);
                            var block = new MaterialPropertyBlock();
                            model.GetComponentInChildren<MeshRenderer>().GetPropertyBlock(block);
                            var color = block.GetColor("_BaseColor");
                            Assert.Greater(color.r, Mathf.Max(color.g, color.b), t.name);
                        }
                        else
                        {
                            var size = bounds.size / view.art.hexSize;
                            var diameter = Mathf.Max(size.x, size.z);
                            Assert.AreEqual(1.2f, diameter, 0.001f, t.name);
                            Assert.GreaterOrEqual(Mathf.Min(size.x, size.y, size.z) / Mathf.Max(size.x, size.y, size.z), 0.95f, t.name);
                            Assert.AreEqual(t.position.y, bounds.min.y, 0.001f, t.name);
                            Assert.That(rise, Is.InRange(1.14f, 1.21f), t.name);
                        }
                    }
                    Assert.AreEqual(terrain == Terrain.Torch || terrain == Terrain.Sun, t.GetComponentInChildren<Light>() != null, stage.Id + " light on " + t.name);
                }
                // battle-terrain.md 3: 6 edges per walkable cell, an edge shared by two walkable cells drawn once, 4 quad pieces per edge.
                var cells = every.Where(board.Walkable).ToList();
                var shared = cells.Sum(x => board.Neighbors(x).Count(board.Walkable)) / 2;
                var grid = children.Single(c => c.name == "Grid").GetComponent<MeshFilter>().sharedMesh;
                // Every walkable cell and every wall beside one is filled; a dry gap beside one gets 5 one-piece dashes per edge.
                var edge = every.Where(x => !board.Walkable(x) && board.Neighbors(x).Any(board.Walkable)).ToList();
                var fills = cells.Count + edge.Count(x => board.At(x) == Terrain.Rock);
                var dashed = edge.Count(x => board.At(x) == Terrain.Gap && !Wet(x));
                Assert.AreEqual((cells.Count * 6 - shared) * 4 * 4 + fills * 6 * 4 * 3 + dashed * 6 * 5 * 4, grid.vertexCount, stage.Id + " grid vertices");
                Assert.GreaterOrEqual(grid.vertices.Min(v => v.y), BoardView.HologramRise + 0.04f - 0.001f, stage.Id + " grid never dips below the hologram floor (battle-terrain.md 3)");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
