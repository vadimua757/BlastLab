using System;
using BlastLab.Application;
using BlastLab.Domain;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class TimeControllerTests
    {
        private sealed class FakeTime : ITimeTarget
        {
            public float Scale = -1f;
            public float Fixed = -1f;
            public void Apply(float timeScale, float fixedDeltaTime) { Scale = timeScale; Fixed = fixedDeltaTime; }
        }

        private FakeTime target;
        private TimeController time;

        [SetUp]
        public void SetUp()
        {
            target = new FakeTime();
            time = new TimeController(target, 0.02f, 0.25f);
        }

        [Test]
        public void StartsAtNormalSpeed()
        {
            Assert.AreEqual(1f, target.Scale);
            Assert.AreEqual(0.02f, target.Fixed, 1e-6f);
        }

        [Test]
        public void Slow_ScalesTimeAndPhysicsStep()
        {
            time.SetSlow(true);
            Assert.AreEqual(0.25f, target.Scale);
            Assert.AreEqual(0.005f, target.Fixed, 1e-6f, "Physics step shrinks with time, so slow motion stays smooth.");
        }

        [Test]
        public void Pause_StopsTime_AndResumesToPreviousSpeed()
        {
            time.SetSlow(true);
            time.TogglePause();
            Assert.AreEqual(0f, target.Scale);
            Assert.Greater(target.Fixed, 0f, "Physics step is never zero.");

            time.TogglePause();
            Assert.AreEqual(0.25f, target.Scale, "Un-pausing returns to slow motion.");
        }

        [Test]
        public void ResetToNormal_ClearsSlowAndPause()
        {
            time.SetSlow(true);
            time.SetPaused(true);
            time.ResetToNormal();
            Assert.AreEqual(1f, target.Scale);
            Assert.AreEqual(0.02f, target.Fixed, 1e-6f);
            Assert.IsFalse(time.IsSlow);
            Assert.IsFalse(time.IsPaused);
        }

        [Test]
        public void Changed_FiresOnlyOnRealChanges()
        {
            var changes = 0;
            time.Changed += () => changes++;
            time.SetSlow(false);
            time.SetPaused(false);
            Assert.AreEqual(0, changes);
            time.ToggleSlow();
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void InvalidSetup_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new TimeController(null, 0.02f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TimeController(target, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TimeController(target, 0.02f, 1f));
        }

        [Test]
        public void RestartLaunch_OnlyInLaunchMode()
        {
            var catalog = new ObjectCatalog(new[]
            {
                new ObjectSpec(new ObjectId("block_cube"), ObjectCategory.Block, DurabilityTier.Light, new GridVector(2, 2, 2)),
            });
            var builder = new SandboxBuilder(new PlacementRules(catalog, new GridBounds(-10, 10, -10, 10, 10), new PlacementLimits(10, 2)), new SandboxLayout());
            builder.Place(new ObjectId("block_cube"), GridVector.Zero, GridRotation.Deg0);
            var restarts = 0;
            builder.LaunchRestarted += () => restarts++;

            Assert.IsFalse(builder.RestartLaunch(), "Nothing to restart in build mode.");
            builder.SetMode(SandboxMode.Launch);
            Assert.IsTrue(builder.RestartLaunch());
            Assert.AreEqual(1, restarts);
            Assert.AreEqual(SandboxMode.Launch, builder.Mode, "Restart stays in launch mode.");
            Assert.AreEqual(1, builder.Layout.Count, "The layout (the snapshot) is untouched.");
        }
    }
}
