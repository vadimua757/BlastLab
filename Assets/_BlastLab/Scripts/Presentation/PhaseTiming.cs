using System.Globalization;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Benchmark helper: per-frame CPU main thread and GPU time (FrameTimingManager, needs "Frame Timing Stats"
    /// in Player Settings) and managed allocations, to tell whether slow frames come from the CPU, the GPU or the GC.
    /// GPU time can be 0 on drivers that do not report it.
    /// </summary>
    public sealed class PhaseTiming
    {
        private readonly FrameTiming[] latest = new FrameTiming[1];
        private int frames;
        private double cpuSum;
        private double gpuSum;
        private double cpuMax;
        private double gpuMax;
        private long gcBytes;
        private long gcMaxBytes;
        private int gcFrames;

        public void Sample(long gcAllocatedThisFrame)
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, latest) > 0)
            {
                var cpu = latest[0].cpuMainThreadFrameTime;
                var gpu = latest[0].gpuFrameTime;
                frames++;
                cpuSum += cpu;
                gpuSum += gpu;
                if (cpu > cpuMax) cpuMax = cpu;
                if (gpu > gpuMax) gpuMax = gpu;
            }

            if (gcAllocatedThisFrame > 0)
            {
                gcBytes += gcAllocatedThisFrame;
                gcFrames++;
                if (gcAllocatedThisFrame > gcMaxBytes) gcMaxBytes = gcAllocatedThisFrame;
            }
        }

        public override string ToString() => frames == 0
            ? "frame timing unavailable"
            : string.Format(CultureInfo.InvariantCulture,
                "cpu avg {0:0.0} max {1:0.0} ms, gpu avg {2:0.0} max {3:0.0} ms, gc {4:0} KB in {5} frames (max {6:0} KB)",
                cpuSum / frames, cpuMax, gpuSum / frames, gpuMax, gcBytes / 1024.0, gcFrames, gcMaxBytes / 1024.0);
    }
}
