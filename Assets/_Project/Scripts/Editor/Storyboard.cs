using System;
using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Editor
{
    [Flags] public enum Buttons { None = 0, Left = 1, Right = 2, Middle = 4 }

    // Where the cursor goes. The recorder turns it into screen pixels at the frame it is needed.
    public readonly struct Target
    {
        public enum Kind { Screen, Cell, Unit, Ui }

        public readonly Kind Of;
        public readonly float X, Y;
        public readonly int Id;
        public readonly string Name;

        Target(Kind of, float x, float y, int id, string name) { Of = of; X = x; Y = y; Id = id; Name = name; }

        // Fractions of the screen from its top-left corner.
        public static Target Screen(float x, float y) => new Target(Kind.Screen, x, y, 0, null);
        public static Target Cell(int col, int row) => new Target(Kind.Cell, col, row, 0, null);
        public static Target Unit(int id) => new Target(Kind.Unit, 0, 0, id, null);
        // A battle HUD element by name, else by class.
        public static Target Ui(string name) => new Target(Kind.Ui, 0, 0, 0, name);

        public int Col => (int)X;
        public int Row => (int)Y;

        public override string ToString() => Of switch
        {
            Kind.Screen => "screen " + X + "," + Y,
            Kind.Cell => "cell " + Col + "," + Row,
            Kind.Unit => "unit " + Id,
            _ => "ui " + Name,
        };
    }

    public readonly struct Beat
    {
        public enum Kind { Go, Press, Key, Wheel }

        // docs/ui/tutorial.md 5-1 6, 7: a mouse press shows at least 0.4 s, a key 0.5 s.
        public const float MouseHold = 0.4f, KeyHold = 0.5f, WheelGap = 0.15f;

        public readonly Kind Of;
        public readonly float At, For;
        public readonly Target To;
        public readonly Buttons Button;
        // An Input System Key name (Space, F, Digit3, LeftAlt).
        public readonly string Key;
        public readonly int Ticks;

        Beat(Kind of, float at, float @for, Target to = default, Buttons button = Buttons.None, string key = null, int ticks = 0)
        {
            Of = of; At = at; For = @for; To = to; Button = button; Key = key; Ticks = ticks;
        }

        public float End => At + For;

        public static Beat Go(float at, float seconds, Target to) => new Beat(Kind.Go, at, seconds, to);
        public static Beat Press(float at, Buttons button, float hold = MouseHold) => new Beat(Kind.Press, at, Math.Max(hold, MouseHold), button: button);
        public static Beat Hold(float at, string key, float hold = KeyHold) => new Beat(Kind.Key, at, Math.Max(hold, KeyHold), key: key);
        // Positive ticks roll toward the board (zoom in). The picture stays up MouseHold after the last tick.
        public static Beat Wheel(float at, int ticks) => new Beat(Kind.Wheel, at, (Math.Abs(ticks) - 1) * WheelGap + MouseHold, ticks: ticks);

        // What the key picture says (tutorial.md 6-2 names).
        public string Caption => Key == null ? null : Key.StartsWith("Digit") ? Key.Substring(5) : Key == "LeftAlt" ? "Alt" : Key;

        public override string ToString() => Of switch
        {
            Kind.Go => "go " + To,
            Kind.Press => "press " + Button,
            Kind.Key => "key " + Key,
            _ => "wheel " + Ticks,
        };
    }

    // What the virtual mouse, keyboard and overlay are at one frame.
    public readonly struct Pose
    {
        // The latest glide that has begun (-1 before any) and how far along it is (1 when done).
        public readonly int Glide;
        public readonly Target To;
        public readonly float Mix;
        public readonly Buttons Held;
        public readonly string Key;
        // Wheel ticks that land in this frame; WheelShown is the sign of the wheel picture.
        public readonly int Wheel, WheelShown;
        // Seconds since the latest press began while its click ring shows, else -1.
        public readonly float Ring;

        public Pose(int glide, Target to, float mix, Buttons held, string key, int wheel, int wheelShown, float ring)
        {
            Glide = glide; To = to; Mix = mix; Held = held; Key = key; Wheel = wheel; WheelShown = wheelShown; Ring = ring;
        }
    }

    // docs/ui/tutorial.md 5-2: one example clip. The battle is set up from Core commands, then the beats play on the real battle screen.
    public sealed class Storyboard
    {
        public const int Fps = 30;
        // tutorial.md 5-1 5.
        public const float RingSeconds = 0.3f;

        public readonly string Id, Stage, Formation, Setup;
        public readonly float Seconds, Speed;
        public readonly Target Rest;
        public readonly Beat[] Beats;

        // What must be true when the clip ends, or the recording failed: the orders the clip adds, the playback speed, the camera back home,
        // HUD elements (name, else class) that showed at some frame, the unit detail window opened and closed again, playback over at the last frame.
        public readonly string[] Orders, Shown;
        public readonly float SpeedAfter;
        public readonly bool CameraHome, Detail, Idle;

        public Storyboard(string id, string stage, string setup, float seconds, Target rest, Beat[] beats,
            string[] orders, string formation = null, float speed = 1f, float speedAfter = 0f, bool cameraHome = false,
            string[] shown = null, bool detail = false, bool idle = false)
        {
            Id = id; Stage = stage; Setup = setup; Seconds = seconds; Rest = rest; Beats = beats;
            Orders = orders; Formation = formation; Speed = speed; SpeedAfter = speedAfter; CameraHome = cameraHome;
            Shown = shown; Detail = detail; Idle = idle;
        }

        public int Frames => (int)Math.Round(Seconds * Fps);
        public bool UsesMouse => Beats.Any(b => b.Of != Beat.Kind.Key);

        public static int FrameOf(float seconds) => (int)Math.Round(seconds * Fps);

        static float Ease(float f) => f * f * (3f - 2f * f);

        public Pose At(int frame)
        {
            var t = frame / (float)Fps;
            int glide = -1;
            var to = Rest;
            var mix = 1f;
            for (var i = 0; i < Beats.Length; i++)
            {
                var b = Beats[i];
                if (b.Of != Beat.Kind.Go || FrameOf(b.At) > frame) continue;
                if (glide >= 0 && Beats[glide].At > b.At) continue;
                glide = i;
                to = b.To;
                mix = Ease(Math.Max(0f, Math.Min(1f, (t - b.At) / b.For)));
            }
            var held = Buttons.None;
            string key = null;
            int wheel = 0, shown = 0;
            var ring = -1f;
            foreach (var b in Beats)
            {
                var on = FrameOf(b.At) <= frame && frame < FrameOf(b.End);
                switch (b.Of)
                {
                    case Beat.Kind.Press:
                        if (on) held |= b.Button;
                        var since = frame - FrameOf(b.At);
                        if (since >= 0 && since < FrameOf(RingSeconds) && (ring < 0f || since < ring * Fps)) ring = since / (float)Fps;
                        break;
                    case Beat.Kind.Key:
                        if (on) key = b.Key;
                        break;
                    case Beat.Kind.Wheel:
                        if (on) shown = Math.Sign(b.Ticks);
                        for (var k = 0; k < Math.Abs(b.Ticks); k++)
                            if (FrameOf(b.At + k * Beat.WheelGap) == frame) wheel += Math.Sign(b.Ticks);
                        break;
                }
            }
            return new Pose(glide, to, mix, held, key, wheel, shown, ring);
        }

        public IEnumerable<Beat> Starting(int frame) => Beats.Where(b => FrameOf(b.At) == frame);

        public static IReadOnlyList<Storyboard> All => all;
        public static Storyboard Of(string id) => all.FirstOrDefault(s => s.Id == id) ?? throw new ArgumentException("no storyboard: " + id);

        static Beat Go(float at, float seconds, Target to) => Beat.Go(at, seconds, to);
        static Beat Left(float at) => Beat.Press(at, Buttons.Left);
        static Beat Right(float at) => Beat.Press(at, Buttons.Right);
        static Target Cell(int col, int row) => Target.Cell(col, row);

        // The prologue's example line-up (tutorial.md 5-2): spears 4 (2,5), 5 (4,5), 8 (3,6), archers 6 (1,5), 7 (5,5).
        const string Intro = "intro", AllActed = "go; m 4 2,4; w 4; m 5 4,4; w 5; m 6 1,4; w 6; m 7 5,4; w 7; m 8 3,5; w 8";
        // Turn 1: spear 5 next to the skeleton (3,2) that spear 4 has hit down to 2. Killed: spear 5 has felled it, the corpse (3,1) still lies.
        const string Attack = "go; m 4 2,3; a 4 2; m 5 3,3", Killed = Attack + "; a 5 2";
        // Turn 4 played to moon 4 with the vampire still asleep: spears 4 (1,3, hp 2) and 5 (5,3) outside the light, the rest lit. Prey: turn 6, spear 4 marked.
        const string Wake = Killed + "; end; a 4 9; m 5 3,2; a 5 9; m 6 1,4; end; m 6 2,5; a 4 10; m 5 5,3; m 7 4,4; end; m 4 1,3; a 4 10; m 7 3,3; a 7 11; a 5 11; m 8 3,5",
            Prey = Wake + "; end; m 5 4,4; end",
            // The rest stand down, or Space asks about their moves (docs/ui/battle-hud.md 3-6).
            Rested = Killed + "; w 6; w 7; w 8";
        // The lookahead bot's s1 game (tools/stage sp mc s1, 8 seeds, 200 samples) up to the camp reinforcement opening on turn 8.
        const string Camp = "go; m 10 4,14; a 10 8; m 14 6,14; a 14 9; m 13 2,14; m 15 3,15; a 15 8; m 11 3,14; m 12 5,14; a 12 9; end; m 13 3,12; a 13 9; m 14 5,12; m 10 4,12; m 11 2,13; m 15 4,14; m 12 4,13; end; m 10 5,10; a 10 7; m 11 4,12; m 13 4,11; a 13 7; m 15 3,12; end; m 10 5,8; m 13 5,9; a 13 7; m 11 4,10; m 14 4,11; m 15 4,12; end; m 10 4,7; a 10 5; m 15 5,10; m 14 3,9; m 12 6,14; m 13 4,8; a 13 5; m 11 5,8; end; p pspear 3,5";

        static readonly Storyboard[] all =
        {
            new Storyboard("place", Intro, "", 7.5f, Target.Screen(0.55f, 0.4f), new[]
            {
                Go(0.1f, 0.7f, Cell(3, 6)), Right(1.0f),
                Go(1.6f, 0.7f, Target.Ui("Roster parcher")), Left(2.4f),
                Go(2.9f, 0.5f, Cell(3, 6)), Left(3.5f),
                Go(4.0f, 0.4f, Cell(2, 5)), Beat.Press(4.5f, Buttons.Left, 1.3f), Go(4.8f, 0.6f, Cell(2, 6)),
                Beat.Hold(6.3f, "Space", 0.6f),
            }, new[] { "Recall 8", "Place parcher 3 6", "Relocate 4 2 6", "Start" }),
            new Storyboard("reinforce", "s1", Camp, 6.5f, Target.Screen(0.5f, 0.45f), new[]
            {
                Go(0.1f, 0.7f, Target.Ui("Roster pspear")), Left(0.9f),
                Go(1.4f, 0.5f, Cell(4, 5)), Left(2.0f),
                Go(2.5f, 0.6f, Target.Ui("Roster parcher")), Left(3.2f),
                Go(3.7f, 0.5f, Cell(5, 6)), Left(4.3f),
                Beat.Hold(5.0f, "Space", 0.6f),
            }, new[] { "Place pspear 4 5", "Place parcher 5 6", "Start" }),
            // The swap is (4,5) with the archer at (5,5): nothing stands next to (3,6) in the example line-up.
            new Storyboard("move", Intro, "go", 7f, Target.Screen(0.6f, 0.35f), new[]
            {
                Go(0.1f, 0.8f, Cell(2, 5)), Left(1.0f),
                Go(1.6f, 0.7f, Cell(2, 3)), Right(3.0f),
                Go(4.3f, 0.6f, Cell(4, 5)), Left(5.0f),
                Go(5.5f, 0.5f, Cell(5, 5)), Right(6.1f),
            }, new[] { "Move 4 2 3", "Swap 5 7" }),
            // Turn 1 lures the skeleton to (1,3), two hexes from the archer.
            new Storyboard("shoot", Intro, "go; m 4 1,4; m 5 4,6; m 8 3,5; end", 5f, Target.Screen(0.6f, 0.35f), new[]
            {
                Go(0.1f, 0.7f, Cell(1, 5)), Left(0.9f),
                Go(1.5f, 0.6f, Cell(1, 3)),
                Right(3.0f),
            }, new[] { "Attack 6 2" }),
            new Storyboard("attack", Intro, Attack, 5f, Target.Screen(0.6f, 0.35f), new[]
            {
                Go(0.1f, 0.7f, Cell(3, 3)), Left(0.9f),
                Go(1.5f, 0.6f, Cell(3, 2)),
                Right(3.0f),
            }, new[] { "Attack 5 2" }),
            // Enemy turns at x2 from BattleView's delays (speed 2 = 1x seconds): the drain fails in about 1.5 s (three banners of 0.5).
            new Storyboard("target", Intro, Prey + "; w 5; w 7; w 8", 8f, Target.Screen(0.6f, 0.35f), new[]
            {
                Go(0.1f, 0.5f, Cell(2, 5)), Left(0.7f),
                Beat.Hold(1.2f, "Digit3", 0.5f),
                Go(1.7f, 0.5f, Cell(1, 3)), Left(2.3f),
                Beat.Hold(4.35f, "Space", 0.5f),
            }, new[] { "Execute 6 4", "EndTurn" }, speed: 2f, idle: true),
            // 200-2: waking plays out at 4.43 s and the marking turn takes over 2.6 s (the mark's own beat, 7433f8c3), so a move between
            // them cannot fit in 8 s. The gaze eye shows who will be marked instead of a move into the light.
            new Storyboard("wake", Intro, Wake + "; w 6; w 8", 8.5f, Target.Screen(0.6f, 0.35f), new[]
            {
                Beat.Hold(0f, "Space", 0.5f),
                // The second press answers the question about the moves left.
                Beat.Hold(4.4f, "Space", 0.5f), Beat.Hold(5.0f, "Space", 0.5f),
            }, new[] { "EndTurn", "EndTurn" }, speed: 2f, idle: true),
            new Storyboard("corpse", Intro, Rested, 6f, Target.Screen(0.6f, 0.35f), new[]
            {
                Go(0.1f, 0.7f, Cell(3, 1)),
                Beat.Hold(2.3f, "Space", 0.5f),
            }, new[] { "EndTurn" }, speed: 2f, shown: new[] { "Corpse 3" }, idle: true),
            new Storyboard("spawn", Intro, Rested, 7.5f, Target.Screen(0.6f, 0.35f), new[]
            {
                Beat.Hold(0.2f, "Space", 0.5f),
                Go(2.9f, 0.6f, Cell(2, 2)),
                Go(4.6f, 0.5f, Cell(2, 3)), Left(5.2f),
                Go(5.7f, 0.4f, Cell(2, 2)), Right(6.2f),
            }, new[] { "EndTurn", "Attack 4 9" }, speed: 2f, shown: new[] { "Panel 9" }, idle: true),
            // The archer that falls in the enemy turn is felled by the spawn: no skeleton can reach it then.
            new Storyboard("moon", Intro, "go; m 6 1,4; end; m 6 3,3; m 4 2,3; a 4 2; m 5 2,4; w 7; w 8", 6.5f, Target.Screen(0.6f, 0.35f), new[]
            {
                Go(0.1f, 0.7f, Cell(2, 4)), Left(0.9f),
                Go(1.5f, 0.5f, Cell(1, 3)), Right(2.3f),
                Beat.Hold(3.4f, "Space", 0.5f),
            }, new[] { "Attack 5 2", "EndTurn" }, speed: 2f, idle: true),
            new Storyboard("end", Intro, AllActed, 6.5f, Target.Screen(0.5f, 0.45f), new[]
            {
                Go(0.3f, 1.4f, Target.Ui("end-turn")), Left(2.0f),
                Go(2.8f, 0.6f, Target.Screen(0.92f, 0.6f)),
                Beat.Hold(4.6f, "F", 0.6f),
            }, new[] { "EndTurn" }, speedAfter: 2f),
            new Storyboard("look", Intro, "go; end; end", 7f, Target.Screen(0.6f, 0.35f), new[]
            {
                Go(0.1f, 0.7f, Cell(1, 2)),
                Beat.Hold(2.0f, "LeftAlt", 2.3f),
                Beat.Hold(4.6f, "T", 0.5f),
                Beat.Hold(6.0f, "T", 0.5f),
            }, new string[0], shown: new[] { "Panel 10", "head-mov" }, detail: true),
            new Storyboard("camera", "s1", "go", 8f, Target.Screen(0.5f, 0.45f), new[]
            {
                Go(0.1f, 0.6f, Cell(4, 16)), Beat.Wheel(0.9f, 3),
                Beat.Hold(2.0f, "Q", 1.0f),
                Go(3.2f, 0.3f, Target.Screen(0.4f, 0.5f)), Beat.Press(3.6f, Buttons.Middle, 1.2f), Go(3.7f, 1.0f, Target.Screen(0.62f, 0.5f)),
                Beat.Hold(5.1f, "W", 1.0f),
                Beat.Hold(6.5f, "R", 0.5f),
            }, new string[0], cameraHome: true),
        };
    }
}
