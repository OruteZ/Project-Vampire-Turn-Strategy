using System;
using System.Collections.Generic;
using System.Linq;

namespace VampireSpawn.Core
{
    // Rules only (hex-grid.md 1-0): Rock blocks walking and shots, Gap blocks walking only. What a blocked cell looks like is the stage's look map.
    // From Tower on: things on a tile the player can use (docs/systems/props.md). Boulder blocks like Rock; Keg, Fence and Mound like Gap.
    public enum Terrain { Plain, Rock, Torch, Sun, Deploy, Rough, Gap, Outside, Tower, Brazier, Boulder, Keg, Fence, Mound }
    public enum Side { Ally, Enemy }
    public enum Occupant { Empty, Ally, Enemy, Corpse }

    public sealed class Board
    {
        public readonly int Cols, Rows;
        readonly Terrain[] terrain; // by Index
        // Six indexes a hex in Hex.Around order, -1 off the rectangle. Never changes, so copies share it.
        readonly int[] near;

        public Board(string[] map)
        {
            Rows = map.Length;
            Cols = map[0].Length;
            terrain = new Terrain[Cols * Rows];
            near = new int[Cols * Rows * 6];
            for (var r = 0; r < Rows; r++)
                for (var c = 0; c < Cols; c++)
                {
                    var at = Index(new Hex(c, r));
                    terrain[at] = Parse(map[r][c]);
                    for (var i = 0; i < 6; i++)
                    {
                        var (dc, dr) = Hex.Around(c)[i];
                        var n = new Hex(c + dc, r + dr);
                        near[at * 6 + i] = InRectangle(n) ? Index(n) : -1;
                    }
                }
        }

