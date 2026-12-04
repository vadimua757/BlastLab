using BlastLab.Application;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class QualityTests
    {
        private static readonly string[] Mobile = { "Low", "Medium", "High" };
        private static readonly string[] Desktop = { "Low", "Medium", "High", "PC" };

        [Test]
        public void Resolve_Auto_UsesDetectedLevel_ElsePlatformDefault()
        {
            Assert.AreEqual("Medium", QualityLevels.Resolve(new PlayerPreferences(), Mobile, "Medium"));
            Assert.AreEqual("Low", QualityLevels.Resolve(new PlayerPreferences(detectedQuality: "Low"), Mobile, "Medium"));
            Assert.AreEqual("PC", QualityLevels.Resolve(new PlayerPreferences(), Desktop, "PC"));
        }

        [Test]
        public void Resolve_ManualChoice_WinsOverDetected_AndUnknownFallsBack()
        {
            Assert.AreEqual("High", QualityLevels.Resolve(new PlayerPreferences("High", detectedQuality: "Low"), Mobile, "Medium"));
            Assert.AreEqual("Medium", QualityLevels.Resolve(new PlayerPreferences("PC"), Mobile, "Medium")); // PC is not in phone builds
            Assert.AreEqual("Low", QualityLevels.Resolve(new PlayerPreferences("Ultra"), Mobile, "Missing"));
            Assert.IsNull(QualityLevels.Resolve(new PlayerPreferences(), new string[0], "Medium"));
        }

        [Test]
        public void Lower_StepsDownAndStopsAtTheCheapest()
        {
            Assert.AreEqual("Medium", QualityLevels.Lower(Mobile, "High"));
            Assert.AreEqual("Low", QualityLevels.Lower(Mobile, "Medium"));
            Assert.IsNull(QualityLevels.Lower(Mobile, "Low"));
            Assert.IsNull(QualityLevels.Lower(Mobile, "PC"));
        }

        [Test]
        public void NextChoice_CyclesThroughAutoAndEveryLevel()
        {
            var choice = QualityLevels.Auto;
            var seen = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 4; i++)
            {
                choice = QualityLevels.NextChoice(Mobile, choice);
                seen.Add(choice);
            }
            CollectionAssert.AreEqual(new[] { "Low", "Medium", "High", QualityLevels.Auto }, seen);
            Assert.AreEqual(QualityLevels.Auto, QualityLevels.NextChoice(Mobile, "PC"));
        }

        // Frame times 1/32 s (32 fps, slow) and 1/64 s (64 fps, fast) add up exactly, so windows end on known frames.
        private const float Slow = 1f / 32f;
        private const float Fast = 1f / 64f;

        private static bool Feed(AutoQualityPolicy policy, float delta, int frames)
        {
            var stepped = false;
            for (var i = 0; i < frames; i++) stepped |= policy.AddFrame(delta);
            return stepped;
        }

        [Test]
        public void Policy_TwoSlowWindowsInARow_StepDownOnce()
        {
            var policy = new AutoQualityPolicy(60f, windowSeconds: 1f, slowWindowsNeeded: 2, graceSeconds: 0f);
            Assert.IsFalse(Feed(policy, Slow, 63));
            Assert.IsTrue(policy.AddFrame(Slow)); // end of the second slow window
            Assert.IsFalse(Feed(policy, Slow, 63), "starts over after stepping down");
        }

        [Test]
        public void Policy_FastFrames_AndSeparateSlowWindows_DoNotStepDown()
        {
            var policy = new AutoQualityPolicy(60f, windowSeconds: 1f, slowWindowsNeeded: 2, graceSeconds: 0f);
            Assert.IsFalse(Feed(policy, Fast, 64 * 10));
            Assert.IsFalse(Feed(policy, Slow, 32));
            Assert.IsFalse(Feed(policy, Fast, 64)); // a good window resets the count
            Assert.IsFalse(Feed(policy, Slow, 32));
            Assert.IsTrue(Feed(policy, Slow, 32));
        }

        [Test]
        public void Policy_IgnoresGracePeriod_AndHitches()
        {
            var policy = new AutoQualityPolicy(60f, windowSeconds: 1f, slowWindowsNeeded: 1, graceSeconds: 2f);
            Assert.IsFalse(Feed(policy, Slow, 64)); // the first 2 s do not count
            Assert.IsFalse(Feed(policy, 3f, 10));   // loading hitches are not frames
            Assert.IsFalse(Feed(policy, Fast, 64));
            Assert.IsTrue(Feed(policy, Slow, 32));
        }

        [Test]
        public void Policy_Restart_WaitsTheGracePeriodAgain()
        {
            var policy = new AutoQualityPolicy(60f, windowSeconds: 1f, slowWindowsNeeded: 1, graceSeconds: 1f);
            Assert.IsFalse(Feed(policy, Slow, 40));
            policy.Restart();
            Assert.IsFalse(Feed(policy, Slow, 63));
            Assert.IsTrue(policy.AddFrame(Slow));
        }
    }
}
