using System;

namespace BlastLab.Application
{
    /// <summary>
    /// Decides when Auto quality should step down: the frame rate stays clearly below the target for several
    /// windows in a row. Frames longer than <c>maxFrameSeconds</c> (loading, app switch) are ignored, and so is a
    /// short grace period after every start or level change. Never asks to step up.
    /// </summary>
    public sealed class AutoQualityPolicy
    {
        private readonly float minFps;
        private readonly float windowSeconds;
        private readonly int slowWindowsNeeded;
        private readonly float graceSeconds;
        private readonly float maxFrameSeconds;

        private float graceLeft;
        private float windowTime;
        private int windowFrames;
        private int slowWindows;

        public AutoQualityPolicy(float targetFps, float threshold = 0.85f, float windowSeconds = 4f, int slowWindowsNeeded = 2,
            float graceSeconds = 3f, float maxFrameSeconds = 0.5f)
        {
            if (targetFps <= 0f) throw new ArgumentOutOfRangeException(nameof(targetFps));
            if (windowSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(windowSeconds));
            minFps = targetFps * threshold;
            this.windowSeconds = windowSeconds;
            this.slowWindowsNeeded = Math.Max(1, slowWindowsNeeded);
            this.graceSeconds = Math.Max(0f, graceSeconds);
            this.maxFrameSeconds = maxFrameSeconds;
            Restart();
        }

        /// <summary>Frame rate below which a window counts as slow.</summary>
        public float MinFps => minFps;

        /// <summary>Adds one frame. Returns true when the level should go down; the policy then starts over.</summary>
        public bool AddFrame(float deltaSeconds)
        {
            if (!(deltaSeconds > 0f) || deltaSeconds > maxFrameSeconds || float.IsInfinity(deltaSeconds)) return false;
            if (graceLeft > 0f)
            {
                graceLeft -= deltaSeconds;
                return false;
            }

            windowTime += deltaSeconds;
            windowFrames++;
            if (windowTime < windowSeconds) return false;

            var fps = windowFrames / windowTime;
            windowTime = 0f;
            windowFrames = 0;
            slowWindows = fps < minFps ? slowWindows + 1 : 0;
            if (slowWindows < slowWindowsNeeded) return false;

            Restart();
            return true;
        }

        /// <summary>Forgets everything measured so far and waits the grace period again.</summary>
        public void Restart()
        {
            graceLeft = graceSeconds;
            windowTime = 0f;
            windowFrames = 0;
            slowWindows = 0;
        }
    }
}
