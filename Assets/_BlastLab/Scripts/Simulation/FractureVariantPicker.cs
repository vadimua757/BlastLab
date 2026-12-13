using System.Collections.Generic;
using UnityEngine;

namespace BlastLab.Simulation
{
    /// <summary>
    /// Picks the break variant whose side faces the hit (TASK 015): the facing with the largest horizontal dot product
    /// with the direction from the object's centre to the hit point. Pure and deterministic, no allocations.
    /// </summary>
    public static class FractureVariantPicker
    {
        /// <summary>
        /// Index into <paramref name="facings"/> (object space). 0 when there are no facings, the direction has no horizontal
        /// part (a hit from straight above or no hit at all) or no facing has a horizontal part. Ties keep the lower index.
        /// </summary>
        public static int Pick(Vector3 localDirection, IReadOnlyList<Vector3> facings)
        {
            if (facings == null || facings.Count == 0) return 0;
            var dx = localDirection.x;
            var dz = localDirection.z;
            var length = Mathf.Sqrt(dx * dx + dz * dz);
            if (!(length > 1e-5f)) return 0;
            dx /= length;
            dz /= length;

            var best = 0;
            var bestDot = float.NegativeInfinity;
            for (var i = 0; i < facings.Count; i++)
            {
                var facing = facings[i];
                var facingLength = Mathf.Sqrt(facing.x * facing.x + facing.z * facing.z);
                if (!(facingLength > 1e-5f)) continue;
                var dot = (facing.x * dx + facing.z * dz) / facingLength;
                if (dot > bestDot + 1e-6f)
                {
                    bestDot = dot;
                    best = i;
                }
            }
            return best;
        }
    }
}
