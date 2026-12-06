using System;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Progress of a show/hide animation, 0 = hidden, 1 = shown. Pure maths: the owner feeds it the frame time.
    /// Changing the target mid-way continues from the current value, so a quick reopen never jumps.
    /// </summary>
    public struct TransitionProgress
    {
        public TransitionProgress(bool shown)
        {
            Value = shown ? 1f : 0f;
            Target = Value;
        }

        /// <summary>Linear progress, 0..1.</summary>
        public float Value { get; private set; }

        /// <summary>Where the animation is heading: 0 or 1.</summary>
        public float Target { get; private set; }

        public bool IsDone => Value == Target;

        /// <summary>Value with smoothstep easing (slow start and end).</summary>
        public float Eased => Value * Value * (3f - 2f * Value);

        public void SetTarget(bool shown) => Target = shown ? 1f : 0f;

        /// <summary>Moves the value towards the target. A full 0→1 run takes <paramref name="duration"/>. Returns true once at the target.</summary>
        public bool Tick(float deltaTime, float duration)
        {
            if (duration <= 0f)
            {
                Value = Target;
                return true;
            }

            var step = Math.Max(0f, deltaTime) / duration;
            Value = Value < Target ? Math.Min(Target, Value + step) : Math.Max(Target, Value - step);
            return IsDone;
        }
    }
}
