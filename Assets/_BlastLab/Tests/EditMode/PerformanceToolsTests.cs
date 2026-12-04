using System.Linq;
using BlastLab.Application;
using BlastLab.Domain;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEditor;

namespace BlastLab.Tests
{
    public class PerformanceToolsTests
    {
        [Test]
        public void FrameStats_AverageIsFramesOverTime()
        {
            var stats = new FrameStats(10);
            stats.Add(0.01f);
            stats.Add(0.03f);
            Assert.AreEqual(2f / 0.04f, stats.AverageFps, 1e-3f); // 50 fps, not the mean of 100 and 33
        }

        [Test]
        public void FrameStats_KeepsOnlyTheLastFrames()
        {
            var stats = new FrameStats(3);
            stats.Add(1f);
            for (var i = 0; i < 3; i++) stats.Add(0.02f);
            Assert.AreEqual(3, stats.Count);
            Assert.AreEqual(50f, stats.AverageFps, 1e-2f);
            Assert.AreEqual(20f, stats.Report().WorstFrameMs, 1e-3f);
        }

        [Test]
        public void FrameStats_OnePercentLow_IsTheSlowestOnePercent()
        {
            var stats = new FrameStats(200);
            for (var i = 0; i < 198; i++) stats.Add(0.01f);
            stats.Add(0.05f);
            stats.Add(0.1f);

            var report = stats.Report();
            Assert.AreEqual(200, report.Frames);
            Assert.AreEqual(2f / 0.15f, report.OnePercentLowFps, 1e-2f); // the 2 slowest of 200: 0.05 s and 0.1 s
            Assert.AreEqual(100f, report.WorstFrameMs, 1e-3f);
        }

        [Test]
        public void FrameStats_IgnoresInvalidFrames_AndEmptyReportIsZero()
        {
            var stats = new FrameStats(4);
            stats.Add(0f);
            stats.Add(float.NaN);
            stats.Add(-1f);
            Assert.AreEqual(0, stats.Count);
            Assert.AreEqual(0, stats.Report().Frames);
        }

        [Test]
        public void Benchmark_IsDeterministic_AndHasChargesAndTowers()
        {
            var catalog = new ObjectCatalog(new[]
            {
                new ObjectSpec(new ObjectId("block_a"), ObjectCategory.Block, DurabilityTier.Light, new GridVector(2, 2, 2)),
                new ObjectSpec(new ObjectId("block_b"), ObjectCategory.Block, DurabilityTier.Medium, new GridVector(6, 1, 1)),
                new ObjectSpec(new ObjectId("charge_a"), ObjectCategory.Charge, DurabilityTier.Light, new GridVector(1, 1, 1)),
            });

            var first = BenchmarkScenario.Build(catalog);
            var second = BenchmarkScenario.Build(catalog);
            CollectionAssert.AreEqual(first, second);
            var towers = BenchmarkScenario.Side * BenchmarkScenario.Side - BenchmarkScenario.ChargeCount;
            Assert.AreEqual(towers * BenchmarkScenario.TowerHeight + BenchmarkScenario.ChargeCount, first.Count);
            Assert.AreEqual(BenchmarkScenario.ChargeCount, first.Count(p => p.ObjectId.Value == "charge_a"));
            Assert.AreEqual(first.Count, first.Select(p => p.InstanceId).Distinct().Count());
        }

        [Test]
        public void Benchmark_WithRealCatalog_FitsThePlacementRules()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>("Assets/_BlastLab/ScriptableObjects/Catalog/ObjectCatalog.asset").BuildCatalog();
            var placement = AssetDatabase.LoadAssetAtPath<PlacementSettings>("Assets/_BlastLab/ScriptableObjects/PlacementSettings.asset");
            var builder = new SandboxBuilder(placement.CreateRules(catalog), new SandboxLayout());

            var scenario = BenchmarkScenario.Build(catalog);
            Assert.AreEqual(0, builder.ReplaceLayout(scenario), "every benchmark object must be placeable");
            Assert.Greater(builder.Layout.Count, 90);
        }
    }
}
