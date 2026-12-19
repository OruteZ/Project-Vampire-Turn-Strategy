using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VampireSpawn.Editor
{
    // Writes the volumes in tools/audio/mix.tsv (made by tools/audio/mix.py or the mixer page) into SoundCatalog and UnitLook cues (docs/dev/sound.md "믹싱").
    public static class SoundMix
    {
        public const string TsvPath = "tools/audio/mix.tsv";

        public static string Apply()
        {
            if (!File.Exists(TsvPath)) return "없음: " + TsvPath + " (py tools/audio/mix.py --write)";
            int set = 0;
            var missing = new System.Collections.Generic.List<string>();
            foreach (var g in File.ReadAllLines(TsvPath).Skip(1).Where(l => l.Trim().Length > 0).Select(l => l.Split('\t')).GroupBy(c => c[0]))
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(g.Key);
                if (asset == null) { missing.Add(g.Key); continue; }
                var so = new SerializedObject(asset);
                foreach (var c in g)
                {
                    var p = so.FindProperty(c[1]);
                    if (p == null) { missing.Add(g.Key + " " + c[1]); continue; }
                    p.floatValue = float.Parse(c[2], System.Globalization.CultureInfo.InvariantCulture);
                    set++;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
            }
            AssetDatabase.SaveAssets();
            return $"사운드 볼륨 {set}칸을 넣음" + (missing.Count > 0 ? "\n못 찾음: " + string.Join(", ", missing) : "");
        }
    }
}
