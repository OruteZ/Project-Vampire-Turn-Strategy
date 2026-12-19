using System;
using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Core
{
    // Rules only (hex-grid.md 1-0): Rock blocks walking and shots, Gap blocks walking only. What a blocked cell looks like is the stage's look map.
    // From Tower on: things on a tile the player can use (docs/systems/props.md). Boulder blocks like Rock, Keg and Fence like Gap.
    public enum Terrain { Plain, Rock, Torch, Sun, Deploy, Rough, Gap, Outside, Tower, Brazier, Boulder, Keg, Fence }
    public enum Side { Ally, Enemy }
    public enum Occupant { Empty, Ally, Enemy, Corpse }

    public sealed class Board
    {
        public readonly int Cols, Rows;
        readonly Terrain[,] terrain;

        public Board(string[] map)
        {
            Rows = map.Length;
            Cols = map[0].Length;
            terrain = new Terrain[Cols, Rows];
            for (var r = 0; r < Rows; r++)
                for (var c = 0; c < Cols; c++)
                    terrain[c, r] = Parse(map[r][c]);
        }

        static Terrain Parse(char ch) => ch switch
        {
            '.' => Terrain.Plain,
            '#' => Terrain.Rock,
            'X' => Terrain.Outside,
            'T' => Terrain.Torch,
            'S' => Terrain.Sun,
            'd' => Terrain.Deploy,
            ',' => Terrain.Rough,
            '_' => Terrain.Gap,
            'W' => Terrain.Tower,
            'B' => Terrain.Brazier,
            'O' => Terrain.Boulder,
            'P' => Terrain.Keg,
            '=' => Terrain.Fence,
            _ => throw new ArgumentException("unknown map tile '" + ch + "'"),
        };

        // docs/systems/triggers.md 1-4: a door becomes plain ground when its trigger takes effect.
        public void Open(Hex h) => terrain[h.Col, h.Row] = Terrain.Plain;
        public void Kindle(Hex h) => terrain[h.Col, h.Row] = Terrain.Torch;

        // docs/content/units.md 3-2: a lamplighter's lamp lights hexes within its radius; a mound is a gap.
        readonly Dictionary<Hex, int> lamps = new Dictionary<Hex, int>();
        public IReadOnlyDictionary<Hex, int> Lamps => lamps;
        public void SetLamp(Hex h, int radius) => lamps[h] = radius;
        public void Heap(Hex h) => terrain[h.Col, h.Row] = Terrain.Gap;

        // Row by row; callers that break ties by order (nearest cell, first free deploy cell) rely on it.
        public IEnumerable<Hex> Cells
        {
            get
            {
                for (var r = 0; r < Rows; r++)
                    for (var c = 0; c < Cols; c++)
                        if (terrain[c, r] != Terrain.Outside) yield return new Hex(c, r);
            }
        }

        bool InRectangle(Hex h) => h.Col >= 0 && h.Col < Cols && h.Row >= 0 && h.Row < Rows;
        public bool InBounds(Hex h) => InRectangle(h) && At(h) != Terrain.Outside;
        public Terrain At(Hex h) => terrain[h.Col, h.Row];
        public bool Walkable(Hex h) => InBounds(h) && At(h) != Terrain.Rock && At(h) != Terrain.Gap && At(h) < Terrain.Boulder;

        public List<Hex> Neighbors(Hex h)
        {
            var result = new List<Hex>(6);
            foreach (var n in h.AllNeighbors())
                if (InBounds(n)) result.Add(n);
            return result;
        }

        // docs/content/units.md 3-2 등불 든 이: where the living lamplighters stand; the battle fills it in.
        internal Func<IEnumerable<Hex>> Bearers;

        // carried: false leaves out the light lamplighters carry, as the vampire's "every ally is lit" count does (full-moon.md 4).
        public bool Lit(Hex h, bool carried = true)
        {
            if (!InBounds(h)) return false;
            if (At(h) == Terrain.Sun || At(h) == Terrain.Torch) return true;
            foreach (var n in Neighbors(h))
                if (At(n) == Terrain.Torch) return true;
            foreach (var l in lamps)
                if (Hex.Distance(l.Key, h) <= l.Value) return true;
            return carried && Bearers != null && Bearers().Any(b => Hex.Distance(b, h) <= 1);
        }

        public bool Blocked(Hex h, Side side, Func<Hex, Occupant> occupant)
        {
            if (!Walkable(h)) return true;
            var o = occupant(h);
            return o == Occupant.Corpse
                || (o == Occupant.Ally && side != Side.Ally)
                || (o == Occupant.Enemy && side != Side.Enemy);
        }

        // Shots cannot cut across the scenery between bends in the road. Gaps still let shots through.
        // A line that runs exactly along an edge is nudged to each side in turn, and either side being open is enough.
        public bool Sees(Hex a, Hex b)
        {
            var n = Hex.Distance(a, b);
            if (n <= 1) return true;
            return Wall(a, b, n, 1e-6) == null || Wall(a, b, n, -1e-6) == null;
        }

        // The first wall on the line that Sees tries first, when the shot is blocked (ui-style.md 8-6 4).
        public Hex? Blocker(Hex a, Hex b) => Sees(a, b) ? null : Wall(a, b, Hex.Distance(a, b), 1e-6);

        Hex? Wall(Hex a, Hex b, int n, double nudge)
        {
            double aq = a.Col, ar = a.Row - (a.Col - (a.Col & 1)) / 2, bq = b.Col, br = b.Row - (b.Col - (b.Col & 1)) / 2;
            for (var i = 1; i < n; i++)
            {
                var t = (double)i / n;
                double q = aq + (bq - aq) * t + nudge, r = ar + (br - ar) * t + 2 * nudge, s = -q - r;
                double rq = Math.Round(q), rr = Math.Round(r), rs = Math.Round(s);
                double dq = Math.Abs(rq - q), dr = Math.Abs(rr - r), ds = Math.Abs(rs - s);
                if (dq > dr && dq > ds) rq = -rr - rs; else if (dr > ds) rr = -rq - rs;
                int col = (int)rq, row = (int)rr + (col - (col & 1)) / 2;
                var h = new Hex(col, row);
                if (InRectangle(h) && At(h) is Terrain.Rock or Terrain.Boulder or Terrain.Outside) return h;
            }
            return null;
        }

        public int Cost(Hex h) => At(h) == Terrain.Rough ? 2 : 1;

        public List<(Hex hex, int steps)> Reachable(Hex from, int mov, Side side, Func<Hex, Occupant> occupant, bool freeStep = true) =>
            Flood(new[] { from }, mov, side, occupant, false, null, freeStep)
                .Where(r => r.hex == from || occupant(r.hex) == Occupant.Empty).ToList();

        // An unreachable goal returns just the goal.
        public List<Hex> PathTo(Hex from, Hex to, Side side, Func<Hex, Occupant> occupant)
        {
            var prev = new Dictionary<Hex, Hex>();
            foreach (var (h, _) in Flood(new[] { from }, int.MaxValue, side, occupant, false, prev))
                if (h == to) break;
            if (!prev.ContainsKey(to)) return new List<Hex> { to };
            var path = new List<Hex>();
            for (var k = to; k != from; k = prev[k]) path.Insert(0, k);
            return path;
        }

        // Cost of walking from each hex to the nearest source.
        public Dictionary<Hex, int> DistField(IEnumerable<Hex> sources, Side side, Func<Hex, Occupant> occupant) =>
            Flood(sources, int.MaxValue, side, occupant, true, null).ToDictionary(r => r.hex, r => r.steps);

        // Costs are 1 or 2, so FIFO buckets by cost (Dial) keep the old BFS tie order when there is no rough ground.
        IEnumerable<(Hex hex, int steps)> Flood(IEnumerable<Hex> starts, int limit, Side side, Func<Hex, Occupant> occupant, bool toStarts, Dictionary<Hex, Hex> prev, bool freeStep = true)
        {
            var dist = new Dictionary<Hex, int>();
            var buckets = new List<Queue<Hex>>();
            void Push(Hex h, int d)
            {
                while (buckets.Count <= d) buckets.Add(new Queue<Hex>());
                buckets[d].Enqueue(h);
            }
            foreach (var s in starts)
            {
                if (dist.ContainsKey(s)) continue;
                dist[s] = 0;
                if (prev != null) prev[s] = s;
                Push(s, 0);
            }
            for (var d = 0; d < buckets.Count; d++)
                while (buckets[d].Count > 0)
                {
                    var h = buckets[d].Dequeue();
                    if (dist[h] != d) continue;
                    yield return (h, d);
                    foreach (var n in Neighbors(h))
                    {
                        if (Blocked(n, side, occupant)) continue;
                        var nd = d + Cost(toStarts ? h : n);
                        // Most units move 1, so the first step is always allowed or rough ground would wall them in (hex-grid.md 1).
                        if (freeStep && d == 0 && nd > limit && limit > 0) nd = limit;
                        if (nd > limit || (dist.TryGetValue(n, out var old) && old <= nd)) continue;
                        dist[n] = nd;
                        if (prev != null) prev[n] = h;
                        Push(n, nd);
                    }
                }
        }
    }
}
