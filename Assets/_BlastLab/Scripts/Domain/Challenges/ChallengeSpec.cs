using System;
using System.Collections.Generic;

namespace BlastLab.Domain
{
    /// <summary>
    /// A challenge level: a prebuilt structure, how many charges the player may use, what share of the
    /// marked target objects must be knocked down, and the charge counts that earn 2 and 3 stars.
    /// Free sandbox mode has no challenge.
    /// </summary>
    public sealed class ChallengeSpec
    {
        private readonly List<PlacedObject> startObjects;
        private readonly List<ObjectId> allowedCharges = new List<ObjectId>();

        /// <summary>Old form without star thresholds: every completion earns 3 stars (both thresholds = <paramref name="maxCharges"/>).</summary>
        public ChallengeSpec(string id, IEnumerable<PlacedObject> startObjects, int maxCharges, float requiredTargetShare)
            : this(id, startObjects, maxCharges, requiredTargetShare, maxCharges, maxCharges)
        {
        }

        /// <param name="twoStarCharges">Completing with this many charges or fewer earns 2 stars.</param>
        /// <param name="threeStarCharges">Completing with this many charges or fewer earns 3 stars.</param>
        /// <param name="allowedCharges">Charge items the player may place; null or empty = any charge.</param>
        public ChallengeSpec(string id, IEnumerable<PlacedObject> startObjects, int maxCharges, float requiredTargetShare,
            int twoStarCharges, int threeStarCharges, IEnumerable<ObjectId> allowedCharges = null)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Challenge id is empty.", nameof(id));
            if (startObjects == null) throw new ArgumentNullException(nameof(startObjects));
            if (maxCharges < 1) throw new ArgumentOutOfRangeException(nameof(maxCharges), "At least one charge is needed.");
            if (!(requiredTargetShare > 0f && requiredTargetShare <= 1f))
                throw new ArgumentOutOfRangeException(nameof(requiredTargetShare), "Must be in (0, 1].");
            if (threeStarCharges < 1)
                throw new ArgumentOutOfRangeException(nameof(threeStarCharges), "3-star threshold must be at least 1.");
            if (twoStarCharges < threeStarCharges)
                throw new ArgumentOutOfRangeException(nameof(twoStarCharges), "2-star threshold must not be below the 3-star one.");
            if (twoStarCharges > maxCharges)
                throw new ArgumentOutOfRangeException(nameof(twoStarCharges), "2-star threshold must not exceed the charge limit.");

            this.startObjects = new List<PlacedObject>(startObjects);
            foreach (var placed in this.startObjects)
                if (placed.IsTarget) TargetCount++;
            if (TargetCount == 0) throw new ArgumentException($"Challenge '{id}' has no target objects.", nameof(startObjects));

            if (allowedCharges != null)
            {
                foreach (var charge in allowedCharges)
                {
                    if (charge.Value == null) throw new ArgumentException("Allowed charge id is empty.", nameof(allowedCharges));
                    if (!this.allowedCharges.Contains(charge)) this.allowedCharges.Add(charge);
                }
            }

            Id = id;
            MaxCharges = maxCharges;
            RequiredTargetShare = requiredTargetShare;
            RequiredTargets = (int)Math.Ceiling(requiredTargetShare * TargetCount - 1e-6);
            TwoStarCharges = twoStarCharges;
            ThreeStarCharges = threeStarCharges;
        }

        public string Id { get; }

        /// <summary>The structure the level starts with. Targets are marked with <see cref="PlacedObject.IsTarget"/>.</summary>
        public IReadOnlyList<PlacedObject> StartObjects => startObjects;

        public int MaxCharges { get; }

        /// <summary>Share of targets to knock down, 0..1 (1 = all of them).</summary>
        public float RequiredTargetShare { get; }

        public int TargetCount { get; }

        /// <summary>Targets that must be knocked down: RequiredTargetShare × TargetCount, rounded up.</summary>
        public int RequiredTargets { get; }

        /// <summary>Completing with this many charges or fewer earns at least 2 stars. ThreeStar ≤ TwoStar ≤ MaxCharges.</summary>
        public int TwoStarCharges { get; }

        /// <summary>Completing with this many charges or fewer earns 3 stars.</summary>
        public int ThreeStarCharges { get; }

        /// <summary>Charge items the player may place, without repeats. Empty = any charge from the catalog.</summary>
        public IReadOnlyList<ObjectId> AllowedCharges => allowedCharges;
    }
}
