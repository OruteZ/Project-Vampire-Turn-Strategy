using UnityEngine;

namespace VampireSpawn.Game
{
    // docs/ui/settings.md: player options kept in PlayerPrefs, apart from the campaign save.
    public static class GameSettings
    {
        public static readonly float[] Speeds = { 1f, 2f, 4f };
        public static readonly float[] Shakes = { 0f, 0.5f, 1f };
        // docs/ui/settings.md: small, medium, large; 0.64 keeps the tallest deploy roster (nine kinds) clear of the stage title at 1080. Read when a battle starts (BattleFlow.HudZoom).
        public static readonly float[] HudZooms = { 0.55f, 0.6f, 0.64f };
        public static readonly float[] Volumes = { 0f, 0.4f, 0.7f, 1f };

        static bool? cameraFx, guide;
        static float? shake, music, sfx;

        public static bool CameraFx
        {
            get => cameraFx ??= PlayerPrefs.GetInt("camera.fx", 1) != 0;
            set { cameraFx = value; PlayerPrefs.SetInt("camera.fx", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        // docs/ui/tutorial.md 4: off hides the in-battle guides and the prologue.
        public static bool Guide
        {
            get => guide ??= PlayerPrefs.GetInt("guide.on", 1) != 0;
            set { guide = value; PlayerPrefs.SetInt("guide.on", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static float Shake
        {
            get => shake ??= Mathf.Clamp01(PlayerPrefs.GetFloat("camera.shake", 1f));
            set { shake = value; PlayerPrefs.SetFloat("camera.shake", value); PlayerPrefs.Save(); }
        }

        // docs/ui/settings.md 7-3: becomes the mixer group volumes (Sound.Relevel). Music covers music only; sfx covers effects, ambience and world loops.
        public static float Music
        {
            get => music ??= Mathf.Clamp01(PlayerPrefs.GetFloat("audio.music", 1f));
            set { music = value; PlayerPrefs.SetFloat("audio.music", value); PlayerPrefs.Save(); Sound.Relevel(); }
        }

        public static float Sfx
        {
            get => sfx ??= Mathf.Clamp01(PlayerPrefs.GetFloat("audio.sfx", 1f));
            set { sfx = value; PlayerPrefs.SetFloat("audio.sfx", value); PlayerPrefs.Save(); Sound.Relevel(); }
        }

        public static float HudZoom
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat("battle.hudZoom", HudZooms[0]), HudZooms[0], HudZooms[HudZooms.Length - 1]);
            set { PlayerPrefs.SetFloat("battle.hudZoom", value); PlayerPrefs.Save(); }
        }

        // Same key the battle's F key has always used (battle-hud.md 4-5).
        public static float Speed
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat("battle.speed", 1f), 1f, 4f);
            set { PlayerPrefs.SetFloat("battle.speed", value); PlayerPrefs.Save(); }
        }
    }
}
