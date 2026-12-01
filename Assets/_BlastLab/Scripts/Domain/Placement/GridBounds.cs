using System;

namespace BlastLab.Domain
{
    /// <summary>Allowed cells: X in [MinX, MaxX), Y in [0, MaxY), Z in [MinZ, MaxZ). Y = 0 is the floor.</summary>
    public readonly struct GridBounds
    {
        public GridBounds(int minX, int maxX, int minZ, int maxZ, int maxY)
        {
            if (minX >= maxX || minZ >= maxZ || maxY < 1)
                throw new ArgumentException("Grid bounds are empty.");

            MinX = minX;
            MaxX = maxX;
            MinZ = minZ;
            MaxZ = maxZ;
            MaxY = maxY;
        }

        public int MinX { get; }
        public int MaxX { get; }
        public int MinZ { get; }
        public int MaxZ { get; }
        public int MaxY { get; }

        /// <summary>True if a footprint of <paramref name="size"/> at <paramref name="position"/> fits entirely inside.</summary>
        public bool Contains(GridVector position, GridVector size) =>
            position.X >= MinX && position.X + size.X <= MaxX &&
            position.Y >= 0 && position.Y + size.Y <= MaxY &&
            position.Z >= MinZ && position.Z + size.Z <= MaxZ;
    }
}
