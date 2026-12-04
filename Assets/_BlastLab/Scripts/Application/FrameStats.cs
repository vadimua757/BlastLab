using System;

namespace BlastLab.Application
{
    /// <summary>
    /// Keeps the last N frame times and reports average FPS, "1% low" FPS (the FPS of the slowest 1% of
    /// frames) and the worst frame. Adding a frame never allocates; only the report sorts a preallocated copy.
    /// </summary>
    public sealed class FrameStats
    {
        private readonly float[] frames;
        private readonly float[] scratch;
        private int next;

        public FrameStats(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            frames = new float[capacity];
            scratch = new float[capacity];
        }

        public int Capacity => frames.Length;
        public int Count { get; private set; }

        /// <summary>Total time covered by the stored frames, in seconds.</summary>
        public float TotalSeconds { get; private set; }

        public void Add(float frameSeconds)
        {
            if (frameSeconds <= 0f || float.IsNaN(frameSeconds) || float.IsInfinity(frameSeconds)) return;
            if (Count == frames.Length) TotalSeconds -= frames[next];
            else Count++;
            frames[next] = frameSeconds;
            TotalSeconds += frameSeconds;
            next = (next + 1) % frames.Length;
        }

        public void Clear()
        {
            Count = 0;
            next = 0;
            TotalSeconds = 0f;
        }

        /// <summary>Frames divided by time (not the mean of per-frame FPS, which overrates fast frames).</summary>
        public float AverageFps => TotalSeconds > 0f ? Count / TotalSeconds : 0f;

        public FrameReport Report()
        {
            if (Count == 0) return default;
            Array.Copy(frames, scratch, Count);
            Array.Sort(scratch, 0, Count);
            // "1% low": the slowest 1% of frames (at least one), as FPS over their total time.
            var slowest = Math.Max(1, Count / 100);
            var slowTime = 0f;
            for (var i = Count - slowest; i < Count; i++) slowTime += scratch[i];
            return new FrameReport(Count, AverageFps, slowest / slowTime, scratch[Count - 1] * 1000f);
        }
    }
}
