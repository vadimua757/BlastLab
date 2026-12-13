using System.Collections;
using System.Globalization;
using BlastLab.Application;
using BlastLab.Domain;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Development builds only: live FPS / frame time and a "Bench" button that loads <see cref="BenchmarkScenario"/>,
    /// sets off every charge and measures a fixed time. The result is shown and written to the log
    /// (a line starting with "BENCH", easy to find with adb logcat). Hidden in release builds.
    /// </summary>
    public sealed class PerformanceOverlayView : MonoBehaviour
    {
        [SerializeField] private Text label;
        [SerializeField] private Button benchButton;
        [SerializeField, Min(1f)] private float settleSeconds = 1f;
        [SerializeField, Min(1f)] private float measureSeconds = 10f;
        [SerializeField, Min(0.1f)] private float refreshSeconds = 0.5f;

        private readonly FrameStats live = new FrameStats(120);
        private readonly FrameStats bench = new FrameStats(8192);
        private SandboxBuilder builder;
        private SandboxView sandboxView;
        private BlastController blasts;
        private DebrisPool debris;
        private SplinterBurstView splinters;
        private float nextRefresh;
        private string lastResult = string.Empty;
        private bool running;

        public bool IsRunning => running;
        public FrameReport LastReport { get; private set; }

        /// <param name="splinterView">Optional: its live splinter count is shown too.</param>
        public void Initialize(SandboxBuilder sandboxBuilder, SandboxView view, BlastController blastController, DebrisPool debrisPool,
            SplinterBurstView splinterView = null)
        {
            builder = sandboxBuilder;
            sandboxView = view;
            blasts = blastController;
            debris = debrisPool;
            splinters = splinterView;

            if (!UnityEngine.Debug.isDebugBuild)
            {
                gameObject.SetActive(false);
                return;
            }
            benchButton.onClick.AddListener(StartBenchmark);
        }

        private void OnDestroy()
        {
            if (benchButton != null) benchButton.onClick.RemoveListener(StartBenchmark);
        }

        /// <summary>Challenge levels hide the Bench button (it would replace the level's layout).</summary>
        public void SetBenchAvailable(bool available)
        {
            if (benchButton != null) benchButton.gameObject.SetActive(available);
        }

        /// <summary>Runs the benchmark once for every quality level in the build, then returns to the current level.</summary>
        public void StartBenchmark()
        {
            if (!running && builder != null && !builder.Restrictions.IsActive) StartCoroutine(RunAllLevels());
        }

        private IEnumerator RunAllLevels()
        {
            var original = QualitySettings.GetQualityLevel();
            var summary = new System.Text.StringBuilder();
            yield return RunBenchmark(); // warm-up: the first run pays one-off loading costs, so it is not reported
            UnityEngine.Debug.Log("BENCH_WARMUP_DONE");
            for (var level = 0; level < QualitySettings.names.Length; level++)
            {
                QualitySettings.SetQualityLevel(level, true);
                yield return RunBenchmark();
                summary.Append(QualitySettings.names[level]).Append(": ").Append(LastReport.AverageFps.ToString("0", CultureInfo.InvariantCulture))
                    .Append(" / ").Append(LastReport.OnePercentLowFps.ToString("0", CultureInfo.InvariantCulture)).Append(" fps   ");
            }
            QualitySettings.SetQualityLevel(original, true);
            lastResult = summary.ToString();
            UnityEngine.Debug.Log("BENCH_DONE");
        }

        private void Update()
        {
            live.Add(Time.unscaledDeltaTime);
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + refreshSeconds;

            var report = live.Report();
            var ms = report.AverageFps > 0f ? 1000f / report.AverageFps : 0f;
            label.text = string.Format(CultureInfo.InvariantCulture, "{0:0} fps  {1:0.0} ms  debris {2}  splinters {3}{4}{5}",
                report.AverageFps, ms, debris != null ? debris.ActiveCount : 0, splinters != null ? splinters.LiveParticles : 0,
                running ? "\nBenchmark running..." : string.Empty, lastResult.Length > 0 ? "\n" + lastResult : string.Empty);
        }

        private IEnumerator RunBenchmark()
        {
            running = true;
            benchButton.interactable = false;
            lastResult = string.Empty;

            builder.SetMode(SandboxMode.Build);
            var skipped = builder.ReplaceLayout(BenchmarkScenario.Build(builder.Catalog));
            var objects = builder.Layout.Count;
            yield return new WaitForSecondsRealtime(settleSeconds);

            builder.SetMode(SandboxMode.Launch);
            yield return null;
            foreach (var placed in builder.Layout.Objects)
                if (sandboxView.TryGetCharge(placed.InstanceId, out var charge)) blasts.Detonate(charge);

            bench.Clear();
            var end = Time.realtimeSinceStartup + measureSeconds;
            var peakDebris = 0;
            var timing = new PhaseTiming();
            using (var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                while (Time.realtimeSinceStartup < end)
                {
                    yield return null;
                    bench.Add(Time.unscaledDeltaTime);
                    if (debris != null && debris.ActiveCount > peakDebris) peakDebris = debris.ActiveCount;
                    timing.Sample(gc.Valid ? gc.LastValue : 0);
                }
            }

            LastReport = bench.Report();
            UnityEngine.Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "BENCH device=\"{0}\" gpu=\"{1}\" quality={2} screen={3}x{4} objects={5} skipped={6} peakDebris={7} {8} | {9}",
                SystemInfo.deviceModel, SystemInfo.graphicsDeviceName, QualitySettings.names[QualitySettings.GetQualityLevel()],
                Screen.width, Screen.height, objects, skipped, peakDebris, LastReport, timing));

            benchButton.interactable = true;
            running = false;
        }
    }
}
