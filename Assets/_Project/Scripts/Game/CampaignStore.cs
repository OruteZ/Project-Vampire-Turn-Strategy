using System.Globalization;
using System.IO;
using System.Linq;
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

    // docs/ui/battle-hud.md 6-5 2: a slot holds the battle plus what its row shows, so the window draws without replaying nine battles.
    [System.Serializable]
    public sealed class SlotFile
    {
        public const string Deploy = "deploy", Reinforce = "reinforce", Player = "player";

        // UTC, round-trip "o"; the time is stamped here because Core keeps no clock (docs/areas/battle.md).
        public string savedAt;
        public string step;
        public int turn;
        public BattleSave battle;
        // stage-select.md 5-5: a save made on the map holds the campaign instead of a battle.
        public string campaign;

        public bool Progress => !string.IsNullOrEmpty(campaign);

        public static SlotFile Of(Campaign c, System.DateTime utc) => new SlotFile { savedAt = utc.ToString("o", CultureInfo.InvariantCulture), campaign = c.ToJson() };

        public static SlotFile Of(Battle b, System.DateTime utc) => new SlotFile
        {
            savedAt = utc.ToString("o", CultureInfo.InvariantCulture),
            step = b.Phase == Phase.Player ? Player : b.Reinforcing ? Reinforce : Deploy,
            turn = b.Turn,
            battle = b.Save(),
        };
    }

    // docs/ui/battle-hud.md 6-4, 6-5 1: 0 the F5 quick save, 1~8 the numbered slots, then ten autosaves newest first, kept across restarts.
    public static class SaveSlots
    {
        public const int Quick = 0, Long = 8, Autos = 10, Count = 1 + Long + Autos;

        public static bool IsLong(int slot) => slot >= 1 && slot <= Long;
        public static bool IsAuto(int slot) => slot > Long;

        static string folder;
        // The UI sweep points this at a scratch folder so it can fill every slot without touching the player's saves.
        public static string Folder { get => folder ?? Application.persistentDataPath; set => folder = value; }

        static string PathOf(int slot) =>
            Path.Combine(Folder, slot == Quick ? "quicksave.json" : IsAuto(slot) ? "auto" + (slot - Long) + ".json" : "save" + slot + ".json");

        // 6-5 1-1: shifting the files keeps auto1 the newest, so the window's row order reads as turns ago.
        public static void WriteAuto(Battle b)
        {
            if (File.Exists(PathOf(Count - 1))) Delete(Count - 1);
            for (var s = Count - 2; s > Long; s--)
                if (File.Exists(PathOf(s))) File.Move(PathOf(s), PathOf(s + 1));
            Write(Long + 1, b);
        }

        public static void Write(int slot, Battle b) => Write(slot, SlotFile.Of(b, System.DateTime.UtcNow));

        public static void Write(int slot, Campaign c) => Write(slot, SlotFile.Of(c, System.DateTime.UtcNow));

        public static void Write(int slot, SlotFile f)
        {
            var path = PathOf(slot);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(f));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        // Null for a missing or unreadable file: the row shows empty and a save writes over it (6-5 12).
        public static SlotFile Read(int slot)
        {
            var path = PathOf(slot);
            try { return File.Exists(path) ? Parse(File.ReadAllText(path), File.GetLastWriteTimeUtc(path)) : null; }
            catch (IOException) { return null; }
        }

        public static SlotFile[] ReadAll() => Enumerable.Range(0, Count).Select(Read).ToArray();

        // 6-5 2: the first quick save (#177 6-4) stored a bare BattleSave; it shows the file's write time and no step.
        public static SlotFile Parse(string json, System.DateTime writtenUtc)
        {
            try
            {
                var f = JsonUtility.FromJson<SlotFile>(json);
                if (f != null && (f.Progress || !string.IsNullOrEmpty(f.battle?.stage))) return f;
                var old = JsonUtility.FromJson<BattleSave>(json);
                if (old == null || string.IsNullOrEmpty(old.stage)) return null;
                return new SlotFile { savedAt = writtenUtc.ToString("o", CultureInfo.InvariantCulture), step = "", battle = old };
            }
            catch (System.ArgumentException) { return null; }
        }

        public static void Delete(int slot) => File.Delete(PathOf(slot));

        // docs/ui/main-menu.md 5-1: when a campaign battle last ended. A save older than this is a past turn of a finished battle.
        static string EndedPath => Path.Combine(Folder, "ended.txt");

        // A disk that refuses the note must not hold up the result window or the menu.
        public static void End()
        {
            try { File.WriteAllText(EndedPath, System.DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)); }
            catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException) { }
        }

        public static System.DateTime Ended
        {
            get
            {
                try { return System.DateTime.TryParse(File.ReadAllText(EndedPath), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t) ? t : System.DateTime.MinValue; }
                catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException) { return System.DateTime.MinValue; }
            }
        }

        // 6-5 3: a progress reset takes every slot with it.
        public static void DeleteAll()
        {
            for (var i = 0; i < Count; i++) Delete(i);
        }
    }
}
