using System.Linq;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VampireSpawn.Core;
using VampireSpawn.Game;

namespace VampireSpawn.Editor
{
    // docs/art/campaign-map.md 8: bakes CampaignMapLayout into the Camp scene's World Map. Only what is missing is added,
    // so points and shots people moved stay; delete World Map to start over.
    public static class CampaignMapBaker
    {
        public const string ScenePath = "Assets/_Project/Scenes/Camp.unity", RootName = "World Map";

        public static string Bake()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(CampaignMapLayout.WorldScene) == null)
                return "원정 지도 씬 없음: " + CampaignMapLayout.WorldScene;
            if (EditorBuildSettings.scenes.All(s => s.path != CampaignMapLayout.WorldScene))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(CampaignMapLayout.WorldScene, true)).ToArray();

            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var map = Object.FindFirstObjectByType<CampaignMapView>();
            if (map == null) return "Camp 씬에 CampaignMapView 가 없다";

            var removed = 0;
            foreach (var old in new[] { "Campaign Map", "Castle Map" }.Select(n => map.transform.Find(n)).Where(t => t != null))
            {
                Object.DestroyImmediate(old.gameObject);
                removed++;
            }
            foreach (var light in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Light>(true))
                         .Where(l => l.type == LightType.Directional && !l.transform.IsChildOf(map.transform)).ToArray())
            {
                Object.DestroyImmediate(light.gameObject);
                removed++;
            }

            var root = map.transform.Find(RootName);
            if (root == null)
            {
                root = Point(map.transform, RootName, Vector3.zero);
                root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            map.worldMap = root;
            var cams = Point(root, "Cameras", Vector3.zero);
            foreach (var old in new[] { "Shot Road Early", "Early Regions", "Shot Castle", "Castle Regions" }.Select(n => cams.Find(n)).Where(t => t != null))
            {
                Object.DestroyImmediate(old.gameObject);
                removed++;
            }
            var fog = AssetDatabase.LoadAssetAtPath<GameObject>(CampaignMapLayout.FogPrefab);
            if (fog == null) return "안개 프리팹 없음: " + CampaignMapLayout.FogPrefab;

            var spots = CampaignMapLayout.Spots;
            for (var i = 0; i < spots.Length; i++)
            {
                var region = Point(root, "Region " + spots[i].Stage, spots[i].At);
                Point(region, "Marker", CampaignMapLayout.MarkerLift);
                Point(region, "Brazier", Vector3.zero);
                var view = Point(region, "View", CampaignMapLayout.ViewOffset(spots[i].Stage));
                if (cams.Find("Shot " + spots[i].Stage) == null) NewShot(cams, "Shot " + spots[i].Stage, view, CampaignMapLayout.Stage(i));
            }
            FogCells(fog, root, spots);
            RoadView(root, cams);
            CastleViews(cams);

            var castleFog = Rebuild(root, "Castle Fog", CampaignMapLayout.KeepFogAt);
            for (var k = 0; k < CampaignMapLayout.KeepFogLayers.Length; k++)
                Fog(fog, castleFog, "Fog " + (k + 1), new Vector3(0f, CampaignMapLayout.KeepFogLayers[k], 0f), CampaignMapLayout.KeepFogScale);

            var camp = root.Find("Camp");
            if (camp == null)
            {
                camp = Point(root, "Camp", CampaignMapLayout.CampAt);
                if (map.art.brazier != null) BoardView.Place(map.art.brazier, camp, camp.position, 0.9f, 0f);
                if (map.art.fire != null) BoardView.Place(map.art.fire, camp, camp.position + Vector3.up * 0.55f, 0f, 0f);
                BoardView.AddLight(camp, camp.position + Vector3.up * 1.2f, LightType.Point, map.art.torchLight, 2f, 8f);
            }
            Point(camp, "Unit", CampaignMapLayout.CampUnit);
            if (cams.Find("Shot Camp") == null) NewShot(cams, "Shot Camp", camp, CampaignMapLayout.Camp);

            if (root.Find("Fill Light") == null)
            {
                var fill = new GameObject("Fill Light").AddComponent<Light>();
                fill.transform.SetParent(root, false);
                fill.transform.rotation = Quaternion.Euler(CampaignMapLayout.FillAngles);
                fill.type = LightType.Directional;
                fill.color = CampaignMapLayout.FillColor;
                fill.intensity = CampaignMapLayout.FillIntensity;
                fill.shadows = LightShadows.None;
            }

            if (map.viewCamera != null)
            {
                // The sky is the World scene's skybox; a solid clear would paint over it.
                map.viewCamera.clearFlags = CameraClearFlags.Skybox;
                EditorUtility.SetDirty(map.viewCamera);
                EditorUtility.SetDirty(CampaignMapView.UseBrain(map.viewCamera));
            }
            // Every bake writes the inspector's fog color into the scene, so the first map view needs no recolor restart.
            var fogMaterial = FogMaterial(fog);
            foreach (var ps in new[] { root.Find("Castle Fog") }.Concat(spots.Select(s => root.Find("Region " + s.Stage + "/Fog")))
                         .Where(t => t != null).SelectMany(t => t.GetComponentsInChildren<ParticleSystem>(true)))
            {
                var main = ps.main;
                main.startColor = map.fogColor;
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = fogMaterial;
                PrefabUtility.RecordPrefabInstancePropertyModifications(ps);
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            EditorUtility.SetDirty(map);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "지도 층: 지역 " + spots.Count(s => root.Find("Region " + s.Stage) != null) + "/" + spots.Length
                + ", 시점 " + cams.GetComponentsInChildren<CinemachineCamera>(true).Length + ", 옛 지도·빛 지움 " + removed
                + ", 장 안개 " + spots.Count(s => root.Find("Region " + s.Stage + "/Fog") != null);
        }

        internal static void CastleViews(Transform cams)
        {
            foreach (var floor in CampNav.CastleFloors)
            {
                var name = "Shot " + floor;
                if (cams.Find(name) != null) continue;
                var (center, shot) = CampaignMapLayout.CastleView(floor);
                NewShot(cams, name, Point(cams, floor + " Center", center), shot);
            }
        }

        static void RoadView(Transform root, Transform cams)
        {
            if (cams.Find("Shot Road") != null) return;
            var group = new GameObject("Road Regions").AddComponent<CinemachineTargetGroup>();
            group.transform.SetParent(cams, false);
            for (var i = 0; i < CampNav.CastleFrom; i++)
            {
                var region = root.Find("Region " + CampaignMapLayout.Spots[i].Stage);
                // The bridge marker sits well in front of the keep. Frame the keep around its view point.
                group.AddMember(i == CampaignMapLayout.KeepFogStage ? region.Find("View") : region, 1f, CampaignMapLayout.Radius(i));
            }
            var wide = NewShot(cams, "Shot Road", group.transform, CampaignMapLayout.Road);
            var framing = wide.gameObject.AddComponent<CinemachineGroupFraming>();
            framing.Damping = 0f;
            framing.SizeAdjustment = CinemachineGroupFraming.SizeAdjustmentModes.DollyOnly;
            framing.FramingMode = CinemachineGroupFraming.FramingModes.HorizontalAndVertical;
        }

        // Follows its subject at a world-space offset from the shot's pitch, yaw and distance; the composer aims it.
        static CinemachineCamera NewShot(Transform parent, string name, Transform subject, MapShot shot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var cam = go.AddComponent<CinemachineCamera>();
            cam.Lens.FieldOfView = shot.Fov;
            cam.Lens.PhysicalProperties.GateFit = Camera.GateFitMode.Vertical;
            cam.Lens.FarClipPlane = 1000f;
            cam.Follow = cam.LookAt = subject;
            var follow = go.AddComponent<CinemachineFollow>();
            follow.FollowOffset = shot.Offset;
            follow.TrackerSettings.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace;
            follow.TrackerSettings.PositionDamping = Vector3.zero;
            var composer = go.AddComponent<CinemachineRotationComposer>();
            composer.Damping = Vector2.zero;
            cam.enabled = false;
            return cam;
        }

        // 6-1-2: every grid cell joins its nearest road stage, so the locked ground between stages reads as one cover.
        static void FogCells(GameObject prefab, Transform root, MapSpot[] spots)
        {
            var road = Enumerable.Range(0, spots.Length).Where(i => CampNav.FaceOf(i) == CampFace.Road).ToArray();
            var holders = road.ToDictionary(i => i, i => Rebuild(root.Find("Region " + spots[i].Stage), "Fog", CampaignMapLayout.FogAbove));
            float Flat(float x, float z, int i) => new Vector2(x - spots[i].At.x, z - spots[i].At.z).magnitude;
            void Cell(int i, float x, float z)
            {
                var cells = holders[i];
                var at = cells.InverseTransformPoint(new Vector3(x, cells.position.y, z));
                foreach (var y in CampaignMapLayout.RoadFogLayers)
                    Fog(prefab, cells, "Cell " + cells.childCount, at + Vector3.up * y, CampaignMapLayout.RoadFog);
            }
            foreach (var i in road) Cell(i, spots[i].At.x, spots[i].At.z);
            float step = CampaignMapLayout.FogCellStep, reach = CampaignMapLayout.FogReach;
            for (var x = road.Min(i => spots[i].At.x) - reach; x <= road.Max(i => spots[i].At.x) + reach; x += step)
            for (var z = road.Min(i => spots[i].At.z) - reach; z <= road.Max(i => spots[i].At.z) + reach; z += step)
            {
                var own = road.OrderBy(i => Flat(x, z, i)).First();
                if (Flat(x, z, own) <= reach && !road.Any(j => j < own && Flat(x, z, j) < CampaignMapLayout.FogClear)) Cell(own, x, z);
            }
        }

        static Material FogMaterial(GameObject prefab)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(CampaignMapLayout.FogMaterial);
            if (material != null) return material;
            // The Synty material's Color mode takes lightness from the texture, so a darker start color only kept the hue (desk 167-10).
            material = new Material(prefab.GetComponentInChildren<ParticleSystemRenderer>().sharedMaterial);
            material.SetFloat("_ColorMode", 0f);
            material.DisableKeyword("_COLORCOLOR_ON");
            AssetDatabase.CreateAsset(material, CampaignMapLayout.FogMaterial);
            return material;
        }

        static void Fog(GameObject prefab, Transform parent, string name, Vector3 local, Vector3 scale)
        {
            var t = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, parent)).transform;
            t.name = name;
            t.localPosition = local;
            t.localRotation = Quaternion.identity;
            t.localScale = scale;
        }

        // Fog is generated from CampaignMapLayout, so every bake replaces it and changed fog values take effect.
        static Transform Rebuild(Transform parent, string name, Vector3 local)
        {
            var old = parent.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            return Point(parent, name, local);
        }

        static Transform Point(Transform parent, string name, Vector3 local)
        {
            var t = parent.Find(name);
            if (t != null) return t;
            t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            return t;
        }
    }
}
