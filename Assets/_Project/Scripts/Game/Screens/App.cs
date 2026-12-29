using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using VampireSpawn.Core;
using VampireSpawn.Game.Data;

namespace VampireSpawn.Game.Screens
{
    // What outlives a scene (docs/dev/scene-split.md): the campaign save, where the camp screen reopens, and the battle to start.
    // Each screen is its own scene, so whatever a screen left behind (camera, fog, board) goes away with it.
    public static class App
    {
        public const string MenuScene = "Menu", CampScene = "Camp", BattleScene = "Battle";

        public static Campaign Campaign { get; private set; }
        public static bool Demo { get; private set; } = true;
        // The camp state picked last this run (stage-select.md 5-3 1), and the one the next camp scene opens on.
        public static CampNav? Nav, CampStart;
        public static Stage BattleStage { get; private set; }
        public static IEnumerable<Placement> Formation { get; private set; }
        public static bool StartNow { get; private set; }

        static bool ready;

        // Any scene can be the one Play starts in, so each screen calls this first; only the first call loads.
        public static void Ensure(GameDataAsset data)
        {
            if (ready) return;
            ready = true;
            UseData(data);
            Campaign = CampaignStore.Load();
        }

        public static void ResetCampaign()
        {
            Campaign = new Campaign();
            CampaignStore.Save(Campaign);
            SaveSlots.DeleteAll();
            Nav = null;
        }

        public static void UseCampaign(Campaign campaign)
        {
            Campaign = campaign;
            CampaignStore.Save(Campaign);
        }

        public static void GoMenu() => SceneManager.LoadScene(MenuScene);

        public static void GoCamp(CampNav start)
        {
            CampStart = start;
            SceneManager.LoadScene(CampScene);
        }

        // stage-select.md 5-5: a saved campaign takes the place of the one being played.
        public static void GoCamp(Campaign loaded)
        {
            UseCampaign(loaded);
            Nav = null;
            GoCamp(CampNav.FromMenu(loaded, null));
        }

        // Upgrades for a demo battle; only the editor's test battle passes any.
        public static IReadOnlyList<string> DemoUpgrades { get; private set; }

        public static void GoBattle(Stage stage, bool demo, IEnumerable<Placement> formation = null, bool startNow = false, IReadOnlyList<string> demoUpgrades = null)
        {
            BattleStage = stage;
            Demo = demo;
            DemoUpgrades = demo ? demoUpgrades : null;
            Formation = formation;
            StartNow = startNow;
            resume = null;
            SceneManager.LoadScene(BattleScene);
        }

        static Battle resume;
        static Message resumeSaid;

        // battle-hud.md 6-5 10: a save of another stage opens that stage's campaign battle on the loaded board.
        public static void GoBattle(Battle loaded, Message said)
        {
            BattleStage = loaded.Stage;
            Demo = false;
            DemoUpgrades = null;
            Formation = null;
            StartNow = false;
            resume = loaded;
            resumeSaid = said;
            SceneManager.LoadScene(BattleScene);
        }

        // Taken once, so a later Play started in the Battle scene does not reopen an old save.
        public static bool TakeResume(out Battle loaded, out Message said)
        {
            loaded = resume;
            said = resumeSaid;
            resume = null;
            return loaded != null;
        }

        static void UseData(GameDataAsset data)
        {
            if (data == null || data.json == null) { Debug.LogError("App 에 게임 데이터(GameData.json)가 없다"); return; }
            DataSet set;
            try { set = data.ToDataSet(); }
            catch (System.FormatException e) { Debug.LogError(e.Message); return; }
            var problems = set.Validate();
            if (problems.Count > 0) Debug.LogError("게임 데이터에 문제가 있다:\n" + string.Join("\n", problems));
            GameData.Use(set);
        }
    }

    // A key's press edge from isPressed: wasPressedThisFrame is missed while the Editor sits in the background.
    public sealed class KeyEdges
    {
        readonly Dictionary<string, bool> down = new Dictionary<string, bool>();

        public bool Pressed(string name, bool isDown)
        {
            // A key still held from the screen before is not a press here (docs/areas/ui.md).
            var was = down.TryGetValue(name, out var seen) ? seen : isDown;
            down[name] = isDown;
            return isDown && !was;
        }
    }
}
