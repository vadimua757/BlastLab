using System;

namespace BlastLab.Application
{
    /// <summary>Limits for <see cref="OrbitCamera"/>. Angles in degrees, distances in world units.</summary>
    public readonly struct OrbitCameraLimits
    {
        public readonly float MinPitch;
        public readonly float MaxPitch;
        public readonly float MinDistance;
        public readonly float MaxDistance;

        /// <summary>The orbit target stays within ±PanExtent on X and Z (a square around the world origin).</summary>
        public readonly float PanExtent;

        public OrbitCameraLimits(float minPitch, float maxPitch, float minDistance, float maxDistance, float panExtent)
        {
            if (minPitch > maxPitch) throw new ArgumentException("minPitch must be <= maxPitch.");
            if (minDistance <= 0f || minDistance > maxDistance) throw new ArgumentException("Require 0 < minDistance <= maxDistance.");
            if (panExtent < 0f) throw new ArgumentException("panExtent must be >= 0.");

            MinPitch = minPitch;
            MaxPitch = maxPitch;
            MinDistance = minDistance;
            MaxDistance = maxDistance;
            PanExtent = panExtent;
        }
    }
}