        internal Board(Board o)
        {
            Cols = o.Cols; Rows = o.Rows;
            terrain = (Terrain[])o.terrain.Clone();
            near = o.near;
            foreach (var l in o.lamps) lamps[l.Key] = l.Value;
            foreach (var w in o.worn) worn[w.Key] = w.Value;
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
        public void Open(Hex h) { terrain[Index(h)] = Terrain.Plain; worn.Remove(h); }
        public void Kindle(Hex h) => terrain[Index(h)] = Terrain.Torch;

        // docs/content/units.md 3-2: a lamplighter's lamp lights hexes within its radius.
        readonly Dictionary<Hex, int> lamps = new Dictionary<Hex, int>();
        public IReadOnlyDictionary<Hex, int> Lamps => lamps;
        public void SetLamp(Hex h, int radius) => lamps[h] = radius;
        public void Heap(Hex h) => terrain[Index(h)] = Terrain.Mound;

        // docs/systems/props.md 6: a fence or a mound stands until blows wear it down.
        readonly Dictionary<Hex, int> worn = new Dictionary<Hex, int>();
        public static int Toughness(Terrain t) => t == Terrain.Fence ? Battle.FenceHp : t == Terrain.Mound ? Battle.MoundHp : 0;
        public bool Breakable(Hex h) => InBounds(h) && Toughness(At(h)) > 0;
        public int HpAt(Hex h) => Toughness(At(h)) - (worn.TryGetValue(h, out var n) ? n : 0);
        public void Wear(Hex h, int damage) => worn[h] = Toughness(At(h)) - HpAt(h) + damage;

        // This board with every fence and mound out of the way.
        internal Board Cleared()
        {
            var open = new Board(this);
            for (var i = 0; i < terrain.Length; i++) if (Toughness(terrain[i]) > 0) open.terrain[i] = Terrain.Plain;
            return open;
        }

        // Row by row; callers that break ties by order (nearest cell, first free deploy cell) rely on it.
        public IEnumerable<Hex> Cells
        {
            get
            {
                for (var r = 0; r < Rows; r++)
                    for (var c = 0; c < Cols; c++)
                        if (terrain[r * Cols + c] != Terrain.Outside) yield return new Hex(c, r);
            }
        }

        bool InRectangle(Hex h) => h.Col >= 0 && h.Col < Cols && h.Row >= 0 && h.Row < Rows;
        public bool InBounds(Hex h) => InRectangle(h) && At(h) != Terrain.Outside;
        public Terrain At(Hex h) => terrain[Index(h)];
        public bool Walkable(Hex h) => InBounds(h) && At(h) != Terrain.Rock && At(h) != Terrain.Gap && At(h) < Terrain.Boulder;

        public List<Hex> Neighbors(Hex h)
        {
            var result = new List<Hex>(6);
            foreach (var n in h.AllNeighbors())
                if (InBounds(n)) result.Add(n);
            return result;
        }

        // docs/art/vfx.md 4: the open neighbour of `at` that lies most toward `from`; null when none is open.
        public Hex? Beside(Hex at, Hex from, Func<Hex, bool> taken) =>
            Neighbors(at).Where(h => Walkable(h) && !taken(h)).OrderByDescending(h => Hex.Dot(at, h, from)).Cast<Hex?>().FirstOrDefault();

        // docs/content/units.md 3-2 등불 든 이: where the living lamplighters stand; the battle fills it in.
        internal Func<IEnumerable<Hex>> Bearers;

        public bool Lit(Hex h)
        {
            if (!InBounds(h)) return false;
            if (At(h) == Terrain.Sun || At(h) == Terrain.Torch) return true;
            foreach (var n in Near(Index(h)))
                if (n >= 0 && terrain[n] == Terrain.Torch) return true;
            foreach (var l in lamps)
                if (Hex.Distance(l.Key, h) <= l.Value) return true;
            return Bearers != null && Bearers().Any(b => Hex.Distance(b, h) <= 1);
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
            Reachable(from, mov, side, Grid(occupant), freeStep);

        internal List<(Hex hex, int steps)> Reachable(Hex from, int mov, Side side, Occupant[] grid, bool freeStep = true)
        {
            var order = new List<(Hex hex, int steps)>();
            Flood(One(from), mov, side, grid, false, order, null, freeStep);
            var kept = 0;
            for (var i = 0; i < order.Count; i++)
                if (order[i].hex == from || grid[Index(order[i].hex)] == Occupant.Empty) order[kept++] = order[i];
            order.RemoveRange(kept, order.Count - kept);
            return order;
        }

        // An unreachable goal returns just the goal.
        public List<Hex> PathTo(Hex from, Hex to, Side side, Func<Hex, Occupant> occupant) => PathTo(from, to, side, Grid(occupant));

        internal List<Hex> PathTo(Hex from, Hex to, Side side, Occupant[] grid)
        {
            var prev = Scratch(ref prevs, Cols * Rows);
            var dist = Flood(One(from), int.MaxValue, side, grid, false, null, prev, true, to);
            if (!InRectangle(to) || dist[Index(to)] == Far) return new List<Hex> { to };
            var path = new List<Hex>();
            for (var k = Index(to); k != Index(from); k = prev[k]) path.Add(HexAt(k));
            path.Reverse();
            return path;
        }

        // Hexes to the nearest source by Index, Far where there is no way. Rough ground counts one and nobody is in the way.
        internal int[] Steps(IEnumerable<Hex> sources)
        {
            var dist = new int[Cols * Rows];
            Array.Fill(dist, Far);
            var queue = new Queue<int>();
            foreach (var h in sources) if (dist[Index(h)] != 0) { dist[Index(h)] = 0; queue.Enqueue(Index(h)); }
            while (queue.Count > 0)
            {
                var i = queue.Dequeue();
                foreach (var n in Near(i))
                    if (n >= 0 && dist[n] == Far && Walkable(HexAt(n))) { dist[n] = dist[i] + 1; queue.Enqueue(n); }
            }
            return dist;
        }

        // Cost of walking from each hex to the nearest source.
        public Dictionary<Hex, int> DistField(IEnumerable<Hex> sources, Side side, Func<Hex, Occupant> occupant)
        {
            var order = new List<(Hex hex, int steps)>();
            var from = new List<int>();
            foreach (var h in sources) from.Add(Index(h));
            Flood(from, int.MaxValue, side, Grid(occupant), true, order, null);
            return order.ToDictionary(r => r.hex, r => r.steps);
        }

        // The same by Index(hex), Far where no source can be reached. Stops at the hexes of until nearest to a source: only the smallest distance among them is right.
        // Good until the next search on this thread.
        internal int[] DistGrid(List<int> sources, Side side, Occupant[] grid, List<(Hex hex, int steps)> until) =>
            Flood(sources, int.MaxValue, side, grid, true, null, null, until: until);

        internal const int Far = int.MaxValue;
        internal int Index(Hex h) => h.Row * Cols + h.Col;
        internal Hex HexAt(int i) => new Hex(i % Cols, i / Cols);
        internal ReadOnlySpan<int> Near(int i) => new ReadOnlySpan<int>(near, i * 6, 6);
        internal Terrain At(int i) => terrain[i];

        // Working arrays kept between calls, one set a thread: the bot runs games side by side. Contents are left over from the last call.
        [ThreadStatic] static int[] prevs, queue, dists;
        [ThreadStatic] static bool[] marks;
        [ThreadStatic] static Occupant[] filled;
        [ThreadStatic] static List<int> one;
        static T[] Scratch<T>(ref T[] a, int size) => a != null && a.Length >= size ? a : a = new T[size];

        List<int> One(Hex h) { var l = one ??= new List<int>(); l.Clear(); l.Add(Index(h)); return l; }

        Occupant[] Grid(Func<Hex, Occupant> occupant)
        {
            var grid = Scratch(ref filled, Cols * Rows);
            for (var i = Cols * Rows - 1; i >= 0; i--) grid[i] = occupant(HexAt(i));
            return grid;
        }

        // Costs are 1 or 2, so FIFO buckets by cost (Dial) keep the old BFS tie order when there is no rough ground.
        // Three buckets are enough, and a hex enters a bucket at most once.
        int[] Flood(List<int> starts, int limit, Side side, Occupant[] grid, bool toStarts, List<(Hex hex, int steps)> order, int[] prev, bool freeStep = true, Hex? stop = null, List<(Hex hex, int steps)> until = null)
        {
            var size = Cols * Rows;
            var dist = Scratch(ref dists, size);
            Array.Fill(dist, Far, 0, size);
            bool[] wanted = null;
            if (until != null)
            {
                wanted = Scratch(ref marks, size);
                Array.Clear(wanted, 0, size);
                foreach (var (h, _) in until) wanted[Index(h)] = true;
            }
            var other = side == Side.Ally ? Occupant.Enemy : Occupant.Ally;
            var buckets = Scratch(ref queue, size * 3);
            Span<int> count = stackalloc int[3];
            foreach (var i in starts)
            {
                if (dist[i] == 0) continue;
                dist[i] = 0;
                if (prev != null) prev[i] = i;
                buckets[count[0]++] = i;
            }
            var goal = stop is Hex g && InRectangle(g) ? Index(g) : -1;
            var met = false;
            for (var d = 0; !met && count[0] + count[1] + count[2] > 0; d++)
            {
                var b = d % 3;
                for (var q = 0; q < count[b]; q++)
                {
                    var i = buckets[b * size + q];
                    if (dist[i] != d) continue;
                    order?.Add((HexAt(i), d));
                    if (i == goal) return dist;
                    if (wanted != null && wanted[i]) met = true;
                    // Nothing past the limit is kept, and every step costs at least one.
                    if (d >= limit) continue;
                    for (var k = i * 6; k < i * 6 + 6; k++)
                    {
                        var j = near[k];
                        if (j < 0 || dist[j] <= d) continue;
                        var t = terrain[j];
                        if (t == Terrain.Rock || t >= Terrain.Gap && t != Terrain.Tower && t != Terrain.Brazier) continue;
                        var o = grid[j];
                        if (o == Occupant.Corpse || o == other) continue;
                        var nd = d + (terrain[toStarts ? i : j] == Terrain.Rough ? 2 : 1);
                        // Most units move 1, so the first step is always allowed or rough ground would wall them in (hex-grid.md 1).
                        if (freeStep && d == 0 && nd > limit && limit > 0) nd = limit;
                        if (nd > limit || dist[j] <= nd) continue;
                        dist[j] = nd;
                        if (prev != null) prev[j] = i;
                        buckets[nd % 3 * size + count[nd % 3]++] = j;
                    }
                }
                count[b] = 0;
            }
            return dist;
        }
    }
}
