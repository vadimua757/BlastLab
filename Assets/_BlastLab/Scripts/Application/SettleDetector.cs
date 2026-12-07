using System;

namespace BlastLab.Application
{
    /// <summary>
    /// Decides when the scene has "settled" after the last charge went off: no detonation is pending and the
    /// fastest moving body has stayed below <see cref="QuietSpeed"/> for <see cref="QuietSeconds"/>, or
    /// <see cref="TimeoutSeconds"/> have passed (a body that keeps jittering must not stall the level).
    /// Fed with scaled game time, so slow motion slows it down too. Game thresholds, not a physical model.
    /// <see cref="UnexplodedGraceSeconds"/> is the extra rule <see cref="ChallengeSession"/> applies while some
    /// launched charges are still unexploded. Does not allocate.
    /// </summary>
    public sealed class SettleDetector
    {
        private float quietTime;
        private float elapsed;

        /// <param name="quietSpeed">Speed (game units per second) below which the scene counts as quiet.</param>
        /// <param name="quietSeconds">How long it must stay quiet.</param>
        /// <param name="timeoutSeconds">Settled after this long regardless of movement (must be ≥ quietSeconds).</param>
        /// <param name="unexplodedGraceSeconds">
        /// While launched charges are still unexploded, the attempt also waits this long after the last detonation,
        /// so the player has time to set off the next one (≥ 0; 0 = no extra wait).
        /// </param>
        public SettleDetector(float quietSpeed, float quietSeconds, float timeoutSeconds, float unexplodedGraceSeconds = 0f)
        {
            if (!(quietSpeed > 0f)) throw new ArgumentOutOfRangeException(nameof(quietSpeed));
            if (!(quietSeconds > 0f)) throw new ArgumentOutOfRangeException(nameof(quietSeconds));
            if (!(timeoutSeconds >= quietSeconds)) throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
            if (!(unexplodedGraceSeconds >= 0f)) throw new ArgumentOutOfRangeException(nameof(unexplodedGraceSeconds));
            QuietSpeed = quietSpeed;
            QuietSeconds = quietSeconds;
            TimeoutSeconds = timeoutSeconds;
            UnexplodedGraceSeconds = unexplodedGraceSeconds;
        }

        public float QuietSpeed { get; }
        public float QuietSeconds { get; }
        public float TimeoutSeconds { get; }

        /// <summary>Extra wait after the last detonation while launched charges are still unexploded.</summary>
        public float UnexplodedGraceSeconds { get; }

        public bool IsSettled { get; private set; }

        /// <summary>Starts watching again from zero.</summary>
        public void Reset()
        {
            quietTime = 0f;
            elapsed = 0f;
            IsSettled = false;
        }

        /// <summary>Something happened (a block broke, a charge went off): the quiet time starts over.</summary>
        public void NotifyActivity()
        {
            if (!IsSettled) quietTime = 0f;
        }

        /// <summary>
        /// Advances by <paramref name="deltaTime"/> (scaled; 0 while paused changes nothing). Returns true once settled;
        /// it then stays settled until <see cref="Reset"/>. Never settles while detonations are pending.
        /// </summary>
        public bool Update(float deltaTime, float maxBodySpeed, bool detonationsPending)
        {
            if (IsSettled) return true;
            if (!(deltaTime > 0f)) return false;

            elapsed += deltaTime;
            if (detonationsPending || maxBodySpeed > QuietSpeed) quietTime = 0f;
            else quietTime += deltaTime;

            if (!detonationsPending && (quietTime >= QuietSeconds || elapsed >= TimeoutSeconds)) IsSettled = true;
            return IsSettled;
        }
    }
}
