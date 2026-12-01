using System;
using BlastLab.Domain;

namespace BlastLab.Simulation
{
    /// <summary>Maximum integrity (game points) for each <see cref="DurabilityTier"/>. Tougher tiers must not be weaker.</summary>
    public sealed class IntegrityTable
    {
        private const int TierCount = 5;
        private readonly float[] values;

        /// <param name="perTier">Five values, for tiers 1 (Fragile) to 5 (Reinforced).</param>
        public IntegrityTable(float[] perTier)
        {
            if (perTier == null || perTier.Length != TierCount)
                throw new ArgumentException($"Expected {TierCount} integrity values, one per tier.", nameof(perTier));

            for (var i = 0; i < TierCount; i++)
            {
                if (!(perTier[i] > 0f)) throw new ArgumentException($"Integrity for tier {i + 1} must be positive.", nameof(perTier));
                if (i > 0 && perTier[i] < perTier[i - 1])
                    throw new ArgumentException($"Tier {i + 1} must not be weaker than tier {i}.", nameof(perTier));
            }

            values = (float[])perTier.Clone();
        }

        public float MaxFor(DurabilityTier tier)
        {
            var index = (int)tier - 1;
            if (index < 0 || index >= TierCount) throw new ArgumentOutOfRangeException(nameof(tier));
            return values[index];
        }

        public BlockIntegrity Create(DurabilityTier tier) => new BlockIntegrity(MaxFor(tier));
    }
}
