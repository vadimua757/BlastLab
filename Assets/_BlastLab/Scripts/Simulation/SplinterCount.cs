using System;

namespace BlastLab.Simulation
{
    /// <summary>
    /// How many splinter particles a break or a strong hit shows (TASK 015). Pure, no allocations; counts are game
    /// numbers for the look only.
    /// </summary>
    public static class SplinterCount
    {
        /// <summary>
        /// Splinters for a break of an object of <paramref name="volume"/> cubic game units:
        /// <paramref name="baseCount"/> + <paramref name="perCubicMetre"/> × volume, rounded, between 0 and <paramref name="max"/>.
        /// Grows with the volume and never exceeds the cap.
        /// </summary>
        public static int BreakBurst(float volume, int baseCount, float perCubicMetre, int max)
        {
            if (max <= 0) return 0;
            var safeVolume = volume > 0f ? volume : 0f; // NaN and negatives count as no volume
            var safePer = perCubicMetre > 0f ? perCubicMetre : 0f;
            var raw = Math.Max(0, baseCount) + (double)safePer * safeVolume;
            if (raw >= max) return max;
            return (int)Math.Round(raw, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// Splinters for a strong hit that did not break the object: from <paramref name="min"/> at strength 0 to
        /// <paramref name="max"/> at strength 1 (clamped), rounded.
        /// </summary>
        public static int HitBurst(float strength01, int min, int max)
        {
            min = Math.Max(0, min);
            if (max < min) max = min;
            var t = Clamp01(strength01);
            return (int)Math.Round(min + (double)(max - min) * t, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// How strong a hit of <paramref name="damage"/> game points is, 0..1: 0 at <paramref name="threshold"/>,
        /// 1 at four times the threshold and above. A threshold of 0 or less makes every positive hit full strength.
        /// </summary>
        public static float Strength01(float damage, float threshold)
        {
            if (!(damage > 0f)) return 0f;
            if (!(threshold > 0f)) return 1f;
            return Clamp01((damage - threshold) / (3f * threshold));
        }

        private static float Clamp01(float value) => value > 0f ? (value < 1f ? value : 1f) : 0f;
    }
}
