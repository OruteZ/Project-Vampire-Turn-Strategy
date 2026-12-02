using UnityEngine;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Data
{
    // Scenes point here; the numbers live in the JSON file (docs/guides/data-editor.md).
    public sealed class GameDataAsset : ScriptableObject
    {
        [Tooltip("게임 데이터 원본 Assets/_Project/Data/GameData.json")] public TextAsset json;

        public DataSet ToDataSet() => GameDataJson.Read(json.text);
    }
}
