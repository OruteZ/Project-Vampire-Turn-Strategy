using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace VampireSpawn.Game
{
    // Plays SoundCatalog slots. Callers pick a slot with a selector (s => s.click), so a renamed or removed slot is a compile error.
    public static class Sound
    {
        const float FadeSeconds = 0.25f;

        // AudioMixer.SetFloat takes only names; these are the volumes exposed on SoundCatalog.mixer.
        public const string MusicVolume = "MusicVolume", AmbienceVolume = "AmbienceVolume", SfxVolume = "SfxVolume";

        static SoundCatalog bank;
        static Host host;

        public static void Use(SoundCatalog catalog)
        {
            bank = catalog;
            if (host != null) host.Route();
        }

        public static void Play(Func<SoundCatalog, Cue> pick)
        {
            if (bank == null) return;
            var cue = pick(bank);
            Play(cue, IsUi(cue) ? Get().ui : Get().battle);
        }

        static bool IsUi(Cue c) =>
            c == bank.click || c == bank.hover || c == bank.denied || c == bank.select || c == bank.place || c == bank.purchase || c == bank.march;

        static void Play(Cue cue, AudioSource src)
        {
            var clip = cue?.clip;
            if (clip != null) src.PlayOneShot(clip, cue.volume);
        }

        // A unit's own slot, or SoundCatalog.unitDefault's when the unit leaves it empty.
        public static void Play(UnitSounds own, Func<UnitSounds, Cue> pick)
        {
            var cue = own != null ? pick(own) : null;
            if ((cue == null || cue.Empty) && bank != null && bank.unitDefault != null) cue = pick(bank.unitDefault);
            Play(cue, Get().units);
        }

        // ponytail: coroutine timing lands on a frame (about 16 ms off at 60 fps); PlayScheduled on pooled sources if that is audible.
        public static void Play(UnitSounds own, Func<UnitSounds, Cue> pick, Func<HitLayback, float> delayMs)
        {
            var ms = bank != null && bank.hitLayback != null ? delayMs(bank.hitLayback) : 0f;
            if (ms <= 0f) Play(own, pick);
            else Get().StartCoroutine(Later(ms / 1000f, () => Play(own, pick)));
        }

        static IEnumerator Later(float seconds, Action then)
        {
            yield return new WaitForSecondsRealtime(seconds);
            then();
        }

        // Pass null to fade the music out. The same clip keeps playing across scenes.
        public static void Music(Func<SoundCatalog, Cue> pick) => Swap(Get().music, pick);

        public static void Ambience(Func<SoundCatalog, Cue> pick) => Swap(Get().ambience, pick);

        // A looping sound that sits at a place in the world, e.g. a brazier. Heard within `range` of the listener.
        public static void Loop(GameObject at, Func<SoundCatalog, Cue> pick, float near, float range)
        {
            var cue = bank != null && Application.isPlaying ? pick(bank) : null;
            var clip = cue?.clip;
            if (clip == null) return;
            var src = at.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = cue.volume;
            src.outputAudioMixerGroup = bank.groups?.ambience;
            src.loop = true;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = near;
            src.maxDistance = range;
            // Start every loop at a different point so a row of braziers does not crackle in unison; offset from position, not random.
            src.timeSamples = Mathf.Abs(Mathf.RoundToInt(at.transform.position.x * 7919f + at.transform.position.z * 104729f)) % clip.samples;
            src.Play();
        }

        // docs/ui/settings.md 7-3 levels as mixer volumes. Sfx covers effects, ambience and world loops.
        public static void Relevel()
        {
            var mixer = bank != null ? bank.mixer : null;
            if (mixer == null) return;
            mixer.SetFloat(MusicVolume, Db(GameSettings.Music));
            mixer.SetFloat(AmbienceVolume, Db(GameSettings.Sfx));
            mixer.SetFloat(SfxVolume, Db(GameSettings.Sfx));
        }

        public static float Db(float level) => level > 0.0001f ? 20f * Mathf.Log10(level) : -80f;

        static void Swap(AudioSource src, Func<SoundCatalog, Cue> pick)
        {
            var cue = pick != null && bank != null ? pick(bank) : null;
            var clip = cue?.clip;
            if (clip == src.clip && src.isPlaying) return;
            host.Swap(src, clip, cue?.volume ?? 0f);
        }

        static Host Get()
        {
            if (host != null) return host;
            var go = new GameObject("Sound");
            UnityEngine.Object.DontDestroyOnLoad(go);
            host = go.AddComponent<Host>();
            // A filter shapes every AudioSource on its GameObject, so the one-shot sources get their own child to leave music and ambience unfiltered.
            var effects = new GameObject("Effects");
            effects.transform.SetParent(go.transform, false);
            host.ui = effects.AddComponent<AudioSource>();
            host.battle = effects.AddComponent<AudioSource>();
            host.units = effects.AddComponent<AudioSource>();
            host.lowpass = effects.AddComponent<AudioLowPassFilter>();
            host.music = go.AddComponent<AudioSource>();
            host.ambience = go.AddComponent<AudioSource>();
            host.music.loop = host.ambience.loop = true;
            host.Route();
            return host;
        }

        sealed class Host : MonoBehaviour
        {
            public AudioSource ui, battle, units, music, ambience;
            public AudioLowPassFilter lowpass;
            readonly Dictionary<AudioSource, Coroutine> fading = new Dictionary<AudioSource, Coroutine>();
            readonly Dictionary<AudioSource, float> cueVolume = new Dictionary<AudioSource, float>();

            // SetFloat on a mixer that has not run a frame yet is dropped, so set the levels again once the host starts.
            void Start() => Relevel();

            // Read every frame so the cutoff can be tuned on the catalog during play.
            void Update()
            {
                if (bank != null) lowpass.cutoffFrequency = bank.effectsCutoffHz;
            }

            public void Route()
            {
                var g = bank != null ? bank.groups : null;
                ui.outputAudioMixerGroup = g?.ui;
                battle.outputAudioMixerGroup = g?.battle;
                units.outputAudioMixerGroup = g?.units;
                music.outputAudioMixerGroup = g?.music;
                ambience.outputAudioMixerGroup = g?.ambience;
                Relevel();
            }

            float Target(AudioSource src) => src.clip != null && cueVolume.TryGetValue(src, out var v) ? v : 0f;

            public void Swap(AudioSource src, AudioClip clip, float volume)
            {
                if (fading.TryGetValue(src, out var running) && running != null) StopCoroutine(running);
                fading[src] = StartCoroutine(Fade(src, clip, volume));
            }

            IEnumerator Fade(AudioSource src, AudioClip clip, float cue)
            {
                for (var v = src.volume; src.isPlaying && v > 0f; v -= Time.unscaledDeltaTime / FadeSeconds)
                {
                    src.volume = v;
                    yield return null;
                }
                src.Stop();
                src.clip = clip;
                cueVolume[src] = cue;
                if (clip == null) yield break;
                src.volume = 0f;
                src.Play();
                for (var t = 0f; t < 1f; t += Time.unscaledDeltaTime / FadeSeconds)
                {
                    src.volume = Target(src) * t;
                    yield return null;
                }
                src.volume = Target(src);
            }
        }
    }
}
