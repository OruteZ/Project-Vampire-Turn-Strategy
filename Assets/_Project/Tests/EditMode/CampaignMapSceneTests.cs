using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using VampireSpawn.Core;
using VampireSpawn.Game;

namespace VampireSpawn.Tests
{
    // campaign-map.md 8-4: the running map reads only the Camp scene's World Map, so every point and shot it reads must be there.
    public class CampaignMapSceneTests
    {
        [Test]
        public void EachStageHasSceneryOnItsOwnLandscapeAtTheCampRegion()
        {
            var camp = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Camp.unity", OpenSceneMode.Additive);
            var world = EditorSceneManager.OpenScene(CampaignMapLayout.WorldScene, OpenSceneMode.Additive);
            try
            {
                var map = camp.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<CampaignMapView>(true)).Single();
                var roots = world.GetRootGameObjects();
                var road = roots.Single(r => r.name == CampaignMapLayout.RoadRoot);
                var castle = roots.Single(r => r.name == CampaignMapLayout.CastleRoot);
                Assert.That(castle.transform.Cast<Transform>().Select(t => t.name),
                    Is.EquivalentTo(CampNav.CastleFloors.Select(f => f.ToString())));
                foreach (var face in new[] { road, castle.transform.Find(nameof(CampFloor.Exterior)).gameObject })
                {
                    var terrain = face.GetComponentsInChildren<UnityEngine.Terrain>(true).Single();
                    Assert.That(terrain.terrainData, Is.Not.Null, face.name);
                }

                foreach (var (stage, i) in Campaign.Stages.Select((s, i) => (s, i)))
                {
                    var floor = CampNav.FloorOf(i);
                    var level = floor == CampFloor.Road ? road.transform : castle.transform.Find(floor.ToString());
                    var landmark = level.Cast<Transform>().Single(t => t.name.StartsWith(stage.Id + " - "));
                    Assert.That(landmark.GetComponentInChildren<MeshRenderer>(true), Is.Not.Null, stage.Id);
                    var region = map.worldMap.Find("Region " + stage.Id);
                    Assert.That(Vector3.Distance(landmark.position, region.position), Is.LessThan(0.1f), stage.Id);
                }
            }
            finally
            {
                EditorSceneManager.CloseScene(world, true);
                EditorSceneManager.CloseScene(camp, true);
            }
        }

        [Test]
        public void TheCampSceneHoldsEveryPointTheMapReads()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Camp.unity", OpenSceneMode.Additive);
            try
            {
                var map = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<CampaignMapView>(true)).FirstOrDefault();
                Assert.That(map, Is.Not.Null, "CampaignMapView in Camp.unity");
                var root = map.worldMap;
                Assert.That(root, Is.Not.Null, "World Map");
                var shots = root.Find("Cameras").Cast<Transform>().Select(c => c.name).ToList();
                foreach (var (s, i) in Campaign.Stages.Select((s, i) => (s, i)))
                {
                    var region = root.Find("Region " + s.Id);
                    Assert.That(region, Is.Not.Null, "Region " + s.Id);
                    foreach (var point in new[] { "Marker", "Brazier", "View" })
                        Assert.That(region.Find(point), Is.Not.Null, s.Id + " " + point);
                    Assert.AreEqual(1, shots.Count(n => n == "Shot " + s.Id), "Shot " + s.Id);
                    var fog = region.Find("Fog")?.GetComponentInChildren<ParticleSystem>(true);
                    if (CampNav.FaceOf(i) == CampFace.Road)
                    {
                        Assert.That(fog, Is.Not.Null, s.Id + " Fog");
                        Assert.That(region.Find("Fog").Cast<Transform>().Max(c => c.localPosition.y), Is.EqualTo(CampaignMapLayout.RoadFogLayers.Last()).Within(0.01f), s.Id + " fog up to roof height");
                    }
                    else Assert.That(fog, Is.Null, s.Id + " castle-face stages have no fog");
                }
                foreach (var wide in new[] { "Shot Road", "Shot Camp" }.Concat(CampNav.CastleFloors.Select(f => "Shot " + f)))
                    Assert.AreEqual(1, shots.Count(n => n == wide), wide);
                Assert.That(shots, Does.Not.Contain("Shot Castle"));
                Assert.AreEqual(0, shots.Count(n => n == "Shot Road Early" || n == "Early Regions"), "old early shot removed");
                Assert.That(root.Find("Castle Fog")?.GetComponentsInChildren<ParticleSystem>(true).Length ?? 0, Is.EqualTo(CampaignMapLayout.KeepFogLayers.Length), "Castle Fog");
                Assert.That(root.Find("Camp/Unit"), Is.Not.Null, "Camp/Unit");
                Assert.That(root.Find("Fill Light")?.GetComponent<Light>(), Is.Not.Null, "Fill Light");
                var directional = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true)).Where(l => l.type == LightType.Directional);
                Assert.That(directional.Select(l => l.name), Is.EquivalentTo(new[] { "Fill Light" }), "the World scene lights the map; Camp keeps only the fill (7)");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
