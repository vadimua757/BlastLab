using System;
using UnityEngine;

namespace BlastLab.Simulation
{
    /// <summary>
    /// One part of a multi-part object: its own abstract integrity (game points) and the box it occupies, relative to
    /// the object's pivot. Game data only; not a physical description of anything real.
    /// </summary>
    public readonly struct AssemblyPart
    {
        /// <param name="detachAtBodyStage">Body damage stage that forces the part off (1 or more); 0 = never forced.</param>
        public AssemblyPart(AssemblyPartKind kind, Vector3 localCenter, Vector3 localExtents, float maxIntegrity, int detachAtBodyStage)
        {
            if (!(maxIntegrity > 0f)) throw new ArgumentOutOfRangeException(nameof(maxIntegrity), "Part integrity must be positive.");
            if (localExtents.x < 0f || localExtents.y < 0f || localExtents.z < 0f)
                throw new ArgumentOutOfRangeException(nameof(localExtents), "Extents must not be negative.");
            if (detachAtBodyStage < 0) throw new ArgumentOutOfRangeException(nameof(detachAtBodyStage));

            Kind = kind;
            LocalCenter = localCenter;
            LocalExtents = localExtents;
            MaxIntegrity = maxIntegrity;
            DetachAtBodyStage = detachAtBodyStage;
        }

        public AssemblyPartKind Kind { get; }
        public Vector3 LocalCenter { get; }

        /// <summary>Half size of the part's box.</summary>
        public Vector3 LocalExtents { get; }

        public float MaxIntegrity { get; }
        public int DetachAtBodyStage { get; }
    }
}
