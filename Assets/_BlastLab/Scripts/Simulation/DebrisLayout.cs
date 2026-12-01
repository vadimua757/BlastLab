using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Simulation
{
    /// <summary>
    /// Where the debris chunks of a broken block appear: one chunk per grid cell of its (unrotated) footprint,
    /// in the block's local space with the pivot at the bottom centre.
    /// </summary>
    public static class DebrisLayout
    {
        /// <summary>
        /// Writes local cell centres into <paramref name="buffer"/> and returns how many were written
        /// (at most the buffer length). No allocations.
        /// </summary>
        public static int FillCellCenters(GridVector size, float cellSize, Vector3[] buffer)
        {
            var count = 0;
            var halfX = size.X * cellSize * 0.5f;
            var halfZ = size.Z * cellSize * 0.5f;

            for (var y = 0; y < size.Y; y++)
            for (var x = 0; x < size.X; x++)
            for (var z = 0; z < size.Z; z++)
            {
                if (count >= buffer.Length) return count;
                buffer[count++] = new Vector3(
                    -halfX + (x + 0.5f) * cellSize,
                    (y + 0.5f) * cellSize,
                    -halfZ + (z + 0.5f) * cellSize);
            }

            return count;
        }
    }
}
