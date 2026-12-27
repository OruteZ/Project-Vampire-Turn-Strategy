using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace VampireSpawn.Game.Screens
{
    // How a thing looks at k: 0 as it starts to move, 1 as the stylesheet leaves it.
    public delegate void Pose(VisualElement e, float k);

    // ui-style.md 12: a screen is built anew on every change, so what moves is told by name. A key the build before lacked comes in, a new value
    // under a key plays its change, an element whose key is gone leaves, and a build in the middle of all that goes on from where it was.
    public sealed class Motion
    {
        // Turned down, every movement can be filmed with plain screenshots (docs/dev/ui-audit.md).
        public static float Speed = 1f;
        static float clock;
        static int frame = -1;

        // A frame counts for 0.05 s at most: what comes in while a scene or a font loads would otherwise be over before it is drawn.
        public static float Clock
        {
            get
            {
                if (Time.frameCount == frame) return clock;
                frame = Time.frameCount;
                return clock += Mathf.Min(Time.unscaledDeltaTime, 0.05f) * Speed;
            }
        }

        // The tests have no frames.
        public static void Pass(float seconds) => clock = Clock + seconds;

        sealed class Seen { public object Value, Before; public float T0; }
        // Layer, At: which of the layers given to End it stood in, and how deep.
        sealed class Guest { public VisualElement E; public Pose Pose; public float T0, Seconds; public int Layer, At; }

        Dictionary<string, Seen> was = new Dictionary<string, Seen>(), now = new Dictionary<string, Seen>();
        Dictionary<string, Guest> stood = new Dictionary<string, Guest>(), stands = new Dictionary<string, Guest>();
        readonly List<Guest> leaving = new List<Guest>();

        // Nothing was there before this build.
        public bool First => was.Count == 0;

        // Before a build, and before the last one is cleared away.
        public void Next()
        {
            (was, now) = (now, was);
            now.Clear();
            (stood, stands) = (stands, stood);
            stands.Clear();
            foreach (var g in stood.Values) g.At = g.E.parent?.IndexOf(g.E) ?? 0;
        }

        // After a build, with the layers that hold what can leave. What the last one had and this one lacks goes from where it stood, out of the pointer's reach. The tests have no panel and look for what is gone.
        public void End(params VisualElement[] layers)
        {
            foreach (var g in stood) if (!stands.ContainsKey(g.Key)) { g.Value.T0 = Clock; leaving.Add(g.Value); }
            stood.Clear();
            leaving.RemoveAll(g => layers[0].panel == null || Clock - g.T0 >= g.Seconds);
            foreach (var g in leaving)
            {
                g.E.pickingMode = PickingMode.Ignore;
                foreach (var c in g.E.Query().ToList()) c.pickingMode = PickingMode.Ignore;
                // Ending the leave of the build before takes it out, so that comes first. Then in before it runs, or what leaves by a click on itself never starts (docs/areas/ui.md).
                Fx.End(g.E);
                var layer = layers[g.Layer];
                layer.Insert(Mathf.Min(g.At, layer.childCount), g.E);
                Fx.Run(g.E, g.T0, g.Seconds, (e, k) => g.Pose(e, 1f - k), g.E.RemoveFromHierarchy);
            }
            foreach (var g in stands.Values) g.Layer = Mathf.Max(0, Array.IndexOf(layers, g.E.parent));
        }

        // Another battle on the same screen: everything comes in again and nothing of the old one leaves.
        public void Forget()
        {
            was.Clear();
            now.Clear();
            stood.Clear();
            stands.Clear();
            leaving.Clear();
        }

        // When what is under the key began to look as it does now: first at a new key, again at another value.
        Seen Look(string key, object value, float first, float again)
        {
            if (!now.TryGetValue(key, out var s) && !was.TryGetValue(key, out s)) s = new Seen { Value = value, Before = value, T0 = first };
            else if (!Equals(s.Value, value)) s = new Seen { Value = value, Before = s.Value, T0 = again };
            return now[key] = s;
        }

        // e comes in when its key is new, and again when the value under it is another one.
        public void In(VisualElement e, string key, Pose pose, float seconds, float delay = 0f, object value = null) =>
            Fx.Run(e, Look(key, value, Clock + delay, Clock + delay).T0, seconds, pose);

        // Only when the value differs from the last build's; at the first sight it stands still. No pose: a change that does not show, but the next one does.
        public void Change(VisualElement e, string key, object value, Pose pose, float seconds = 0.2f, float delay = 0f)
        {
            var s = Look(key, value, float.MinValue, Clock + delay);
            if (pose != null) Fx.Run(e, s.T0, seconds, pose);
        }

        // The same for a pose drawn between the value before and this one.
        public void From<T>(VisualElement e, string key, T value, float seconds, Action<T, float> pose)
        {
            var s = Look(key, value, float.MinValue, Clock);
            Fx.Run(e, s.T0, seconds, (_, k) => pose((T)s.Before, k));
        }

        // e leaves like this, pose going back from 1 to 0, once a build lacks the key.
        public void Out(VisualElement e, string key, Pose pose, float seconds = 0.12f) => stands[key] = new Guest { E = e, Pose = pose, Seconds = seconds };
    }

    // ui-style.md 12: one movement run to its end, the poses of 12-2, and the 1.2 s pulse.
    public static class Fx
    {
        sealed class Moving { public IVisualElementScheduledItem Item; public Action End; }

        static readonly ConditionalWeakTable<VisualElement, Moving> moving = new ConditionalWeakTable<VisualElement, Moving>();
        static readonly List<TimeValue> AtOnce = new List<TimeValue> { new TimeValue(0f) };

        // From t0 (Motion.Clock) for so many seconds, then e gets back what was set on it before. A new movement ends the one e is in. Nothing at all when it is long over.
        public static void Run(VisualElement e, float t0, float seconds, Pose pose, Action then = null)
        {
            float K() => (Motion.Clock - t0) / seconds;
            if (K() >= 1f) return;
            End(e);
            var s = e.style;
            var (translate, scale, rotate, opacity, back) = (s.translate, s.scale, s.rotate, s.opacity, s.backgroundColor);
            // Or the stylesheet's own transition would trail every pose.
            s.transitionDuration = AtOnce;
            pose(e, Mathf.Max(0f, K()));
            var m = new Moving();
            m.Item = e.schedule.Execute(() =>
            {
                var k = K();
                if (k >= 1f) m.End();
                else if (k > 0f) pose(e, k);
            }).Every(0);
            m.End = () =>
            {
                m.Item.Pause();
                moving.Remove(e);
                pose(e, 1f);
                (s.translate, s.scale, s.rotate, s.opacity, s.backgroundColor) = (translate, scale, rotate, opacity, back);
                s.transitionDuration = StyleKeyword.Null;
                then?.Invoke();
            };
            moving.Add(e, m);
        }

        public static void Run(VisualElement e, float seconds, Pose pose, Action then = null) => Run(e, Motion.Clock, seconds, pose, then);

        public static void End(VisualElement e)
        {
            if (moving.TryGetValue(e, out var m)) m.End();
        }

        // ---------- poses ----------

        static float Slow(float k) => 1f - (1f - k) * (1f - k) * (1f - k);

        // Readable long before it settles (12-1 3).
        static float Seen(float k) => Mathf.Clamp01(k / 0.4f);

        public static Pose Slide(float x, float y = 0f) => (e, k) =>
        {
            var far = 1f - Slow(k);
            e.style.translate = new Translate(x * far, y * far);
            e.style.opacity = Seen(k);
        };

        // Laid down from further away and tilted more than it rests; rest is the angle its own rule gives it.
        public static Pose Paper(float x, float y, float tilt, float rest = 0f)
        {
            var slide = Slide(x, y);
            return (e, k) =>
            {
                slide(e, k);
                e.style.rotate = new Rotate(rest + tilt * (1f - Slow(k)));
            };
        }

        // Pushed in from the edge it hangs on, 4 past its place and back.
        public static Pose Wood(float x, float y) => (e, k) =>
        {
            var past = -4f / Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
            var far = k < 0.7f ? Mathf.Lerp(1f, past, Slow(k / 0.7f)) : Mathf.SmoothStep(past, 0f, (k - 0.7f) / 0.3f);
            e.style.translate = new Translate(x * far, y * far);
            e.style.opacity = Seen(k);
        };

        static float Over(float from, float k) => k < 0.6f ? Mathf.Lerp(from, 1.04f, Slow(k / 0.6f)) : Mathf.Lerp(1.04f, 1f, (k - 0.6f) / 0.4f);

        public static readonly Pose Pop = (e, k) =>
        {
            e.style.scale = new Scale(Vector3.one * Over(0.8f, k));
            e.style.opacity = Seen(k);
        };

        // Out of what it hangs on, without going past its size.
        public static Pose Grow(float from) => (e, k) =>
        {
            e.style.scale = new Scale(Vector3.one * Mathf.Lerp(from, 1f, Slow(k)));
            e.style.opacity = Seen(k);
        };

        // A cell that has just been lit, without going out first.
        public static readonly Pose Press = (e, k) => e.style.scale = new Scale(Vector3.one * Over(0.9f, k));

        public static readonly Pose Stamp = (e, k) =>
        {
            e.style.scale = new Scale(Vector3.one * Mathf.Lerp(1.45f, 1f, k * k));
            e.style.opacity = Seen(k);
        };

        // Down from the top edge, which its rule makes the origin. Not from 0: a flat element cannot be picked.
        public static readonly Pose Unroll = (e, k) => e.style.scale = new Scale(new Vector2(1f, Over(0.02f, k)));

        // From the left end, the same.
        public static readonly Pose Spread = (e, k) =>
        {
            e.style.scale = new Scale(new Vector2(Mathf.Lerp(0.3f, 1f, Slow(k)), 1f));
            e.style.opacity = Seen(k);
        };

        public static readonly Pose Kick = (e, k) => e.style.scale = new Scale(Vector3.one * Mathf.Lerp(1.3f, 1f, Slow(k)));

        public static readonly Pose Fade = (e, k) => e.style.opacity = k;

        // A card of the row that has just grown out of it, and the one that went back in: 28 is how much taller the picked one stands.
        public static readonly Pose Rise = (e, k) => e.style.translate = new Translate(0f, 28f * (1f - Over(0f, k)));
        public static readonly Pose Sink = (e, k) => e.style.translate = new Translate(0f, -28f * (1f - Slow(k)));

        // Off its place and back.
        public static Pose Nudge(float x, float y = 0f) => (e, k) =>
        {
            var far = Mathf.Sin(Mathf.PI * k);
            e.style.translate = new Translate(x * far, y * far);
        };

        // 12-3: what cannot be pressed shakes its head.
        public static readonly Pose Shake = (e, k) => e.style.translate = new Translate(3f * Mathf.Sin(4f * Mathf.PI * k), 0f);

        // A cell that went out, from the lit wood back to the dark (Theme.uss .mat-slot).
        public static readonly Pose Cool = (e, k) => e.style.backgroundColor = Color.Lerp(Ui.Rgb(0x3b2a2c), Ui.Rgb(0x1b1a22), k);

        // A ring that spreads once (.ripple, unseen at rest).
        public static readonly Pose Ripple = (e, k) =>
        {
            e.style.scale = new Scale(Vector3.one * Mathf.Lerp(0.32f, 1f, Slow(k)));
            e.style.opacity = 0.8f * (1f - k);
        };

        // ---------- whole screens ----------

        // A black cover that clears.
        public static void FadeIn(VisualElement root, float seconds = 0.3f)
        {
            FadeOut(ToolkitKit.E(root, "fade-cover"), seconds);
        }

        public static void FadeOut(VisualElement e, float seconds) => Run(e, seconds, (x, k) => x.style.opacity = 1f - k, e.RemoveFromHierarchy);

        public static float PulseK(float period = 1.2f) => 1f + 0.1f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / period);

        public static Color Bright(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);
    }
}
