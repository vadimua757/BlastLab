using System;

namespace BlastLab.Domain
{
    /// <summary>How many objects a layout may hold. Keeps physics cost predictable on phones.</summary>
    public readonly struct PlacementLimits
    {
        public PlacementLimits(int maxObjects, int maxCharges)
        {
            if (maxObjects < 1) throw new ArgumentOutOfRangeException(nameof(maxObjects));
            if (maxCharges < 0 || maxCharges > maxObjects) throw new ArgumentOutOfRangeException(nameof(maxCharges));

            MaxObjects = maxObjects;
            MaxCharges = maxCharges;
        }

        public int MaxObjects { get; }
        public int MaxCharges { get; }
    }
}
