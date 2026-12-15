using UnityEngine;
using VampireSpawn.Core;

namespace VampireSpawn.Game
{
    public readonly struct MapSpot
    {
        public readonly string Stage;
        public readonly Vector3 At;

        public MapSpot(string stage, float x, float y, float z) { Stage = stage; At = new Vector3(x, y, z); }
    }

    public readonly struct MapShot
    {
        public readonly float Pitch, Yaw, Fov, Distance;

        public MapShot(float pitch, float yaw, float fov, float distance) { Pitch = pitch; Yaw = yaw; Fov = fov; Distance = distance; }

        public Vector3 Offset => Quaternion.Euler(Pitch, Yaw, 0f) * Vector3.back * Distance;
    }

    // docs/art/campaign-map.md. Bake input only: the running map reads the Camp scene's World Map.
    public static class CampaignMapLayout
    {
        public const string WorldScene = "Assets/_Project/Scenes/World.unity";
        public const string RoadRoot = "Expedition", CastleRoot = "Stronghold";

        public static readonly MapSpot[] Spots =
        {
            new MapSpot("s1", -102f, 0.69f, -44f),
            new MapSpot("s2", -68f, 0.125f, -29f),
            new MapSpot("s3", -105f, 5.4f, 28f),
            new MapSpot("s4", -39f, 14f, 54f),
            new MapSpot("s5", -8f, 8f, 33f),
            new MapSpot("s6", -23f, 2.3f, -4f),
            new MapSpot("s7", 8f, 4.3f, -52f),
            new MapSpot("s8", 97f, 13f, -24f),
            new MapSpot("s9", 47f, 8.1f, 3f),
            new MapSpot("s10", 86f, 15.84f, 47f),
            new MapSpot("s11", 0f, 0f, -35f),
            new MapSpot("s12", -42f, 17f, -16f),
            new MapSpot("s13", 12f, 0f, 12f),
            new MapSpot("s14", 0f, -2f, -6f),
            new MapSpot("s15", 70f, 0.06f, -53f),
            new MapSpot("s16", 0f, 0.035f, -28f),
            new MapSpot("s17", -51.5f, 11.04f, 0f),
            new MapSpot("s18", -65f, 4.23f, 50f),
            new MapSpot("s19", 0f, 6.037f, -34f),
            new MapSpot("s20", 0f, 11.037f, 29f),
        };

        public static readonly MapShot Road = new MapShot(52f, 0f, 40f, 230f), RoadStage = new MapShot(52f, 0f, 40f, 53f),
            Camp = new MapShot(16f, 0f, 45f, 22f);

        // Even a floor with just one fight needs its approaches and side rooms in the frame.
        public static (Vector3 center, MapShot shot) CastleView(CampFloor floor) => floor switch
        {
            CampFloor.Exterior => (new Vector3(0f, 16f, 69f), new MapShot(43f, 0f, 40f, 354f)),
            CampFloor.Basement => (new Vector3(0f, -2f, -1f), new MapShot(52f, 0f, 40f, 116f)),
            CampFloor.First => (new Vector3(0f, 6f, -5f), new MapShot(46f, 0f, 40f, 280f)),
            CampFloor.Second => (new Vector3(0f, 10f, -5f), new MapShot(52f, 0f, 40f, 204f)),
            _ => throw new System.ArgumentOutOfRangeException(nameof(floor))
        };

        public const string FogPrefab = "Assets/Synty/PolygonDarkFantasy/Prefabs/FX/FX_Fog_01.prefab", FogMaterial = "Assets/_Project/Art/Materials/Map_Fog.mat";
        public static readonly Vector3 FogAbove = new Vector3(0f, 0.5f, 0f), RoadFog = new Vector3(0.66f, 0.4f, 0.66f),
            KeepFogAt = new Vector3(83f, 15.5f, 81f), KeepFogScale = new Vector3(3.05f, 0.6f, 2.15f);
        public static readonly float[] KeepFogLayers = { 4f, 20f, 36f, 52f };
        // Fog billboards are depth tested, so a roof shows through unless fog sits at its height. The tallest road roof (s3 chapel) is about 20m above its stage.
        public static readonly float[] RoadFogLayers = { 0f, 8f, 16f };
        // Grid cells spread a locked stage's fog over the ground nearest it; none within FogClear of an earlier stage, which may be open.
        public const float FogCellStep = 17f, FogReach = 18f, FogClear = 22f;
        // Stage 10's index: the keep stays fogged while stage 10 is locked.
        public const int KeepFogStage = 9;

        public static MapShot Stage(int index) => Spots[index].Stage switch
        {
            "s3" or "s6" => new MapShot(52f, 0f, 40f, 65f),
            "s8" => new MapShot(52f, 12f, 40f, 68f),
            "s10" => new MapShot(48f, 0f, 40f, 167f),
            "s11" => new MapShot(52f, 0f, 40f, 56f),
            "s12" => new MapShot(46f, -15f, 40f, 60f),
            "s13" => new MapShot(43f, 0f, 40f, 161f),
            "s14" => new MapShot(52f, 0f, 40f, 68f),
            "s15" => new MapShot(48f, 0f, 40f, 122f),
            "s16" => new MapShot(46f, 0f, 40f, 105f),
            "s17" => new MapShot(52f, 0f, 40f, 63f),
            "s18" => new MapShot(52f, 0f, 40f, 115f),
            "s19" => new MapShot(52f, 0f, 40f, 70f),
            "s20" => new MapShot(52f, 0f, 40f, 72f),
            _ => RoadStage
        };

        // Keep the tops of the tallest buildings in frame above the stage label.
        public static Vector3 ViewOffset(string stage) => stage switch
        {
            "s10" => new Vector3(0f, 24f, 31f),
            "s8" => new Vector3(4f, 6f, 5f),
            "s3" => new Vector3(-3.6f, 4.5f, 9f),
            "s1" or "s9" => new Vector3(0f, 2f, 3f),
            "s11" or "s14" or "s19" => new Vector3(0f, 2f, 4f),
            "s13" => new Vector3(0f, 9f, 26f),
            "s15" => new Vector3(0f, 6f, 10f),
            "s16" => new Vector3(0f, 3f, 9f),
            "s17" => new Vector3(0f, 3.06f, 7.5f),
            "s18" => new Vector3(0f, 4f, 11f),
            "s20" => new Vector3(0f, 5f, 9f),
            _ => Vector3.up
        };

        public static float Radius(int index) => index == KeepFogStage ? 38f : 11f;

        public static readonly Vector3 MarkerLift = new Vector3(0f, 2f, 0f),
            CampAt = new Vector3(-111f, 0.69f, -53f), CampUnit = new Vector3(1.2f, 0f, -1.4f);

        public static readonly Color FillColor = new Color(0.45f, 0.67f, 1f), Moon = Screens.Ui.Rgb(0xeadcae);
        public const float FillIntensity = 0.76f;
        public static readonly Vector3 FillAngles = new Vector3(31f, 33f, 0f);
    }
}
