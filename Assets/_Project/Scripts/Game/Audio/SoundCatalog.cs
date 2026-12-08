using System;
using UnityEngine;
using UnityEngine.Audio;

namespace VampireSpawn.Game
{
    // One sound slot: one clip, the same sound every time (docs/audio/sounds.md 1). An empty slot plays nothing.
    [Serializable]
    public sealed class Cue
    {
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 1f;

        public bool Empty => clip == null;
    }

    // docs/audio/sounds.md 6. Each UnitLook carries one; an empty slot falls back to SoundCatalog.unitDefault. A hit plays impact and hurt together.
    [Serializable]
    public sealed class UnitSounds
    {
        public Cue attack, hurt, death, step;
        [Tooltip("맞을 때 맞음과 같이 나는 파열음 층. 맞음은 맞는 쪽 몸, 파열음은 때린 순간")] public Cue impact;
    }

    // Where each AudioSource goes in SoundCatalog.mixer: Master › Music · Ambience · SFX › UI · Battle · Units.
    [Serializable]
    public sealed class MixerGroups
    {
        public AudioMixerGroup music, ambience, ui, battle, units;
    }

    // Every sound the game plays, as typed slots (docs/audio/sounds.md). Code picks a slot by field, never by name.
    [CreateAssetMenu(fileName = "SoundCatalog", menuName = "VampireSpawn/Sound Catalog")]
    public sealed class SoundCatalog : ScriptableObject
    {
        [Header("믹서")] [Tooltip("설정 창 음량이 MusicVolume·AmbienceVolume·SfxVolume 을 바꾼다 (Sound.Relevel)")] public AudioMixer mixer;
        public MixerGroups groups;
        [Tooltip("효과음(UI·전투·유닛)에서 이 주파수 위를 깎는다. 음악·환경음은 그대로 (docs/audio/sounds.md 1). 플레이 중에 바꿔 들어 볼 수 있다")]
        [Range(1000f, 22000f)] public float effectsCutoffHz = 4000f;

        [Header("음악 (2)")] public Cue menuMusic;
        public Cue campMusic, battleMusic;

        [Header("환경음 (3)")] public Cue battleAmbience;
        public Cue campAmbience;
        [Tooltip("화로 칸마다 그 자리에서 도는 불 소리")] public Cue brazier;

        [Header("UI (4)")] public Cue click;
        public Cue hover, denied, select, place, purchase, march;

        [Header("전투 진행 (5)")] public Cue playerTurn;
        public Cue enemyTurn, coffin, fullMoon, moonWane, execute, mend, bury, drain, drainFailed, rise, victory, defeat;

        [Header("유닛 (6)")]
        [Tooltip("UnitLook 의 빈 칸 대신")] public UnitSounds unitDefault;
        [Tooltip("시체에서 일어난 아군. 원래 병종 소리 대신")] public UnitSounds spawn;
    }
}
