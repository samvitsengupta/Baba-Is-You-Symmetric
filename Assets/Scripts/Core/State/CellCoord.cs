// CellCoord.cs
// Immutable grid coordinate with value semantics (hashable, comparable).
using System;

namespace BabaRGS.Core.State
{
    public readonly struct CellCoord : IEquatable<CellCoord>
    {
        public readonly int X;
        public readonly int Y;

        public CellCoord(int x, int y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(CellCoord other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is CellCoord other && Equals(other);

        // Hash must be stable and fast because planning will use it a lot.
        public override int GetHashCode() => HashCode.Combine(X, Y);

        public static bool operator ==(CellCoord a, CellCoord b) => a.Equals(b);
        public static bool operator !=(CellCoord a, CellCoord b) => !a.Equals(b);

        public override string ToString() => $"({X},{Y})";

        // Small helper for building neighbor coords without dragging in Direction here.
        public CellCoord Offset(int dx, int dy) => new CellCoord(X + dx, Y + dy);
    }
}
