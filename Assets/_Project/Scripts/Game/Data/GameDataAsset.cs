using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Data
{
    // Scenes point here; the numbers live in the JSON file (docs/guides/data-editor.md).
    public sealed class GameDataAsset : ScriptableObject
    {
        [Tooltip("게임 데이터 원본 Assets/_Project/Data/GameData.json")] public TextAsset json;

        public DataSet ToDataSet() => GameDataJson.Read(json.text);

        // TEMP #172: the old per-asset data, read once to write GameData.json, then removed.
        public RulesData rules;
        public List<UnitTypeData> units = new List<UnitTypeData>();
        public List<EnemyData> minions = new List<EnemyData>();
        public List<StageData> stages = new List<StageData>();

        public DataSet FromAssets() => new DataSet(rules.ToCore(), units.Select(u => u.ToCore()).ToArray(),
            units.SelectMany(u => u.UpgradesToCore()).ToArray(), minions.Select(e => e.ToCore()).ToArray(), stages.Select(s => s.ToCore()).ToArray());
    }
}
