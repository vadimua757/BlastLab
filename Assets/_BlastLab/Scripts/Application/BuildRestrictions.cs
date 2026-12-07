using System;
using System.Collections.Generic;
using BlastLab.Domain;

namespace BlastLab.Application
{
    /// <summary>
    /// Extra editing rules on top of <see cref="PlacementRules"/>, used by challenges: locked start objects,
    /// only (some) charges may be placed, a lower charge limit, and a launch needs at least one charge.
    /// <see cref="None"/> (free sandbox) adds no rules. Immutable.
    /// </summary>
    public sealed class BuildRestrictions
    {
        private readonly HashSet<int> lockedInstances;
        private readonly List<ObjectId> allowedChargeIds;

        private BuildRestrictions(bool isActive, bool chargesOnly, IEnumerable<int> locked, IEnumerable<ObjectId> allowedCharges,
            int maxCharges, bool requireChargeToLaunch)
        {
            IsActive = isActive;
            ChargesOnly = chargesOnly;
            lockedInstances = locked == null ? new HashSet<int>() : new HashSet<int>(locked);
            allowedChargeIds = allowedCharges == null ? new List<ObjectId>() : new List<ObjectId>(allowedCharges);
            MaxCharges = maxCharges;
            RequireChargeToLaunch = requireChargeToLaunch;
        }

        /// <summary>No extra rules (free sandbox).</summary>
        public static BuildRestrictions None { get; } = new BuildRestrictions(false, false, null, null, int.MaxValue, false);

        public bool IsActive { get; }

        /// <summary>Only items of the Charge category may be placed.</summary>
        public bool ChargesOnly { get; }

        /// <summary>Instances that cannot be moved, rotated, deleted or copied.</summary>
        public IReadOnlyCollection<int> LockedInstances => lockedInstances;

        /// <summary>Charge items that may be placed. Empty = any charge.</summary>
        public IReadOnlyList<ObjectId> AllowedChargeIds => allowedChargeIds;

        /// <summary>Most charges in the layout at once (in addition to the placement limits). int.MaxValue = no extra limit.</summary>
        public int MaxCharges { get; }

        /// <summary>Launch mode can only be entered with at least one charge placed.</summary>
        public bool RequireChargeToLaunch { get; }

        /// <summary>
        /// Rules of a challenge: its start objects are locked, only its allowed charges may be placed, at most
        /// <see cref="ChallengeSpec.MaxCharges"/> of them, and a launch needs at least one.
        /// </summary>
        public static BuildRestrictions ForChallenge(ChallengeSpec spec)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            var locked = new List<int>(spec.StartObjects.Count);
            foreach (var placed in spec.StartObjects) locked.Add(placed.InstanceId);
            return new BuildRestrictions(true, true, locked, spec.AllowedCharges, spec.MaxCharges, true);
        }

        public bool IsLocked(int instanceId) => lockedInstances.Contains(instanceId);

        /// <summary>True if an item of this id and category may be placed under these rules.</summary>
        public bool Allows(ObjectId id, ObjectCategory category)
        {
            if (!IsActive) return true;
            if (ChargesOnly && category != ObjectCategory.Charge) return false;
            if (category != ObjectCategory.Charge || allowedChargeIds.Count == 0) return true;
            for (var i = 0; i < allowedChargeIds.Count; i++)
                if (allowedChargeIds[i] == id) return true;
            return false;
        }
    }
}
