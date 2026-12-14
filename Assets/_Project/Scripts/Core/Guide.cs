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
        // Opens alone during the phase instead of in the phase's bundle (tutorial.md 2, 도중).
        public readonly bool Midway;

        internal Moment(string id, Phase @in, Func<BattleSession, bool> when, Func<BattleSession, Pin> point, Func<Since, bool> done, string card, bool midway)
        {
            Id = id; In = @in; When = when; Point = point ?? (_ => Pin.None); Done = done ?? (_ => false); Card = card; Midway = midway;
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
            string card = null, Phase @in = Phase.Player, bool midway = false) => new Moment(id, @in, when, point, done, card, midway);

        // tutorial.md 2: an ally that has not acted (행동 전 아군). Conditions read the whole board, since nothing is selected when a phase starts.
        static IEnumerable<Unit> Ready(Battle b) => b.Allies.Where(u => !u.Acted);
        static bool Can(Battle b, Ability a, Func<Unit, bool> left) => Ready(b).Any(u => u.Has(a) && left(u));
        static Unit Prey(Battle b) => b.EatTarget is int id ? b.Find(id) : null;

        static Hex? Prop(Battle b, Terrain t) => b.Board.Cells.Where(h => b.Board.At(h) == t && b.Allies.Any(u => b.CanUse(u, h))).Cast<Hex?>().FirstOrDefault();
        static int Props(Battle b, Terrain t) => b.Board.Cells.Count(h => b.Board.At(h) == t);
        static Moment PropRow(string id, Terrain t) =>
            M(id, s => Prop(s.Battle, t) != null, s => Pin.At(Prop(s.Battle, t), Props(s.Battle, t)), x => Props(x.B, t) < x.Pin.Count);

        static Hex? Tower(Battle b) => Ready(b).Where(u => u.Rng >= 2 && !u.Moved).SelectMany(u => b.Reach(u).Keys)
            .Where(h => b.Board.At(h) == Terrain.Tower && b.OccupantAt(h) == Occupant.Empty).Cast<Hex?>().FirstOrDefault();
        static Corpse Buriable(Battle b) => b.Corpses.FirstOrDefault(c => b.Allies.Any(u => b.CanBury(u, c)));

        static readonly Moment[] all =
        {
            M("place", s => !s.Battle.Reinforcing, @in: Phase.Deploy),
            M("reinforce", s => s.Battle.Reinforcing, @in: Phase.Deploy),
            M("move", s => s.Battle.Allies.Any(u => u.MovedDist == 0 && !u.Moved && !u.Acted), done: x => x.Did("Move", "Swap")),
            M("shoot", s => Ready(s.Battle).Any(u => u.Rng >= 2), done: x => x.Did("Attack", u => u?.Rng >= 2)),
            M("attack", s => Ready(s.Battle).Any() && s.Battle.Enemies.Any(e => !e.Asleep), done: x => x.Did("Attack")),
            M("target", s => Prey(s.Battle) != null, s => Pin.Of(Prey(s.Battle)), x => x.Did("Execute")),
            M("wake", s => s.Battle.Vampire is Unit v && !v.Asleep && Prey(s.Battle) == null, s => Pin.Of(s.Battle.Vampire), card: "rule:light"),
            M("corpse", s => s.Battle.Corpses.Count > 0, s => Pin.Of(s.Battle.Corpses[0]), x => x.CorpseGone, "rule:turn"),
            M("spawn", s => s.Battle.Units.Any(u => u.Role == Role.Spawn), s => Pin.Of(s.Battle.Units.First(u => u.Role == Role.Spawn)), x => x.Unit == null),
            M("moon", s => s.Battle.Stage.HasBoss && s.Battle.Moon >= 1, card: "rule:moon"),
            M("end", s => s.Battle.Allies.Any() && s.Battle.AlliesToAct == 0, midway: true),
            M("look", s => s.Battle.Turn >= 2 && s.Battle.Enemies.Any(e => !e.Asleep), done: x => x.Signed(Sign.Alt)),
            M("camera", s => s.Battle.Board.Rows > LongRows, done: x => x.Signed(Sign.Camera)),
            PropRow("brazier", Terrain.Brazier),
            M("tower", s => Tower(s.Battle) != null, s => Pin.At(Tower(s.Battle)), x => x.Did("Move", u => u != null && u.Rng >= 2 && x.B.Board.At(u.Pos) == Terrain.Tower)),
            PropRow("rock", Terrain.Boulder),
            PropRow("fence", Terrain.Fence),
            PropRow("barrel", Terrain.Keg),
            M("bury", s => Buriable(s.Battle) != null, s => Pin.Of(Buriable(s.Battle)), x => x.Did("Bury")),
            M("mound", s => Can(s.Battle, Ability.Mound, u => s.Battle.MoundsLeft(u) > 0), done: x => x.Did("HeapMound")),
            M("trap", s => Can(s.Battle, Ability.Trap, u => s.Battle.TrapsLeft(u) > 0), done: x => x.Did("SetTrap")),
            M("mend", s => Can(s.Battle, Ability.Mend, u => s.Battle.Allies.Any(a => a != u && a.Hp < a.MaxHp)), done: x => x.Did("Mend")),
            M("lamp", s => Can(s.Battle, Ability.Lamp, u => s.Battle.LampsLeft(u) > 0), done: x => x.Did("SetLamp")),
        };
    }

    // A moment as one page of a guide window, with the cell its line rings, both taken when the window opened.
    public readonly struct Page
    {
        public readonly Moment Moment;
        public readonly Pin Pin;
        public Page(Moment moment, Pin pin) { Moment = moment; Pin = pin; }
    }

    // One guide window (tutorial.md 3-3, 3-4): a phase's bundle, a midway moment, or the shown line's page reopened (Again).
    public sealed class Pages
    {
        public readonly IReadOnlyList<Page> All;
        // Reopened from the line: no lock, and closing it changes nothing (4-6).
        public readonly bool Again;
        public int At { get; internal set; }

        public Pages(IReadOnlyList<Page> all, bool again = false) { All = all; Again = again; }

        public Moment Moment => All[At].Moment;
        public bool Last => At == All.Count - 1;
    }

    // One battle's tutorial (tutorial.md 1, 3, 4). A new battle, retry or load makes a new one, so nothing carries over (4-7).
    public sealed class Tutorial
    {
        public const float LockSeconds = 1f;
        public const int MostPages = 3;

        static readonly Moment End = Guide.Of("end");

        readonly Campaign campaign;
        readonly Func<string, bool> hasClip;
        // The phase whose bundle was gathered, empty or not (1-4).
        (int, Phase, bool) bundled = (-1, Phase.Deploy, false);
        int ordersRead;
        float shownAt;
        // The closed window's seen pages in table order; the first is the line on show (4-1).
        readonly List<Page> lines = new List<Page>();
        (int, Phase, bool) linePhase;
        int lineFrom;
        Sign signs;

        public Tutorial(Campaign campaign, Func<string, bool> hasClip) { this.campaign = campaign; this.hasClip = hasClip; }

        public Pages Window { get; private set; }
        public Moment Line => lines.Count > 0 ? lines[0].Moment : null;
        public Hex? Ring(Battle b) => lines.Count > 0 ? lines[0].Pin.Now(b) : null;

        static (int, Phase, bool) PhaseOf(Battle b) => (b.Turn, b.Phase, b.Reinforcing);

        IEnumerable<Moment> Offered(BattleSession s, bool midway) =>
            Guide.All.Where(m => m.Midway == midway && m.In == s.Battle.Phase && hasClip(m.Id) && !campaign.Saw(m.SeenId) && m.When(s));

        // Call whenever the battle or the screen changed. quiet: tutorial.md 1-3 and the guide setting. Returns true when the campaign changed and must be saved.
        public bool Step(BattleSession s, bool quiet, float now)
        {
            var b = s.Battle;
            var changed = SawEndTurn(b);
            var phase = PhaseOf(b);
            lines.RemoveAll(p => phase != linePhase || p.Moment.Done(new Since(s, p.Pin, lineFrom, signs)));
            if (Window != null || !quiet) return changed;
            if (bundled != phase)
            {
                bundled = phase;
                var bundle = Offered(s, false).Take(MostPages).ToArray();
                if (bundle.Length > 0) { Open(s, bundle, now); return changed; }
            }
            var midway = Offered(s, true).FirstOrDefault();
            if (midway != null) Open(s, new[] { midway }, now);
            return changed;
        }

        // tutorial.md 2 end: a player who has ended a turn never needs that window, whatever the guide setting.
        bool SawEndTurn(Battle b)
        {
            var ended = b.Orders.Skip(ordersRead).Contains("EndTurn");
            ordersRead = b.Orders.Count;
            if (!ended || campaign.Saw(End.SeenId)) return false;
            campaign.SeeRule(End.SeenId);
            return true;
        }

        void Open(BattleSession s, IEnumerable<Moment> moments, float now)
        {
            Window = new Pages(moments.Select(m => new Page(m, m.Point(s))).ToArray());
            shownAt = now;
        }

        public bool CanTurn(float now) => Window != null && (Window.Again || now - shownAt >= LockSeconds);

        // tutorial.md 3-3: the button, Space and Enter turn the page or close on the last; Esc (skip) closes and leaves the rest unseen.
        // Returns true when the campaign changed and must be saved.
        public bool Turn(BattleSession s, float now, bool skip)
        {
            if (!CanTurn(now)) return false;
            var w = Window;
            if (w.Again) { Window = null; return false; }
            campaign.SeeRule(w.Moment.SeenId);
            if (w.Moment.Card != null) campaign.SeeRule(w.Moment.Card);
            if (!skip && !w.Last)
            {
                w.At++;
                shownAt = now;
                return true;
            }
            Window = null;
            lines.Clear();
            lines.AddRange(w.All.Take(w.At + 1));
            lineFrom = s.Battle.Orders.Count;
            linePhase = PhaseOf(s.Battle);
            signs = Sign.None;
            return true;
        }

        public void Reopen(float now)
        {
            if (lines.Count == 0 || Window != null) return;
            Window = new Pages(new[] { lines[0] }, true);
            shownAt = now;
        }

        public void Raise(Sign what)
        {
            if (lines.Count > 0) signs |= what;
        }

        // tutorial.md 8: the setting went off.
        public void Clear()
        {
            Window = null;
            lines.Clear();
        }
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
