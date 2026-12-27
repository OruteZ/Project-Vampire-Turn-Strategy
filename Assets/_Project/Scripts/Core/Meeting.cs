using System;
using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Core
{
    // docs/ui/rule-cards.md 5: what the player has never met, introduced where it stands. A card id is "state:<key>" or "tile:<key>".
    public static class Meeting
    {
        public const int Near = 4;

        static readonly (string Card, Terrain On)[] Props =
        {
            ("tile:tower", Terrain.Tower), ("tile:fence", Terrain.Fence), ("tile:brazier", Terrain.Brazier),
            ("tile:boulder", Terrain.Boulder), ("tile:keg", Terrain.Keg),
        };

        public static string CardOf(Gimmick g) => "state:" + g.ToString().ToLowerInvariant();

        // more: false once this turn has had its card; what must be known this very turn still comes.
        public static (string Card, Hex At)? Next(Battle b, Func<string, bool> seen, bool more)
        {
            foreach (var m in b.Phase == Phase.Player ? Now(b).Concat(more ? Calm(b) : Enumerable.Empty<(string, Hex)>()) : Enumerable.Empty<(string, Hex)>())
                if (!seen(m.Item1)) return m;
            return null;
        }

        static IEnumerable<(string, Hex)> Now(Battle b)
        {
            if (b.Vampire is Unit v && v.Reeling) yield return ("state:reeling", v.Pos);
            var horn = b.Enemies.FirstOrDefault(e => b.Signals(e) && Met(b, e));
            if (horn != null) yield return ("state:horn", horn.Pos);
        }

        static IEnumerable<(string, Hex)> Calm(Battle b)
        {
            if (b.Vampire is Unit v && b.Gimmick != Gimmick.None && Met(b, v)) yield return (CardOf(b.Gimmick), v.Pos);
            foreach (var (card, on) in Props)
                foreach (var h in b.Board.Cells.Where(h => b.Board.At(h) == on && Close(b, h, Near)).Take(1))
                    yield return (card, h);
        }

        static bool Close(Battle b, Hex h, int reach) => b.Allies.Any(a => Hex.Distance(a.Pos, h) <= reach);
        static bool Met(Battle b, Unit e) => !e.Asleep && !b.WaitingForAlert(e) || Close(b, e.Pos, Near + 2);
    }
}
