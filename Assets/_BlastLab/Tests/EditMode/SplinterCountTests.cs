using BlastLab.Simulation;
using NUnit.Framework;

namespace BlastLab.Tests
{
    /// <summary>TASK 015: splinter counts grow with size and hit strength and never exceed their caps.</summary>
    public class SplinterCountTests
    {
        [Test]
        public void BreakBurst_GrowsWithVolume_UpToTheCap()
        {
            Assert.AreEqual(10, SplinterCount.BreakBurst(0f, 10, 30f, 120));
            Assert.AreEqual(25, SplinterCount.BreakBurst(0.5f, 10, 30f, 120));
            Assert.AreEqual(40, SplinterCount.BreakBurst(1f, 10, 30f, 120));
            Assert.AreEqual(120, SplinterCount.BreakBurst(10f, 10, 30f, 120), "capped");
            Assert.AreEqual(120, SplinterCount.BreakBurst(float.PositiveInfinity, 10, 30f, 120));

            var previous = 0;
            for (var volume = 0f; volume < 8f; volume += 0.25f)
            {
                var count = SplinterCount.BreakBurst(volume, 10, 30f, 120);
                Assert.GreaterOrEqual(count, previous, "monotonic in volume");
                Assert.LessOrEqual(count, 120);
                previous = count;
            }
        }

        [Test]
        public void BreakBurst_BadInputs_GiveSafeCounts()
        {
            Assert.AreEqual(0, SplinterCount.BreakBurst(1f, 10, 30f, 0), "no cap = no splinters");
            Assert.AreEqual(10, SplinterCount.BreakBurst(-3f, 10, 30f, 120), "negative volume counts as none");
            Assert.AreEqual(10, SplinterCount.BreakBurst(float.NaN, 10, 30f, 120));
            Assert.AreEqual(0, SplinterCount.BreakBurst(1f, -5, -1f, 120));
        }

        [Test]
        public void HitBurst_LerpsBetweenMinAndMax_Clamped()
        {
            Assert.AreEqual(6, SplinterCount.HitBurst(0f, 6, 30));
            Assert.AreEqual(18, SplinterCount.HitBurst(0.5f, 6, 30));
            Assert.AreEqual(30, SplinterCount.HitBurst(1f, 6, 30));
            Assert.AreEqual(30, SplinterCount.HitBurst(5f, 6, 30));
            Assert.AreEqual(6, SplinterCount.HitBurst(-1f, 6, 30));
            Assert.AreEqual(6, SplinterCount.HitBurst(float.NaN, 6, 30));
            Assert.AreEqual(6, SplinterCount.HitBurst(1f, 6, 2), "max below min = min");
        }

        [Test]
        public void Strength01_ZeroAtThreshold_OneAtFourTimes()
        {
            Assert.AreEqual(0f, SplinterCount.Strength01(8f, 8f), 1e-6f);
            Assert.AreEqual(0f, SplinterCount.Strength01(4f, 8f), 1e-6f, "below threshold");
            Assert.AreEqual(0.5f, SplinterCount.Strength01(20f, 8f), 1e-6f);
            Assert.AreEqual(1f, SplinterCount.Strength01(32f, 8f), 1e-6f);
            Assert.AreEqual(1f, SplinterCount.Strength01(500f, 8f), 1e-6f);
            Assert.AreEqual(0f, SplinterCount.Strength01(-1f, 8f));
            Assert.AreEqual(1f, SplinterCount.Strength01(1f, 0f), "no threshold: full strength");
        }
    }
}
