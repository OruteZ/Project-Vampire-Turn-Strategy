using System;

namespace VampireSpawn.Core
{
    public readonly struct Hex : IEquatable<Hex>
    {
        public readonly int Col, Row;

        public Hex(int col, int row)
        {
            Col = col; Row = row;
        }

        // Flat-top, odd-q offset. Keep this order: BFS tie-breaks, and so enemy moves, depend on it.
        static readonly (int dc, int dr)[][] Offsets =
        {
            new[] { (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (0, 1) },
            new[] { (1, 1), (1, 0), (0, -1), (-1, 0), (-1, 1), (0, 1) },
        };

        internal static (int dc, int dr)[] Around(int col) => Offsets[col & 1];

        public Hex[] AllNeighbors()
        {
            var o = Offsets[Col & 1];
            var result = new Hex[6];
            for (var i = 0; i < 6; i++) result[i] = new Hex(Col + o[i].dc, Row + o[i].dr);
            return result;
        }

        public static int Distance(Hex a, Hex b)
        {
            int q1 = a.Col, r1 = a.Row - (a.Col - (a.Col & 1)) / 2;
            int q2 = b.Col, r2 = b.Row - (b.Col - (b.Col & 1)) / 2;
            int dq = q1 - q2, dr = r1 - r2;
            return (Math.Abs(dq) + Math.Abs(dr) + Math.Abs(dq + dr)) / 2;
        }

        // Whether `to` lies within 90 degrees of the way from `at` to its neighbour `facing` (docs/systems/boss-gimmicks.md 2-2).
        public static bool Ahead(Hex at, Hex facing, Hex to) => Dot(at, facing, to) > 0;

        // Cube coordinates: proportional to the real dot product of the two directions.
        internal static int Dot(Hex at, Hex a, Hex b)
        {
            var (q1, r1) = Axial(at, a);
            var (q2, r2) = Axial(at, b);
            return q1 * q2 + r1 * r2 + (q1 + r1) * (q2 + r2);
        }

        static (int q, int r) Axial(Hex from, Hex to) =>
            (to.Col - from.Col, to.Row - (to.Col - (to.Col & 1)) / 2 - (from.Row - (from.Col - (from.Col & 1)) / 2));

        // h moved the way `from` moved to `to`; plain column and row differences slip a row on odd columns.
        public static Hex Shift(Hex h, Hex from, Hex to)
        {
            var (q, r) = Axial(from, to);
            var col = h.Col + q;
            return new Hex(col, h.Row - (h.Col - (h.Col & 1)) / 2 + r + (col - (col & 1)) / 2);
        }

        public bool Equals(Hex other) => Col == other.Col && Row == other.Row;
        public override bool Equals(object obj) => obj is Hex h && Equals(h);
        public override int GetHashCode() => Col * 397 ^ Row;
        public static bool operator ==(Hex a, Hex b) => a.Equals(b);
        public static bool operator !=(Hex a, Hex b) => !a.Equals(b);
        public override string ToString() => Col + "," + Row;
    }
}
