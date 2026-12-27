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

        // Seconds from starting a hit's layers to its burst (docs/audio/sounds.md 1).
        public static float BurstDelay => bank != null && bank.hitLayback != null ? bank.hitLayback.impactMs / 1000f : 0f;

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
        public static void Music(Func<SoundCatalog, Cue> pick)
        {
            Get().LeaveBars();
            Swap(host.music, pick);
        }

        // docs/audio/sounds.md 2: starts in `mood` with no wait; the same pair already playing keeps its place and just takes the mood.
        public static void Music(Func<SoundCatalog, BarMusic> pick, MusicMood mood)
        {
            var bars = bank != null ? pick(bank) : null;
            if (bars?.calm?.clip == null) { Music((Func<SoundCatalog, Cue>)null); return; }
            Get().PlayBars(bars, mood);
        }

        public static void Mood(MusicMood mood)
        {
            if (host != null) host.Mood(mood);
        }

        // The loops are whole bars long, so bar lines run on from the start however many times they looped.
        public static double NextBar(double startDsp, double nowDsp, double barSeconds)
        {
            var next = startDsp + (Math.Floor((nowDsp - startDsp) / barSeconds) + 1) * barSeconds;
            return next > nowDsp ? next : next + barSeconds;
        }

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
            host.calm = go.AddComponent<AudioSource>();
            host.tense = go.AddComponent<AudioSource>();
            host.music.loop = host.ambience.loop = host.calm.loop = host.tense.loop = true;
            host.Route();
            return host;
        }

        sealed class Host : MonoBehaviour
        {
            public AudioSource ui, battle, units, music, ambience, calm, tense;
            public AudioLowPassFilter lowpass;
            readonly Dictionary<AudioSource, Coroutine> fading = new Dictionary<AudioSource, Coroutine>();
            readonly Dictionary<AudioSource, float> cueVolume = new Dictionary<AudioSource, float>();

            // Bar music: both loops start on one DSP time; volumes are worked out from DSP time so a frame hitch does not move the fade.
            BarMusic bars;
            bool paired, logged = true;
            double start, leaving = -1, fadeAt, fadeEnd;
            float fromMix, toMix;
            int fadeBar;

            // SetFloat on a mixer that has not run a frame yet is dropped, so set the levels again once the host starts.
            void Start() => Relevel();

            // Read every frame so the cutoff can be tuned on the catalog during play.
            void Update()
            {
                if (bank != null) lowpass.cutoffFrequency = bank.effectsCutoffHz;
                if (bars != null) Mix(AudioSettings.dspTime);
            }

            public void Route()
            {
                var g = bank != null ? bank.groups : null;
                ui.outputAudioMixerGroup = g?.ui;
                battle.outputAudioMixerGroup = g?.battle;
                units.outputAudioMixerGroup = g?.units;
                music.outputAudioMixerGroup = calm.outputAudioMixerGroup = tense.outputAudioMixerGroup = g?.music;
                ambience.outputAudioMixerGroup = g?.ambience;
                Relevel();
            }

            public void PlayBars(BarMusic m, MusicMood mood)
            {
                var mix = mood == MusicMood.Tense ? 1f : 0f;
                if (m == bars && leaving < 0)
                {
                    fromMix = toMix = paired ? mix : 0f;
                    fadeAt = fadeEnd = 0;
                    logged = true;
                    if (paired) Log(mood, (int)Math.Round((AudioSettings.dspTime - start) * m.bpm / 60.0 / m.beatsPerBar), AudioSettings.dspTime, 0);
                    return;
                }
                Swap(music, null, 0f);
                calm.Stop();
                tense.Stop();
                bars = m;
                paired = m.tense?.clip != null && m.tense.clip.samples == m.calm.clip.samples;
                if (!paired) Debug.LogWarning("[Music] 급한 곡이 비었거나 잔잔한 곡과 샘플 길이가 달라 잔잔한 곡만 돈다 (docs/audio/sounds.md 2)");
                // Lead time lets both sources load and meet on one DSP sample; it matches the outgoing fade.
                start = AudioSettings.dspTime + FadeSeconds;
                leaving = -1;
                fromMix = toMix = paired ? mix : 0f;
                fadeAt = fadeEnd = 0;
                logged = true;
                calm.clip = m.calm.clip;
                tense.clip = paired ? m.tense.clip : null;
                calm.volume = tense.volume = 0f;
                calm.PlayScheduled(start);
                if (paired) { tense.PlayScheduled(start); Log(mood, 0, start, 0); }
            }

            public void LeaveBars()
            {
                if (bars != null && leaving < 0) leaving = AudioSettings.dspTime;
            }

            public void Mood(MusicMood mood)
            {
                if (bars == null || leaving >= 0 || !paired) return;
                var want = mood == MusicMood.Tense ? 1f : 0f;
                var now = AudioSettings.dspTime;
                if (now < fadeAt)
                {
                    // Back to the mood still heard before the bar line: drop the booking.
                    if (want != toMix) { toMix = fromMix; fadeAt = fadeEnd = 0; logged = true; }
                    return;
                }
                if (want == toMix) return;
                var beat = 60.0 / bars.bpm;
                var bar = beat * bars.beatsPerBar;
                fadeAt = NextBar(start, now, bar);
                fadeEnd = fadeAt + beat * Mathf.Min(bars.fadeBeats, bars.beatsPerBar);
                fadeBar = (int)Math.Round((fadeAt - start) / bar);
                // ponytail: a flip inside a running fade snaps that fade to its end; carry the live mix over if it is audible.
                fromMix = toMix;
                toMix = want;
                logged = false;
            }

            void Mix(double now)
            {
                if (leaving >= 0 && now - leaving >= FadeSeconds)
                {
                    calm.Stop();
                    tense.Stop();
                    bars = null;
                    return;
                }
                var level = Mathf.Clamp01((float)((now - start) / FadeSeconds));
                if (leaving >= 0) level = Mathf.Min(level, 1f - (float)((now - leaving) / FadeSeconds));
                var t = now < fadeAt ? 0f : now >= fadeEnd ? 1f : (float)((now - fadeAt) / (fadeEnd - fadeAt));
                var angle = Mathf.Lerp(fromMix, toMix, t) * Mathf.PI * 0.5f;
                calm.volume = level * bars.calm.volume * Mathf.Cos(angle);
                tense.volume = paired ? level * bars.tense.volume * Mathf.Sin(angle) : 0f;
                if (!logged && now >= fadeAt)
                {
                    logged = true;
                    Log(toMix > 0.5f ? MusicMood.Tense : MusicMood.Calm, fadeBar, fadeAt, now - fadeAt);
                }
            }

            static void Log(MusicMood mood, int bar, double at, double late)
            {
                if (Debug.isDebugBuild) Debug.Log(FormattableString.Invariant($"[Music] mood {mood} bar={bar} at={at:F3} late_ms={late * 1000.0:F1}"));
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
                // One music at a time: the next track waits for the battle loops to fade out.
                while (src == music && bars != null && leaving >= 0) yield return null;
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
