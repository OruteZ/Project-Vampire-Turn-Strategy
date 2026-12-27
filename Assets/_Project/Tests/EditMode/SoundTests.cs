using NUnit.Framework;
using UnityEngine;
using VampireSpawn.Core;
using VampireSpawn.Game;

namespace VampireSpawn.Tests
{
    // docs/audio/sounds.md 1, 2, 5.
    public class SoundTests
    {
        static SoundCatalog Catalog()
        {
            var s = ScriptableObject.CreateInstance<SoundCatalog>();
            foreach (var f in typeof(SoundCatalog).GetFields())
                if (f.FieldType == typeof(Cue)) f.SetValue(s, new Cue());
            return s;
        }

        [Test]
        public void BattleEventsPickTheirSlot()
        {
            var s = Catalog();
            Assert.AreSame(s.playerTurn, BattleSounds.Of(s, BattleEvent.Banner(BannerKind.PlayerTurn, default)));
            Assert.AreSame(s.enemyTurn, BattleSounds.Of(s, BattleEvent.Banner(BannerKind.EnemyTurn, default)));
            Assert.AreSame(s.reinforceTurn, BattleSounds.Of(s, BattleEvent.Banner(BannerKind.Reinforce, default)));
            Assert.AreSame(s.reinforceCalled, BattleSounds.Of(s, BattleEvent.ReinforcementCalled()));
            Assert.AreSame(s.bats, BattleSounds.Of(s, BattleEvent.Banner(BannerKind.Coffin, default)));
            Assert.AreSame(s.fullMoon, BattleSounds.Of(s, BattleEvent.Banner(BannerKind.FullMoon, default)));
            Assert.AreSame(s.mend, BattleSounds.Of(s, BattleEvent.Popup(1, PopupKind.Heal, default)));
            Assert.IsNull(BattleSounds.Of(s, BattleEvent.Popup(1, PopupKind.Execute, default)));
            Assert.AreSame(s.bury, BattleSounds.Of(s, BattleEvent.Popup(1, PopupKind.Bury, default)));
            Assert.IsNull(BattleSounds.Of(s, BattleEvent.Popup(1, PopupKind.Drain, default)));
            Assert.AreSame(s.drainFailed, BattleSounds.Of(s, BattleEvent.Popup(1, PopupKind.DrainFailed, default)));
            Assert.IsNull(BattleSounds.Of(s, BattleEvent.Popup(1, PopupKind.Damage, default)));
            Assert.IsNull(BattleSounds.Of(s, BattleEvent.Popup(1, PopupKind.Feed, default)));
            Assert.AreSame(s.rise, BattleSounds.Of(s, BattleEvent.Rose(1, 2, default)));
            Assert.AreSame(s.explosion, BattleSounds.Of(s, BattleEvent.PropUsed(1, default, (int)Core.Terrain.Keg)));
            Assert.IsNull(BattleSounds.Of(s, BattleEvent.PropUsed(1, default, (int)Core.Terrain.Brazier)));
            Object.DestroyImmediate(s);
        }

        [Test]
        public void TypedKindsKeepTheOldPopupStyles()
        {
            Assert.AreEqual("dmg", BattleEvent.Popup(1, PopupKind.Damage, default).Style);
            Assert.AreEqual("blood", BattleEvent.Popup(1, PopupKind.Drain, default).Style);
            Assert.AreEqual("heal", BattleEvent.Popup(1, PopupKind.Execute, default).Style);
            Assert.AreEqual("player", BattleEvent.Banner(BannerKind.PlayerTurn, default).Style);
            Assert.AreEqual("enemy", BattleEvent.Banner(BannerKind.FullMoon, default).Style);
        }

