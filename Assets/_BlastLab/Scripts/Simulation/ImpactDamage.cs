using System;

namespace BlastLab.Simulation
{
    /// <summary>Abstract game damage from a collision, by the speed change it gave (multi-part objects). Pure, no allocations.</summary>
    public static class ImpactDamage
    {
        /// <summary>
        /// (<paramref name="speedChange"/> − <paramref name="threshold"/>) × <paramref name="damagePerSpeed"/>, never below 0
        /// and never above <paramref name="maxDamage"/>. Game numbers only.
        /// </summary>
        public static float FromSpeedChange(float speedChange, float threshold, float damagePerSpeed, float maxDamage)
        {
            if (!(speedChange > threshold) || !(damagePerSpeed > 0f) || !(maxDamage > 0f)) return 0f;
            return Math.Min(maxDamage, (speedChange - threshold) * damagePerSpeed);
        }
    }
}
