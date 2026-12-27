using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;
using VampireSpawn.Editor;

namespace VampireSpawn.Tests
{
    // docs/ui/tutorial.md 5: the example clip storyboards that tools/guide/record.sh plays on the battle screen.
    public class StoryboardTests
    {
        static IEnumerable<string> Ids => Storyboard.All.Select(s => s.Id);

        [Test]
        public void EveryClipIsAMomentAndLastsFourToEightAndAHalfSeconds()
        {
            CollectionAssert.AllItemsAreUnique(Ids.ToList());
            foreach (var s in Storyboard.All)
            {
                Assert.IsTrue(Guide.All.Any(m => m.Id == s.Id), s.Id + " is not a moment");
                Assert.That(s.Seconds, Is.InRange(4f, 8.5f), s.Id);
                foreach (var b in s.Beats)
                    Assert.IsTrue(b.At >= 0f && b.End <= s.Seconds, s.Id + " " + b + " at " + b.At + " runs past the clip");
            }
        }

        // Runs of frames in which pick(pose) holds.
        static List<int> Runs(Storyboard s, Func<Pose, bool> pick)
        {
            var runs = new List<int>();
            var run = 0;
            for (var n = 0; n <= s.Frames; n++)
            {
                if (n < s.Frames && pick(s.At(n))) { run++; continue; }
                if (run > 0) runs.Add(run);
                run = 0;
            }
            return runs;
        }

        static readonly Storyboard Hasty = new Storyboard("hasty", "intro", "go", 4f, Target.Screen(0.5f, 0.5f),
            new[] { Beat.Press(1f, Buttons.Left, 0.1f), Beat.Press(2f, Buttons.Right, 0f), Beat.Hold(3f, "F", 0.1f) }, new string[0]);

        [Test]
        public void PressesShowAtLeastTheMinimumEvenWhenTheRowAsksLess()
        {
            foreach (var s in Storyboard.All.Append(Hasty))
            {
                foreach (var b in new[] { Buttons.Left, Buttons.Right, Buttons.Middle })
                    foreach (var run in Runs(s, p => (p.Held & b) != 0))
                        Assert.GreaterOrEqual(run, Storyboard.FrameOf(Beat.MouseHold), s.Id + " " + b);
                foreach (var run in Runs(s, p => p.Key != null))
                    Assert.GreaterOrEqual(run, Storyboard.FrameOf(Beat.KeyHold), s.Id + " key");
            }
            Assert.AreEqual(2, Runs(Hasty, p => p.Held != Buttons.None).Count);
            Assert.AreEqual(1, Runs(Hasty, p => p.Key == "F").Count);
        }

        static (double x, double y) Px(Target t) => t.Of switch
        {
            Target.Kind.Screen => (t.X * 1920, t.Y * 1080),
            Target.Kind.Cell => (300 + t.Col * 90, 80 + t.Row * 50),
            Target.Kind.Unit => (t.Id * 40, 540),
            _ => (1700 + t.Name.Length, 950),
        };

