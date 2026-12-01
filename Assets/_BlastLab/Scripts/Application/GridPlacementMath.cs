using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Application
{
    /// <summary>
    /// Converts between world space and grid cells. A placed object's grid position is the minimum corner of its
    /// footprint; its prefab pivot is the bottom centre of that footprint.
    /// </summary>
    public static class GridPlacementMath
    {
        /// <summary>
        /// Grid position for an object put on a surface that was tapped at <paramref name="point"/> with
        /// <paramref name="normal"/>. On the floor or a top face the object is centred under the finger and rests on
        /// the surface. On a side face it is put next to that face, standing on <paramref name="sideBaseY"/>
        /// (the base level of the tapped object) when it is known, otherwise at the tapped height.
        /// </summary>
        public static GridVector CellForSurface(Vector3 point, Vector3 normal, GridVector footprint, float cellSize, int sideBaseY = -1)
        {
            var center = point;
            int y;

            if (normal.y > 0.5f)
            {
                y = RoundToInt(point.y / cellSize);
            }
            else
            {
                // Push the centre out of the face by half the footprint, so the object touches the face.
                center.x += normal.x * footprint.X * cellSize * 0.5f;
                center.z += normal.z * footprint.Z * cellSize * 0.5f;
                y = sideBaseY >= 0 ? sideBaseY : Mathf.FloorToInt(point.y / cellSize + 1e-4f);
            }

            var x = RoundToInt(center.x / cellSize - footprint.X * 0.5f);
            var z = RoundToInt(center.z / cellSize - footprint.Z * 0.5f);
            return new GridVector(x, Mathf.Max(0, y), z);
        }

        /// <summary>World position of the prefab pivot (bottom centre) for a footprint at <paramref name="cell"/>.</summary>
        public static Vector3 PivotPosition(GridVector cell, GridVector footprint, float cellSize) =>
            new Vector3(
                (cell.X + footprint.X * 0.5f) * cellSize,
                cell.Y * cellSize,
                (cell.Z + footprint.Z * 0.5f) * cellSize);

        /// <summary>Rotation around the vertical axis, in degrees.</summary>
        public static float YawDegrees(GridRotation rotation) => (int)rotation * 90f;

        // Rounds .5 up (Mathf.RoundToInt rounds .5 to even, which makes placement jump between neighbours).
        private static int RoundToInt(float value) => Mathf.FloorToInt(value + 0.5f);
    }
}
