using System.IO;
using UnityEngine;
using VampireSpawn.Core;

namespace VampireSpawn.Game
{
    public static class CampaignStore
    {
        public static Campaign Load()
        {
            var c = Campaign.Parse(PlayerPrefs.GetString(Campaign.SaveKey, null));
            if (c.Repaired) Save(c);
            return c;
        }

        public static void Save(Campaign campaign)
        {
            PlayerPrefs.SetString(Campaign.SaveKey, campaign.ToJson());
            PlayerPrefs.Save();
        }
    }

    // docs/ui/battle-hud.md 6-4: one quick save slot, kept across restarts.
    public static class QuickSave
    {
        static string FilePath => Path.Combine(Application.persistentDataPath, "quicksave.json");

        public static void Write(BattleSave save)
        {
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(save));
            if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
            else File.Move(temp, FilePath);
        }

        public static BattleSave Read()
        {
            try { return File.Exists(FilePath) ? JsonUtility.FromJson<BattleSave>(File.ReadAllText(FilePath)) : null; }
            catch (System.Exception e) when (e is IOException || e is System.ArgumentException) { return null; }
        }

        public static void Delete() => File.Delete(FilePath);
    }
}
