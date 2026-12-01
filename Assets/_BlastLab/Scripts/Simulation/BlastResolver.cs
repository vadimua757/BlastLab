using UnityEngine;

namespace BlastLab.Simulation
{
    /// <summary>
    /// Works out the game effect of a Blast Orb on one point: integrity damage and a push.
    /// Pure and deterministic (same inputs, same outputs); Unity physics only applies the result.
    /// </summary>
    public static class BlastResolver
    {
        /// <summary>
        /// Effect on <paramref name="target"/> (usually the closest point of a collider to the centre).
        /// Returns false and zero values outside the radius.
        /// </summary>
        public static bool Evaluate(BlastProfile profile, Vector3 center, Vector3 target, out float damage, out Vector3 push)
        {
            var offset = target - center;
            var distance = offset.magnitude;
            if (distance >= profile.Radius)
            {
                damage = 0f;
                push = Vector3.zero;
                return false;
            }

            var factor = profile.FalloffAt(distance / profile.Radius);
            damage = profile.DamageAtCenter * factor;

            // Outward from the centre with a little lift; straight up when the point is at the centre.
            var outward = distance > 1e-4f ? offset / distance : Vector3.up;
            var direction = (outward + Vector3.up * profile.UpwardBias).normalized;
            push = direction * (profile.PushAtCenter * factor);
            return factor > 0f;
        }
    }
}
