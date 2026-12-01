using System;
using UnityEngine;

namespace BlastLab.Simulation
{
    /// <summary>
    /// Game tuning for the fictional Blast Orb, per power level 1–5. Every value is an abstract game number
    /// (reach in game units, damage in integrity points, push as a speed change) chosen for the look and feel.
    /// Create via Assets ▸ Create ▸ BlastLab ▸ Blast Settings.
    /// </summary>
    [CreateAssetMenu(fileName = "BlastSettings", menuName = "BlastLab/Blast Settings")]
    public sealed class BlastSettings : ScriptableObject
    {
        [Serializable]
        public struct Level
        {
            [Min(0.1f)] public float radius;
            [Tooltip("Integrity points taken at the centre.")]
            [Min(0f)] public float damageAtCenter;
            [Tooltip("Speed change (game units/s) given at the centre.")]
            [Min(0f)] public float pushAtCenter;
        }

        [Tooltip("Power levels 1 to 5. Higher levels must not reach less, hit softer or push less.")]
        [SerializeField] private Level[] levels =
        {
            new Level { radius = 2.0f, damageAtCenter = 60f, pushAtCenter = 4f },
            new Level { radius = 2.5f, damageAtCenter = 90f, pushAtCenter = 6f },
            new Level { radius = 3.0f, damageAtCenter = 130f, pushAtCenter = 8f },
            new Level { radius = 3.5f, damageAtCenter = 180f, pushAtCenter = 10f },
            new Level { radius = 4.0f, damageAtCenter = 240f, pushAtCenter = 12f },
        };

        [Tooltip("Fade from centre (time 0) to edge (time 1); value 1 = full effect.")]
        [SerializeField] private AnimationCurve falloff = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

        [Tooltip("Upward part of the push direction (0 = straight outward).")]
        [SerializeField, Range(0f, 2f)] private float upwardBias = 0.4f;

        [Tooltip("Delay before a charge caught in another's reach goes off (seconds).")]
        [SerializeField, Range(0f, 2f)] private float chainDelay = 0.25f;

        public const int MinLevel = 1;
        public const int MaxLevel = 5;
        private const int FalloffSamples = 32;

        public float ChainDelay => chainDelay;

        /// <summary>Builds the profile for a power level (clamped to 1–5).</summary>
        public BlastProfile CreateProfile(int powerLevel)
        {
            Validate();
            var level = levels[Mathf.Clamp(powerLevel, MinLevel, MaxLevel) - 1];

            var samples = new float[FalloffSamples];
            for (var i = 0; i < samples.Length; i++) samples[i] = falloff.Evaluate(i / (float)(samples.Length - 1));

            return new BlastProfile(level.radius, level.damageAtCenter, level.pushAtCenter, upwardBias, samples);
        }

        /// <summary>Throws if the table is incomplete or a higher level is weaker than the one below.</summary>
        public void Validate()
        {
            if (levels == null || levels.Length != MaxLevel)
                throw new InvalidOperationException($"{name}: expected {MaxLevel} power levels.");

            for (var i = 1; i < levels.Length; i++)
            {
                var lower = levels[i - 1];
                var higher = levels[i];
                if (higher.radius < lower.radius || higher.damageAtCenter < lower.damageAtCenter || higher.pushAtCenter < lower.pushAtCenter)
                    throw new InvalidOperationException($"{name}: level {i + 1} must not be weaker than level {i}.");
            }
        }
    }
}
