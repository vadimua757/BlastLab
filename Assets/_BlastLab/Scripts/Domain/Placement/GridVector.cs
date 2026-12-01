using System;

namespace BlastLab.Domain
{
    /// <summary>Integer cell coordinates or size on the placement grid. Y is up.</summary>
    public readonly struct GridVector : IEquatable<GridVector>
    {
        public GridVector(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public int X { get; }
        public int Y { get; }
        public int Z { get; }

        public static GridVector Zero => new GridVector(0, 0, 0);

        public static GridVector operator +(GridVector a, GridVector b) => new GridVector(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public bool Equals(GridVector other) => X == other.X && Y == other.Y && Z == other.Z;
        public override bool Equals(object obj) => obj is GridVector other && Equals(other);
        public override int GetHashCode() => (X * 73856093) ^ (Y * 19349663) ^ (Z * 83492791);
        public override string ToString() => $"({X}, {Y}, {Z})";

        public static bool operator ==(GridVector a, GridVector b) => a.Equals(b);
        public static bool operator !=(GridVector a, GridVector b) => !a.Equals(b);
    }
}
