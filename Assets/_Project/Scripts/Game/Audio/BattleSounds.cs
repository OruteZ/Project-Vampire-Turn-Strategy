using VampireSpawn.Core;

namespace VampireSpawn.Game
{
    // docs/audio/sounds.md 5: which slot a battle event plays. Unit sounds (6), the drain bite and its bats are played by BattleView with the motion.
    public static class BattleSounds
    {
        public static Cue Of(SoundCatalog s, BattleEvent e) => e.Kind switch
        {
            BattleEventKind.Banner => e.BannerKind switch
            {
                BannerKind.PlayerTurn => s.playerTurn,
                BannerKind.Reinforce => s.reinforceTurn,
                BannerKind.EnemyTurn => s.enemyTurn,
                BannerKind.Coffin => s.bats,
                _ => s.fullMoon,
            },
            BattleEventKind.Popup => e.PopupKind switch
            {
                PopupKind.Heal => s.mend,
                PopupKind.Bury => s.bury,
                PopupKind.DrainFailed => s.drainFailed,
                _ => null,
            },
            // Only the gravedigger's rite lowers the moon with an event; a kill raises it silently.
            BattleEventKind.MoonChanged => s.moonWane,
            BattleEventKind.Rose => s.rise,
            BattleEventKind.ReinforcementCalled => s.reinforceCalled,
            _ => null,
        };

        // docs/audio/sounds.md 2: tense from one moon before the coffin opens, and while the vampire is up.
        public static MusicMood Mood(int moon, int moonWake, bool vampireAwake) =>
            vampireAwake || moon >= moonWake - 1 ? MusicMood.Tense : MusicMood.Calm;
    }
}