        static double Dist((double x, double y) a, (double x, double y) b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

        // The recorder's cursor: a glide starts from wherever the cursor is, then the cursor stays put.
        [Test]
        public void TheCursorGlidesAndNeverJumps()
        {
            foreach (var s in Storyboard.All)
            {
                var px = Px(s.Rest);
                var from = px;
                var glide = -1;
                for (var n = 0; n < s.Frames; n++)
                {
                    var p = s.At(n);
                    if (p.Glide != glide) { from = px; glide = p.Glide; }
                    var to = Px(p.To);
                    var next = glide < 0 ? px : (from.x + (to.x - from.x) * p.Mix, from.y + (to.y - from.y) * p.Mix);
                    var allowed = 0.01;
                    if (glide >= 0 && n <= Storyboard.FrameOf(s.Beats[glide].End) + 1)
                        allowed += 1.51 * Dist(from, to) / (s.Beats[glide].For * Storyboard.Fps);
                    Assert.LessOrEqual(Dist(px, next), allowed, s.Id + " frame " + n);
                    px = next;
                }
            }
        }

        [Test]
        public void ClicksLandOnAStillCursorAndEachShowsItsRing()
        {
            foreach (var s in Storyboard.All)
                foreach (var b in s.Beats.Where(x => x.Of == Beat.Kind.Press))
                {
                    var n = Storyboard.FrameOf(b.At);
                    if (b.Button != Buttons.Middle) Assert.AreEqual(1f, s.At(n).Mix, s.Id + " " + b + " at " + b.At + " clicks while the cursor moves");
                    Assert.AreEqual(0f, s.At(n).Ring, 1e-4, s.Id + " ring starts");
                    Assert.Less(s.At(n + Storyboard.FrameOf(Storyboard.RingSeconds)).Ring, 0f, s.Id + " ring ends");
                }
        }

        [Test]
        public void EveryWheelTickLandsInExactlyOneFrame()
        {
            foreach (var s in Storyboard.All)
                Assert.AreEqual(s.Beats.Where(b => b.Of == Beat.Kind.Wheel).Sum(b => b.Ticks), Enumerable.Range(0, s.Frames).Sum(n => s.At(n).Wheel), s.Id);
        }

        [Test]
        public void TheFirstWaveHasAClipForEachOfItsMoments()
        {
            CollectionAssert.AreEquivalent(Guide.All.Take(13).Select(m => m.Id), Ids);
        }

        // Keys that change nothing in Core: camera, playback speed, Alt, the detail window.
        static readonly string[] ViewKeys = { "F", "Q", "E", "W", "A", "S", "D", "R", "LeftAlt", "T" };

        // The recorder checks the same orders on the real screen; here Core plays what BoardInput and BattleFlow would make of each press:
        // left picks (a left drag in deploy moves the unit), right orders (recalls in deploy), the round button and Space start or end, a roster row picks, 3 toggles ally attack.
        [TestCaseSource(nameof(Ids))]
        public void TheSetupIsLegalAndTheClicksGiveTheClipsOrders(string id)
        {
            var s = Storyboard.Of(id);
            StageConsole.New(s.Stage, s.Formation);
            var log = StageConsole.Do(s.Setup);
            Assert.IsFalse(log.Contains(" -> NO") || log.Contains("? "), log);
            var b = StageConsole.B;
            Assert.That(b.Phase, Is.EqualTo(Phase.Player).Or.EqualTo(Phase.Deploy), log);
            var before = b.Orders.Count;
            var session = new BattleSession(b);
            var asked = false;
            void Primary()
            {
                if (b.Phase == Phase.Deploy) { session.Start(); return; }
                asked = !asked && b.MovesLeft > 0;
                if (!asked) session.EndTurn();
            }
            foreach (var beat in s.Beats.Where(x => (x.Of == Beat.Kind.Press && x.Button != Buttons.Middle) || x.Of == Beat.Kind.Key).OrderBy(x => x.At))
            {
                if (beat.Of == Beat.Kind.Key)
                {
                    if (beat.Key == "Space") Primary();
                    else if (beat.Key == "Digit3") session.Toggle(SelectMode.StrikeAlly);
                    else if (!ViewKeys.Contains(beat.Key)) Assert.Fail(id + ": no Core stand-in for " + beat);
                    continue;
                }
                var to = s.At(Storyboard.FrameOf(beat.At)).To;
                var drop = s.At(Storyboard.FrameOf(beat.End)).To;
                var h = new Hex(to.Col, to.Row);
                if (to.Of == Target.Kind.Cell && beat.Button == Buttons.Left && !drop.Equals(to) && b.Phase == Phase.Deploy) session.Drop(b.UnitAt(h).Id, new Hex(drop.Col, drop.Row));
                else if (to.Of == Target.Kind.Cell && beat.Button == Buttons.Left) session.Click(h);
                else if (to.Of == Target.Kind.Cell && b.Phase == Phase.Deploy) session.Recall(b.UnitAt(h).Id);
                else if (to.Of == Target.Kind.Cell) session.Order(h);
                else if (to.Of == Target.Kind.Ui && to.Name == "end-turn" && beat.Button == Buttons.Left) Primary();
                else if (to.Of == Target.Kind.Ui && to.Name.StartsWith("Roster ") && beat.Button == Buttons.Left) session.Pick(to.Name.Substring(7));
                else Assert.Fail(id + ": no Core stand-in for " + beat + " on " + to);
            }
            CollectionAssert.AreEqual(s.Orders, b.Orders.Skip(before).ToArray(), id);
        }
    }
}
