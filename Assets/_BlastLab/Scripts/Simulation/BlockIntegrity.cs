using System;

namespace BlastLab.Simulation
{
    /// <summary>
    /// Abstract game "health" of one block, in game points. Not a physical property:
    /// it only says how much game damage a block takes before it breaks apart.
    /// </summary>
    public sealed class BlockIntegrity
    {
        public BlockIntegrity(float max)
        {
            if (!(max > 0f)) throw new ArgumentOutOfRangeException(nameof(max), "Integrity must be positive.");
            Max = max;
            Current = max;
        }

        public float Max { get; }
        public float Current { get; private set; }
        public bool IsBroken => Current <= 0f;

        /// <summary>Share of integrity left, 0..1.</summary>
        public float Fraction => Current / Max;

        /// <summary>Subtracts damage. Returns true only on the call that breaks the block.</summary>
        public bool ApplyDamage(float amount)
        {
            if (IsBroken || !(amount > 0f)) return false;
            Current = Math.Max(0f, Current - amount);
            return IsBroken;
        }

        /// <summary>Restores full integrity (used when returning to build mode).</summary>
        public void Reset() => Current = Max;
    }
}
