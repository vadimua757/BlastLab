using System;

namespace BlastLab.Application
{
    /// <summary>
    /// Slow motion and pause for watching a launch. Slow motion and pause are independent switches:
    /// un-pausing returns to slow motion if it was on. The physics step shrinks with the time scale so that
    /// slowed-down motion stays smooth (same number of physics steps per real second).
    /// </summary>
    public sealed class TimeController
    {
        private readonly ITimeTarget target;
        private readonly float baseFixedDeltaTime;

        public TimeController(ITimeTarget target, float baseFixedDeltaTime, float slowScale = 0.25f)
        {
            this.target = target ?? throw new ArgumentNullException(nameof(target));
            if (!(baseFixedDeltaTime > 0f)) throw new ArgumentOutOfRangeException(nameof(baseFixedDeltaTime));
            if (!(slowScale > 0f && slowScale < 1f)) throw new ArgumentOutOfRangeException(nameof(slowScale));

            this.baseFixedDeltaTime = baseFixedDeltaTime;
            SlowScale = slowScale;
            Apply();
        }

        public event Action Changed;

        public float SlowScale { get; }
        public bool IsSlow { get; private set; }
        public bool IsPaused { get; private set; }

        /// <summary>Time scale currently applied: 0, SlowScale or 1.</summary>
        public float TimeScale => IsPaused ? 0f : IsSlow ? SlowScale : 1f;

        /// <summary>Physics step currently applied (keeps the slow-motion step while paused).</summary>
        public float FixedDeltaTime => baseFixedDeltaTime * (IsSlow ? SlowScale : 1f);

        public void SetSlow(bool slow)
        {
            if (IsSlow == slow) return;
            IsSlow = slow;
            Apply();
        }

        public void SetPaused(bool paused)
        {
            if (IsPaused == paused) return;
            IsPaused = paused;
            Apply();
        }

        public void ToggleSlow() => SetSlow(!IsSlow);

        public void TogglePause() => SetPaused(!IsPaused);

        /// <summary>Back to normal speed (leaving launch mode or the scene).</summary>
        public void ResetToNormal()
        {
            if (!IsSlow && !IsPaused) return;
            IsSlow = false;
            IsPaused = false;
            Apply();
        }

        private void Apply()
        {
            target.Apply(TimeScale, FixedDeltaTime);
            Changed?.Invoke();
        }
    }
}
