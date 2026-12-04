using System.Globalization;

namespace BlastLab.Application
{
    /// <summary>Summary of a run of frames, see <see cref="FrameStats"/>.</summary>
    public readonly struct FrameReport
    {
        public FrameReport(int frames, float averageFps, float onePercentLowFps, float worstFrameMs)
        {
            Frames = frames;
            AverageFps = averageFps;
            OnePercentLowFps = onePercentLowFps;
            WorstFrameMs = worstFrameMs;
        }

        public int Frames { get; }
        public float AverageFps { get; }
        public float OnePercentLowFps { get; }
        public float WorstFrameMs { get; }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "avg {0:0.0} fps, 1% low {1:0.0} fps, worst {2:0.0} ms, {3} frames", AverageFps, OnePercentLowFps, WorstFrameMs, Frames);
    }
}