        // AudioMixer.SetFloat finds volumes by name, so the shipped mixer must expose exactly these.
        [Test]
        public void TheCatalogMixerHasTheGroupsAndVolumesSoundUses()
        {
            var cat = UnityEditor.AssetDatabase.LoadAssetAtPath<SoundCatalog>("Assets/_Project/Audio/SoundCatalog.asset");
            var mixer = cat.mixer;
            Assert.IsNotNull(mixer);
            var g = cat.groups;
            foreach (var group in new[] { g.music, g.ambience, g.ui, g.battle, g.units })
            {
                Assert.IsNotNull(group);
                Assert.AreSame(mixer, group.audioMixer);
            }
            foreach (var v in new[] { Sound.MusicVolume, Sound.AmbienceVolume, Sound.SfxVolume })
                Assert.IsTrue(mixer.GetFloat(v, out _), v);
            Assert.AreEqual(0f, Sound.Db(1f));
            Assert.AreEqual(-80f, Sound.Db(0f));
            Assert.AreEqual(-7.96f, Sound.Db(0.4f), 0.01f);
        }

        // docs/audio/sounds.md 1: one situation, one sound.
        [Test]
        public void ASlotPlaysItsOneClipEveryTime()
        {
            var a = AudioClip.Create("a", 1, 1, 44100, false);
            var cue = new Cue { clip = a };
            Assert.IsFalse(cue.Empty);
            Assert.AreSame(a, cue.clip);
            Assert.IsTrue(new Cue().Empty);
            Assert.IsNull(typeof(Cue).GetField("clips"), "no variants to take turns");
        }

        // docs/audio/sounds.md 2: the two battle loops share one length of whole bars, or the switch falls back to calm only.
        [Test]
        public void BattleMusicPairIsBarLoop()
        {
            var b = UnityEditor.AssetDatabase.LoadAssetAtPath<SoundCatalog>("Assets/_Project/Audio/SoundCatalog.asset").battle;
            Assert.IsNotNull(b.calm.clip);
            Assert.IsNotNull(b.tense.clip);
            Assert.AreEqual(b.calm.clip.samples, b.tense.clip.samples);
            var bar = b.calm.clip.frequency * 60.0 / b.bpm * b.beatsPerBar;
            var bars = b.calm.clip.samples / bar;
            Assert.AreEqual(System.Math.Round(bars), bars, 1.0 / bar, "whole bars at " + b.bpm + " BPM");
        }

        // docs/audio/sounds.md 2: tense from one moon before the coffin opens (wake 4), and while the vampire is up.
        [Test]
        public void BattleMoodTurnsTenseAtMoonThreeOrAnAwakeVampire()
        {
            var asleep = new[] { MusicMood.Calm, MusicMood.Calm, MusicMood.Calm, MusicMood.Tense, MusicMood.Tense };
            for (var moon = 0; moon <= 4; moon++)
            {
                Assert.AreEqual(asleep[moon], BattleSounds.Mood(moon, 4, false), "asleep, moon " + moon);
                Assert.AreEqual(MusicMood.Tense, BattleSounds.Mood(moon, 4, true), "awake, moon " + moon);
            }
        }

        // docs/audio/sounds.md 2: a switch waits for the first bar line after now, counted from the loops' shared start.
        [Test]
        public void NextBarIsTheFirstBarLineAfterNow()
        {
            const double start = 100.0, bar = 240.0 / 72.0;
            Assert.AreEqual(start, Sound.NextBar(start, start - 0.01, bar), 1e-9, "before the loops start");
            Assert.AreEqual(start + 5 * bar, Sound.NextBar(start, start + 5 * bar - 0.001, bar), 1e-9, "just before a bar line");
            Assert.AreEqual(start + 6 * bar, Sound.NextBar(start, start + 5 * bar, bar), 1e-9, "on a bar line");
            Assert.AreEqual(start + 6 * bar, Sound.NextBar(start, start + 5 * bar + 0.001, bar), 1e-9, "just after a bar line");
            Assert.AreEqual(start + 1201 * bar, Sound.NextBar(start, start + 1200 * bar + 0.5, bar), 1e-6, "after many loops");
        }
    }
}
