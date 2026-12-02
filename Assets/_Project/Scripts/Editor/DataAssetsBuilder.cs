using System.IO;
using UnityEditor;
using VampireSpawn.Core;
using VampireSpawn.Game.Data;

namespace VampireSpawn.Editor
{
    [InitializeOnLoad]
    public static class DataAssetsBuilder
    {
        public const string RootPath = "Assets/_Project/Data/GameData.asset", JsonPath = "Assets/_Project/Data/GameData.json";

        // Edit-mode tests and editor windows read GameData before any scene's App has run. Read from disk so an edit counts without a reimport.
        static DataAssetsBuilder() => GameData.Loader = () => GameDataJson.Read(File.ReadAllText(JsonPath));

        public static GameDataAsset Root() => AssetDatabase.LoadAssetAtPath<GameDataAsset>(RootPath);
    }
}
