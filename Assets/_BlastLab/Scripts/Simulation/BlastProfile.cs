using System;

namespace BlastLab.Simulation
{
    /// <summary>
    /// Abstract game parameters of one Blast Orb power level: reach in game units, game damage to block integrity
    /// and a game push (speed change) at the centre, and how both fade towards the edge.
    /// These are tuning numbers for the game feel, not real-world quantities.
    /// </summary>
    public sealed class BlastProfile
    {
        private readonly float[] falloff;

        /// <param name="falloffSamples">
        /// Fade from centre (index 0) to edge (last index), values 0..1. Made non-increasing here,
        /// so effects never grow with distance.
        /// </param>
        public BlastProfile(float radius, float damageAtCenter, float pushAtCenter, float upwardBias, float[] falloffSamples)
        {
            if (!(radius > 0f)) throw new ArgumentOutOfRangeException(nameof(radius));
            if (damageAtCenter < 0f) throw new ArgumentOutOfRangeException(nameof(damageAtCenter));
            if (pushAtCenter < 0f) throw new ArgumentOutOfRangeException(nameof(pushAtCenter));
            if (falloffSamples == null || falloffSamples.Length < 2)
                throw new ArgumentException("At least two falloff samples are needed.", nameof(falloffSamples));

            Radius = radius;
            DamageAtCenter = damageAtCenter;
            PushAtCenter = pushAtCenter;
            UpwardBias = Math.Max(0f, upwardBias);

            falloff = new float[falloffSamples.Length];
            var previous = 1f;
            for (var i = 0; i < falloff.Length; i++)
            {
                var value = Math.Min(previous, Clamp01(falloffSamples[i]));
                falloff[i] = value;
                previous = value;
            }
        }

        public float Radius { get; }
        public float DamageAtCenter { get; }

        /// <summary>Speed change (game units per second) given at the centre.</summary>
        public float PushAtCenter { get; }

        /// <summary>Extra upward part of the push direction, so things lift off the floor a little.</summary>
        public float UpwardBias { get; }

        /// <summary>Fade factor 0..1 at <paramref name="normalizedDistance"/> (0 = centre, 1 = edge). Linear between samples.</summary>
        public float FalloffAt(float normalizedDistance)
        {
            if (normalizedDistance <= 0f) return falloff[0];
            if (normalizedDistance >= 1f) return 0f;

            var position = normalizedDistance * (falloff.Length - 1);
            var index = (int)position;
            var t = position - index;
            return falloff[index] + (falloff[index + 1] - falloff[index]) * t;
        }

        private static float Clamp01(float value) => float.IsNaN(value) ? 0f : value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
