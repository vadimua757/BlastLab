using System;
using System.Collections.Generic;

namespace BlastLab.Domain
{
    /// <summary>
    /// Tracks one attempt at a challenge: charges used and targets knocked down.
    /// The game reports events; <see cref="Evaluate"/> says whether the attempt is won, lost or still going.
    /// </summary>
    public sealed class ChallengeProgress
    {
        private readonly HashSet<int> targetIds = new HashSet<int>();
        private readonly HashSet<int> destroyedTargets = new HashSet<int>();

        public ChallengeProgress(ChallengeSpec spec)
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            foreach (var placed in spec.StartObjects)
                if (placed.IsTarget) targetIds.Add(placed.InstanceId);
        }

        public ChallengeSpec Spec { get; }
        public int ChargesUsed { get; private set; }
        public int ChargesLeft => Spec.MaxCharges - ChargesUsed;
        public int TargetsDestroyed => destroyedTargets.Count;

        /// <summary>Spends one charge. Returns false when none are left.</summary>
        public bool TryUseCharge()
        {
            if (ChargesLeft <= 0) return false;
            ChargesUsed++;
            return true;
        }

        /// <summary>Records that an object was knocked down. Non-targets and repeats are ignored.</summary>
        public void RecordDestroyed(int instanceId)
        {
            if (targetIds.Contains(instanceId)) destroyedTargets.Add(instanceId);
        }

        /// <summary>Starts the attempt over: no charges used, no targets down. Does not allocate.</summary>
        public void Reset()
        {
            ChargesUsed = 0;
            destroyedTargets.Clear();
        }

        /// <summary>
        /// Completed as soon as enough targets are down. Failed only when no charges are left and the scene
        /// has settled (<paramref name="simulationSettled"/>), so debris still falling can still count.
        /// </summary>
        public ChallengeStatus Evaluate(bool simulationSettled)
        {
            if (TargetsDestroyed >= Spec.RequiredTargets) return ChallengeStatus.Completed;
            if (ChargesLeft == 0 && simulationSettled) return ChallengeStatus.Failed;
            return ChallengeStatus.InProgress;
        }
    }
}
