using System;
using System.Collections.Generic;

namespace BlastLab.Domain
{
    /// <summary>
    /// A challenge level: a prebuilt structure, how many charges the player may use, and what share of the
    /// marked target objects must be knocked down. Free sandbox mode has no challenge.
    /// </summary>
    public sealed class ChallengeSpec
    {
        private readonly List<PlacedObject> startObjects;

        public ChallengeSpec(string id, IEnumerable<PlacedObject> startObjects, int maxCharges, float requiredTargetShare)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Challenge id is empty.", nameof(id));
            if (startObjects == null) throw new ArgumentNullException(nameof(startObjects));
            if (maxCharges < 1) throw new ArgumentOutOfRangeException(nameof(maxCharges), "At least one charge is needed.");
            if (!(requiredTargetShare > 0f && requiredTargetShare <= 1f))
                throw new ArgumentOutOfRangeException(nameof(requiredTargetShare), "Must be in (0, 1].");

            this.startObjects = new List<PlacedObject>(startObjects);
            foreach (var placed in this.startObjects)
                if (placed.IsTarget) TargetCount++;
            if (TargetCount == 0) throw new ArgumentException($"Challenge '{id}' has no target objects.", nameof(startObjects));

            Id = id;
            MaxCharges = maxCharges;
            RequiredTargetShare = requiredTargetShare;
            RequiredTargets = (int)Math.Ceiling(requiredTargetShare * TargetCount - 1e-6);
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
    }
}
