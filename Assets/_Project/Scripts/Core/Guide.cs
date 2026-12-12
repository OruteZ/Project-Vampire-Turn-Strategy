using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VampireSpawn.Core
{
    // Line endings the battle cannot see (tutorial.md 2: look, camera); the Game layer raises them.
    [Flags] public enum Sign { None = 0, Alt = 1, Camera = 2 }

    public readonly struct Pin
    {
        public readonly Hex? Cell;
        public readonly int? Unit, Corpse;
        public readonly int Count;

        Pin(Hex? cell, int? unit, int? corpse, int count) { Cell = cell; Unit = unit; Corpse = corpse; Count = count; }

        public static readonly Pin None = default;
        public static Pin At(Hex? cell, int count = 0) => new Pin(cell, null, null, count);
        public static Pin Of(Unit u) => u == null ? None : new Pin(u.Pos, u.Id, null, 0);
        public static Pin Of(Corpse c) => c == null ? None : new Pin(c.Pos, null, c.Id, 0);

        public Hex? Now(Battle b) => Unit is int id ? b.Find(id)?.Pos : Cell;
    }

    public readonly struct Since
    {
        public readonly BattleSession S;
        public readonly Pin Pin;
        readonly int from;
        readonly Sign signs;

        internal Since(BattleSession s, Pin pin, int from, Sign signs) { S = s; Pin = pin; this.from = from; this.signs = signs; }

        public Battle B => S.Battle;
        public Unit Unit => Pin.Unit is int id ? B.Find(id) : null;
        public bool CorpseGone => Pin.Corpse is int id && B.Corpses.All(c => c.Id != id);
        public bool Signed(Sign s) => (signs & s) != 0;

        public bool Did(params string[] orders)
        {
            foreach (var o in orders) if (Did(o, _ => true)) return true;
            return false;
        }

        // by sees the unit that gave the order (its first argument); a typo in the order name throws so the line tests catch it.
        public bool Did(string order, Func<Unit, bool> by)
        {
            if (!Battle.Replayable.Contains(order)) throw new ArgumentException("not an order: " + order);
            var b = B;
            return b.Orders.Skip(from).Select(o => o.Split(' ')).Any(a => a[0] == order && (a.Length < 2 || by(b.Find(int.Parse(a[1])))));
        }
    }

    // One row of tutorial.md 2. Text keys, the seen id and the clip name all come from Id.
    public sealed class Moment
    {
        public readonly string Id;
        public readonly Phase In;
        public readonly Func<BattleSession, bool> When;
        public readonly Func<BattleSession, Pin> Point;
        // Ends the line early; every line also ends with its phase.
        public readonly Func<Since, bool> Done;
        public readonly string Card;
        public readonly bool TurnStart;

        internal Moment(string id, Phase @in, Func<BattleSession, bool> when, Func<BattleSession, Pin> point, Func<Since, bool> done, string card, bool turnStart)
        {
            Id = id; In = @in; When = when; Point = point ?? (_ => Pin.None); Done = done ?? (_ => false); Card = card; TurnStart = turnStart;
        }

        public string SeenId => Guide.Seen + Id;
        public string Key(string part) => "howto." + Id + "." + part;
    }

    // tutorial.md 2: the moments, in the order they win when several hold at once.
    public static class Guide
    {
        public const string Intro = "intro";
        public const string Seen = "howto:";
        // battle-camera.md 1: a board with more rows than this scrolls.
        public const int LongRows = 12;

        public static IReadOnlyList<Moment> All => all;
        public static Moment Of(string id) => all.First(m => m.Id == id);

        static Moment M(string id, Func<BattleSession, bool> when, Func<BattleSession, Pin> point = null, Func<Since, bool> done = null,
            string card = null, Phase @in = Phase.Player, bool turnStart = false) => new Moment(id, @in, when, point, done, card, turnStart);

        // The selected ally while its action bar is up (BattleScreen.Slots).
        static Unit Sel(BattleSession s) => s.SelectedUnit is Unit u && !u.Acted ? u : null;
        static Unit Prey(Battle b) => b.EatTarget is int id ? b.Find(id) : null;

        static Hex? Prop(BattleSession s, Terrain t) => Sel(s) is Unit u ? s.Battle.Board.Cells.Where(h => s.Battle.Board.At(h) == t && s.Battle.CanUse(u, h)).Cast<Hex?>().FirstOrDefault() : null;
        static int Props(Battle b, Terrain t) => b.Board.Cells.Count(h => b.Board.At(h) == t);
        static Moment PropRow(string id, Terrain t) =>
            M(id, s => Prop(s, t) != null, s => Pin.At(Prop(s, t), Props(s.Battle, t)), x => Props(x.B, t) < x.Pin.Count);

        static Hex? Tower(BattleSession s) => Sel(s) is Unit u && u.Rng >= 2 && !u.Moved
            ? s.Battle.Reach(u).Keys.Where(h => s.Battle.Board.At(h) == Terrain.Tower && s.Battle.OccupantAt(h) == Occupant.Empty).Cast<Hex?>().FirstOrDefault()
            : null;

        static readonly Moment[] all =
        {
            M("place", s => !s.Battle.Reinforcing, @in: Phase.Deploy),
            M("reinforce", s => s.Battle.Reinforcing, @in: Phase.Deploy),
            M("move", s => s.Battle.Allies.Any(u => u.MovedDist == 0 && !u.Moved && !u.Acted), done: x => x.Did("Move", "Swap")),
            M("shoot", s => Sel(s)?.Rng >= 2, done: x => x.Did("Attack", u => u?.Rng >= 2)),
            M("attack", s => Sel(s) is Unit u && s.Battle.Enemies.Any(e => !e.Asleep && s.Battle.InRange(u, u.Pos, e.Pos)), done: x => x.Did("Attack")),
            M("target", s => Prey(s.Battle) != null, s => Pin.Of(Prey(s.Battle)), x => x.Did("Execute")),
            M("wake", s => s.Battle.Vampire is Unit v && !v.Asleep && Prey(s.Battle) == null, s => Pin.Of(s.Battle.Vampire), card: "rule:light"),
            M("corpse", s => s.Battle.Corpses.Count > 0, s => Pin.Of(s.Battle.Corpses[0]), x => x.CorpseGone, "rule:turn"),
            M("spawn", s => s.Battle.Units.Any(u => u.Role == Role.Spawn), s => Pin.Of(s.Battle.Units.First(u => u.Role == Role.Spawn)), x => x.Unit == null),
            M("moon", s => s.Battle.Stage.HasBoss && s.Battle.Moon >= 1, card: "rule:moon", turnStart: true),
            M("end", s => Sel(s) == null && s.Battle.Allies.Any(u => u.MovedDist > 0 || u.Moved || u.Acted)),
            M("look", s => s.Battle.Turn >= 2 && s.Battle.Enemies.Any(e => !e.Asleep), done: x => x.Signed(Sign.Alt)),
            M("camera", s => s.Battle.Board.Rows > LongRows, done: x => x.Signed(Sign.Camera)),
            PropRow("brazier", Terrain.Brazier),
            M("tower", s => Tower(s) != null, s => Pin.At(Tower(s)), x => x.Did("Move", u => u != null && u.Rng >= 2 && x.B.Board.At(u.Pos) == Terrain.Tower)),
            PropRow("rock", Terrain.Boulder),
            PropRow("fence", Terrain.Fence),
            PropRow("barrel", Terrain.Keg),
            M("bury", s => Sel(s) is Unit u && s.Battle.Corpses.Any(c => s.Battle.CanBury(u, c)), s => Pin.Of(s.Battle.Corpses.First(c => s.Battle.CanBury(Sel(s), c))), x => x.Did("Bury")),
            M("mound", s => Sel(s) is Unit u && u.Has(Ability.Mound) && s.Battle.MoundsLeft(u) > 0, done: x => x.Did("HeapMound")),
            M("trap", s => Sel(s) is Unit u && u.Has(Ability.Trap) && s.Battle.TrapsLeft(u) > 0, done: x => x.Did("SetTrap")),
            M("mend", s => Sel(s) is Unit u && u.Has(Ability.Mend) && s.Battle.Allies.Any(a => a != u && a.Hp < a.MaxHp), done: x => x.Did("Mend")),
            M("lamp", s => Sel(s) is Unit u && u.Has(Ability.Lamp) && s.Battle.LampsLeft(u) > 0, done: x => x.Did("SetLamp")),
        };

        public static IEnumerable<string> Ids => all.Select(m => m.Id);
        public static string Next(BattleSession s, Func<string, bool> seen) => all.FirstOrDefault(m => !seen(m.SeenId) && On(m.Id, s))?.Id;
        public static bool On(string id, BattleSession s) => Of(id) is Moment m && m.In == s.Battle.Phase && m.When(s);
        public static Hex? At(string id, BattleSession s) => Of(id).Point(s).Now(s.Battle);
    }

    // One battle's tutorial (tutorial.md 1, 3-2, 4). A new battle, retry or load makes a new one, so nothing carries over (4-7).
    public sealed class Tutorial
    {
        public const float LockSeconds = 1f;

        readonly Campaign campaign;
        readonly Func<string, bool> hasClip;
        Pin windowPin, pin;
        float openedAt;
        Sign signs;
        // Orders.Count when the last self-opened window closed; -1 lets the first window open with no action before it.
        int closedAt = -1;
        (int, Phase, bool) linePhase;
        int startTurn = -1;
        Moment[] heldAtStart = Array.Empty<Moment>();

        public Tutorial(Campaign campaign, Func<string, bool> hasClip) { this.campaign = campaign; this.hasClip = hasClip; }

        public Moment Window { get; private set; }
        // The window was reopened from the line: no lock, and closing it changes nothing (4-6).
        public bool Again { get; private set; }
        public Moment Line { get; private set; }
        public Hex? Ring(Battle b) => Line == null ? null : pin.Now(b);

        static (int, Phase, bool) PhaseOf(Battle b) => (b.Turn, b.Phase, b.Reinforcing);

        // Call whenever the battle or the screen changed. quiet: tutorial.md 1-3's windows and playback lines; the phase line is checked here.
        public void Step(BattleSession s, bool quiet, float now)
        {
            var b = s.Battle;
            var last = b.Orders.Count > 0 ? b.Orders[b.Orders.Count - 1] : null;
            if (b.Phase == Phase.Player && (last == "Start" || last == "EndTurn") && startTurn != b.Turn)
            {
                startTurn = b.Turn;
                heldAtStart = Guide.All.Where(m => m.TurnStart && m.When(s)).ToArray();
            }
            if (Line != null && (PhaseOf(b) != linePhase || Line.Done(new Since(s, pin, closedAt, signs)))) Line = null;
            if (Window != null || !quiet || b.Orders.Count == closedAt) return;
            var next = Guide.All.FirstOrDefault(m => m.In == b.Phase && hasClip(m.Id) && !campaign.Saw(m.SeenId)
                && (!m.TurnStart || (startTurn == b.Turn && heldAtStart.Contains(m))) && m.When(s));
            if (next == null) return;
            Window = next;
            Again = false;
            openedAt = now;
            windowPin = next.Point(s);
        }

        public bool CanClose(float now) => Window != null && (Again || now - openedAt >= LockSeconds);

        // Every close input (button, Space, Enter, Esc). Returns true when the campaign changed and must be saved.
        public bool Close(BattleSession s, float now)
        {
            if (!CanClose(now)) return false;
            var m = Window;
            Window = null;
            if (Again) { Again = false; return false; }
            campaign.SeeRule(m.SeenId);
            if (m.Card != null) campaign.SeeRule(m.Card);
            Line = m;
            pin = windowPin;
            signs = Sign.None;
            closedAt = s.Battle.Orders.Count;
            linePhase = PhaseOf(s.Battle);
            return true;
        }

        public void Reopen(float now)
        {
            if (Line == null || Window != null) return;
            Window = Line;
            Again = true;
            openedAt = now;
        }

        public void Raise(Sign what)
        {
            if (Line != null) signs |= what;
        }

        // tutorial.md 8: the setting went off.
        public void Clear() { Window = null; Line = null; Again = false; }
    }

    // tutorial.md 6-1: <b>bold</b> and [key] or [mouse] pictures, split into words for wrapping.
    public static class HowtoText
    {
        public enum Kind { Text, Bold, Key, Mouse }

        public readonly struct Run
        {
            public readonly Kind Kind;
            public readonly string Text;
            public Run(Kind kind, string text) { Kind = kind; Text = text; }
        }

        public static readonly string[] Mice = { "LMB", "RMB", "MMB", "WHEEL" };

        public static IReadOnlyList<IReadOnlyList<Run>> Words(string line)
        {
            var words = new List<IReadOnlyList<Run>>();
            var word = new List<Run>();
            var text = new StringBuilder();
            var bold = false;
            void Flush()
            {
                if (text.Length > 0) word.Add(new Run(bold ? Kind.Bold : Kind.Text, text.ToString()));
                text.Clear();
            }
            for (var i = 0; i < line.Length; i++)
            {
                if (string.CompareOrdinal(line, i, "<b>", 0, 3) == 0)
                {
                    if (bold) throw new FormatException("nested <b> in: " + line);
                    Flush();
                    bold = true;
                    i += 2;
                }
                else if (string.CompareOrdinal(line, i, "</b>", 0, 4) == 0)
                {
                    if (!bold) throw new FormatException("stray </b> in: " + line);
                    Flush();
                    bold = false;
                    i += 3;
                }
                else if (line[i] == '[')
                {
                    var end = line.IndexOf(']', i);
                    if (end < 0) throw new FormatException("unclosed [ in: " + line);
                    var name = line.Substring(i + 1, end - i - 1);
                    if (name.Length == 0) throw new FormatException("empty [] in: " + line);
                    Flush();
                    word.Add(new Run(Mice.Contains(name) ? Kind.Mouse : Kind.Key, name));
                    i = end;
                }
                else if (line[i] == ' ')
                {
                    Flush();
                    if (word.Count > 0) words.Add(word);
                    word = new List<Run>();
                }
                else text.Append(line[i]);
            }
            if (bold) throw new FormatException("unclosed <b> in: " + line);
            Flush();
            if (word.Count > 0) words.Add(word);
            return words;
        }
    }
}
