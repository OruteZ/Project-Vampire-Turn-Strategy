using System.Linq;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Screens
{
    // Icon names (docs/art/ui-style.md 9, 14-2) and shared screen strings.
    public static class Kit
    {
        public static class Icon
        {
            public const string Hp = "ICON_DarkFantasy_Stat_Health_01_Clean", Mov = "ICON_DarkFantasy_Stat_Speed_01_Clean", Atk = "ICON_DarkFantasy_Status_Attack_01_Clean",
                Def = "ICON_DarkFantasy_Status_Defense_01_Clean", Rng = "ICON_DarkFantasy_Stat_Accuracy_01_Clean", Fang = "ICON_DarkFantasy_Status_Vampiric_01_Clean",
                Dead = "ICON_DarkFantasy_Status_Dead_01_Clean", BoardDef = "ICON_DarkFantasy_Status_Defense_01_Stroke", Target = "ICON_DarkFantasy_Status_Targeted_01_Stroke", Gaze = "ICON_DarkFantasy_Status_Cursed_02_Stroke",
                Gold = "ICON_DarkFantasyMenus_Currency_Coin_01_Clean", Silver = "ICON_DarkFantasy_Inventory_Currency_01_Clean", Pop = "ICON_DarkFantasy_Inventory_Helmets_01_Clean",
                Boss = "ICON_DarkFantasy_Map_Monster_01_Clean", Star = "ICON_DarkFantasy_Map_Star_01_Clean", Skulls = "ICON_DarkFantasy_Map_Skull_01_Clean",
                Turn = "ICON_DarkFantasy_Status_Time_01_Clean", Lock = "ICON_DarkFantasyMenus_Menu_Lock_Closed_01_Clean", Trophy = "ICON_DarkFantasyMenus_Menu_Trophy_01_Clean",
                Rules = "ICON_DarkFantasy_Inventory_Notes_01_Clean",
                Up = "ICON_DarkFantasy_Status_Up_01_Clean", Wait = "ICON_DarkFantasy_Status_Down_01_Clean", Flag = "ICON_DarkFantasy_Map_Flag_01_Clean", Home = "ICON_DarkFantasy_Map_Home_01_Clean", Sword = "ICON_SM_Wep_Sword_01_DarkFantasy",
                Heal = "ICON_DarkFantasy_Status_Health_01_Clean", Restart = "ICON_DarkFantasyMenus_Menu_Refresh_01_Clean", Loop = Restart, Settings = "ICON_DarkFantasyMenus_Menu_Settings_01_Clean",
                Lamp = "ICON_DarkFantasy_Element_Fire_01_Clean", Trap = "ICON_Trap_Top", Mound = "ICON_DarkFantasy_Element_Earth_01_Clean",
                Pinned = "ICON_DarkFantasy_Status_Entangled_01_Clean", Branded = "ICON_DarkFantasy_Status_Burninating_01_Clean", Moon = "moon";
        }

        // stage-select.md 3-2, battle-hud.md 5-4.
        public static string GoalIcon(Stage s) => s.Goal == Goal.Defense ? Icon.Home : s.Goal == Goal.Escort ? Icon.Flag : Icon.Boss;

        // docs/content/enemies.md 6: "Minions n, boss" then the count of each minion kind present.
        public static string EnemyList(Stage s)
        {
            var minions = s.Minions;
            var kinds = GameData.Minions.Select(m => (m, n: minions.Count(e => e.Kind == m.Key))).Where(x => x.n > 0).Select(x => Loc.Text(x.m.Name) + " " + x.n);
            return (s.HasBoss ? Loc.T("battle.enemyList", minions.Length, s.BossName) : Loc.T("battle.enemyListNoBoss", minions.Length)) + " · " + string.Join(" · ", kinds);
        }
    }
}
