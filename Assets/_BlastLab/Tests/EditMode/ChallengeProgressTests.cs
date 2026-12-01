using System;
using BlastLab.Domain;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class ChallengeProgressTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");

        // Instances 1-4 are targets, 5 is not.
        private static ChallengeSpec Spec(int maxCharges = 2, float share = 0.75f) => new ChallengeSpec(
            "tower_01",
            new[]
            {
                new PlacedObject(1, Cube, new GridVector(0, 0, 0), GridRotation.Deg0, isTarget: true),
                new PlacedObject(2, Cube, new GridVector(0, 2, 0), GridRotation.Deg0, isTarget: true),
                new PlacedObject(3, Cube, new GridVector(0, 4, 0), GridRotation.Deg0, isTarget: true),
                new PlacedObject(4, Cube, new GridVector(0, 6, 0), GridRotation.Deg0, isTarget: true),
                new PlacedObject(5, Cube, new GridVector(4, 0, 0), GridRotation.Deg0),
            },
            maxCharges,
            share);

        [Test]
        public void Spec_RoundsRequiredTargetsUp()
        {
            Assert.AreEqual(4, Spec().TargetCount);
            Assert.AreEqual(3, Spec(share: 0.75f).RequiredTargets);
            Assert.AreEqual(3, Spec(share: 0.6f).RequiredTargets);
            Assert.AreEqual(4, Spec(share: 1f).RequiredTargets);
        }

        [Test]
        public void Spec_RejectsInvalidSetup()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Spec(maxCharges: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Spec(share: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Spec(share: 1.5f));
            Assert.Throws<ArgumentException>(() => new ChallengeSpec("empty",
                new[] { new PlacedObject(1, Cube, GridVector.Zero, GridRotation.Deg0) }, 1, 1f));
        }

        [Test]
        public void Charges_RunOut()
        {
            var progress = new ChallengeProgress(Spec(maxCharges: 2));
            Assert.IsTrue(progress.TryUseCharge());
            Assert.IsTrue(progress.TryUseCharge());
            Assert.IsFalse(progress.TryUseCharge());
            Assert.AreEqual(0, progress.ChargesLeft);
        }

        [Test]
        public void Completed_WhenEnoughTargetsDown_IgnoringNonTargetsAndRepeats()
        {
            var progress = new ChallengeProgress(Spec());
            progress.RecordDestroyed(1);
            progress.RecordDestroyed(1); // repeat
            progress.RecordDestroyed(5); // not a target
            progress.RecordDestroyed(2);
            Assert.AreEqual(ChallengeStatus.InProgress, progress.Evaluate(simulationSettled: true));

            progress.RecordDestroyed(3);
            Assert.AreEqual(ChallengeStatus.Completed, progress.Evaluate(simulationSettled: false));
        }

        [Test]
        public void Failed_OnlyWhenOutOfCharges_AndSettled()
        {
            var progress = new ChallengeProgress(Spec(maxCharges: 1));
            progress.TryUseCharge();
            Assert.AreEqual(ChallengeStatus.InProgress, progress.Evaluate(simulationSettled: false));
            Assert.AreEqual(ChallengeStatus.Failed, progress.Evaluate(simulationSettled: true));
        }
    }
}
