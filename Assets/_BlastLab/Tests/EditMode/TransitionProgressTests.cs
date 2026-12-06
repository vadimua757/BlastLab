using BlastLab.Presentation;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class TransitionProgressTests
    {
        [Test]
        public void New_StartsAtItsEnd()
        {
            var shown = new TransitionProgress(true);
            var hidden = new TransitionProgress(false);
            Assert.AreEqual(1f, shown.Value);
            Assert.AreEqual(0f, hidden.Value);
            Assert.IsTrue(shown.IsDone);
            Assert.IsTrue(hidden.IsDone);
        }

        [Test]
        public void Tick_ReachesTargetInDuration()
        {
            var progress = new TransitionProgress(false);
            progress.SetTarget(true);
            Assert.IsFalse(progress.Tick(0.09f, 0.18f));
            Assert.AreEqual(0.5f, progress.Value, 1e-4f);
            Assert.IsTrue(progress.Tick(0.2f, 0.18f));
            Assert.AreEqual(1f, progress.Value);
        }

        [Test]
        public void Reversal_ContinuesFromCurrentValue()
        {
            var progress = new TransitionProgress(false);
            progress.SetTarget(true);
            progress.Tick(0.06f, 0.18f);
            var mid = progress.Value;

            progress.SetTarget(false);
            Assert.AreEqual(mid, progress.Value, "changing the target must not jump");
            progress.Tick(0.03f, 0.18f);
            Assert.Less(progress.Value, mid);
            Assert.Greater(progress.Value, 0f);
            Assert.IsTrue(progress.Tick(1f, 0.18f));
            Assert.AreEqual(0f, progress.Value);
        }

        [Test]
        public void ZeroDuration_JumpsToTarget()
        {
            var progress = new TransitionProgress(true);
            progress.SetTarget(false);
            Assert.IsTrue(progress.Tick(0f, 0f));
            Assert.AreEqual(0f, progress.Value);
        }

        [Test]
        public void NegativeDelta_DoesNotMoveBackwards()
        {
            var progress = new TransitionProgress(false);
            progress.SetTarget(true);
            progress.Tick(0.05f, 0.18f);
            var before = progress.Value;
            progress.Tick(-1f, 0.18f);
            Assert.AreEqual(before, progress.Value);
        }

        [Test]
        public void Eased_IsSmoothstep_AndMonotonic()
        {
            var progress = new TransitionProgress(false);
            progress.SetTarget(true);
            Assert.AreEqual(0f, progress.Eased);
            var last = 0f;
            for (var i = 0; i < 10; i++)
            {
                progress.Tick(0.1f, 1f);
                Assert.GreaterOrEqual(progress.Eased, last);
                last = progress.Eased;
            }
            Assert.AreEqual(1f, progress.Eased, 1e-5f);

            var half = new TransitionProgress(false);
            half.SetTarget(true);
            half.Tick(0.5f, 1f);
            Assert.AreEqual(0.5f, half.Eased, 1e-5f);
        }
    }
}
