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

    // docs/audio/sounds.md 6. Each UnitLook carries one; an empty slot falls back to SoundCatalog.unitDefault. A hit plays attack, impact and hurt as layers, each later by SoundCatalog.hitLayback.
    [Serializable]
    public sealed class UnitSounds
    {
        public Cue attack, hurt, death, step;
        [Tooltip("누워 있다가 일어날 때. 비면 SoundCatalog.rise")] public Cue rise;
        [Tooltip("맞을 때 맞음과 같이 나는 파열음 층. 맞음은 맞는 쪽 몸, 파열음은 때린 순간")] public Cue impact;
    }

    // Hit layers start this long after the hit event, so swing, impact and body land in that order (docs/audio/sounds.md 1).
    [Serializable]
    public sealed class HitLayback
    {
        [Range(0f, 300f)] public float attackMs;
        [Tooltip("whoosh_1 꼭대기가 트리거 뒤 약 80 ms(앞 무음 43 + 어택 37)라 파열음을 거기에 맞춘다")] [Range(0f, 300f)] public float impactMs = 80f;
        [Tooltip("punch 꼭대기가 클립 안 약 113 ms 라 40 ms 를 더하면 파열음 뒤 약 70 ms 에 몸 소리가 온다")] [Range(0f, 300f)] public float hurtMs = 40f;
    }

    public enum MusicMood { Calm, Tense }

    // docs/audio/sounds.md 2: two loops of the same bars that always play together; the mood picks which one is heard.
    [Serializable]
    public sealed class BarMusic
    {
        [Tooltip("두 곡은 같은 BPM·같은 샘플 길이의 정수 마디 루프여야 한다. 다르면 calm 만 돈다")] public Cue calm;
        public Cue tense;
        [Min(1f)] public float bpm = 70f;
        [Min(1)] public int beatsPerBar = 4;
        [Tooltip("분위기가 바뀔 때 마디선부터 몇 박에 걸쳐 섞는지. 플레이 중에 바꿔 들어 볼 수 있다")] [Range(0f, 4f)] public float fadeBeats = 0.5f;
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
        public Cue campMusic;
        [Tooltip("전투 · 잔잔·급함. 분위기 규칙은 BattleSounds.Mood")] public BarMusic battle = new BarMusic();

        [Header("환경음 (3)")] public Cue battleAmbience;
        public Cue campAmbience;
        [Tooltip("화로 칸마다 그 자리에서 도는 불 소리")] public Cue brazier;

        [Header("UI (4)")] public Cue click;
        public Cue hover, denied, select, place, purchase, march;

        [Header("전투 진행 (5)")] public Cue playerTurn;
        [Tooltip("아군 증원을 여는 칸을 밟는 등 증원 트리거가 켜질 때")] public Cue reinforceCalled;
        [Tooltip("아군 증원 배치 턴 배너")] public Cue reinforceTurn;
        public Cue enemyTurn, fullMoon, mend, bury, drain, drainFailed, rise, victory, defeat;
        [Tooltip("기름통이 터질 때 (docs/systems/props.md 5)")] public Cue explosion;
        [Tooltip("은종을 울릴 때 · 은사슬이 걸릴 때, 휘두르기가 닿는 순간 (docs/content/units.md 3-4)")] public Cue bell, chain;
        [Tooltip("물러난 보스가 그 층의 무리를 깨우는 순간 (docs/art/vfx.md 5)")] public Cue rally;
        [Tooltip("결과 창에서 두루마리가 펴질 때 · 종이가 탈 때 (docs/ui/battle-hud.md 5-7)")] public Cue reportUnroll, reportBurn;
        [Tooltip("관이 열려 뱀파이어가 박쥐로 나올 때, 흡혈하러 박쥐 떼로 날아오를 때와 돌아갈 때 (docs/art/vfx.md 4). 흡혈은 박쥐가 표적에 닿을 때 난다")] public Cue bats;

        [Header("유닛 (6)")]
        [Tooltip("UnitLook 의 빈 칸 대신")] public UnitSounds unitDefault;
        [Tooltip("맞을 때 세 층(공격·파열음·맞음)이 트리거 뒤 각각 얼마나 늦게 나는지. 플레이 중에 바꿔 들어 볼 수 있다")] public HitLayback hitLayback = new HitLayback();
        [Tooltip("시체에서 일어난 아군. 원래 병종 소리 대신")] public UnitSounds spawn;
    }
}
