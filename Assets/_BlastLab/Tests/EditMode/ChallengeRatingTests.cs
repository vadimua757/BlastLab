using System;
using BlastLab.Domain;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class ChallengeRatingTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");
        private static readonly ObjectId Orb = new ObjectId("charge_orb");

        private static readonly PlacedObject[] Tower =
        {
            new PlacedObject(1, Cube, new GridVector(0, 0, 0), GridRotation.Deg0, isTarget: true),
            new PlacedObject(2, Cube, new GridVector(0, 2, 0), GridRotation.Deg0, isTarget: true),
            new PlacedObject(3, Cube, new GridVector(4, 0, 0), GridRotation.Deg0),
        };

        private static ChallengeSpec Spec(int max = 5, int two = 3, int three = 1) =>
            new ChallengeSpec("tower", Tower, max, 1f, two, three);

        // --- StarRating ---

        [TestCase(0, 3)]
        [TestCase(1, 3)]
        [TestCase(2, 2)]
        [TestCase(3, 2)]
        [TestCase(4, 1)]
        [TestCase(5, 1)]
        [TestCase(9, 1)]
        public void Rate_Completed_ByChargesUsed(int charges, int stars) =>
            Assert.AreEqual(stars, StarRating.Rate(Spec(), ChallengeStatus.Completed, charges));

        [Test]
        public void Rate_NotCompleted_IsZero()
        {
            Assert.AreEqual(0, StarRating.Rate(Spec(), ChallengeStatus.Failed, 1));
            Assert.AreEqual(0, StarRating.Rate(Spec(), ChallengeStatus.InProgress, 1));
        }

        [Test]
        public void Rate_RejectsNegativeChargesAndNullSpec()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => StarRating.Rate(Spec(), ChallengeStatus.Completed, -1));
            Assert.Throws<ArgumentNullException>(() => StarRating.Rate(null, ChallengeStatus.Completed, 1));
        }

        [Test]
        public void Rate_EqualThresholds_SkipTwoStars()
        {
            var spec = Spec(max: 3, two: 2, three: 2);
            Assert.AreEqual(3, StarRating.Rate(spec, ChallengeStatus.Completed, 2));
            Assert.AreEqual(1, StarRating.Rate(spec, ChallengeStatus.Completed, 3));
        }

        // --- ChallengeSpec thresholds ---

        [Test]
        public void Spec_StoresThresholds_AndDedupsAllowedCharges()
        {
            var spec = new ChallengeSpec("tower", Tower, 4, 0.5f, 3, 2, new[] { Orb, Orb });
            Assert.AreEqual(3, spec.TwoStarCharges);
            Assert.AreEqual(2, spec.ThreeStarCharges);
            CollectionAssert.AreEqual(new[] { Orb }, spec.AllowedCharges);
            Assert.AreEqual(1, spec.RequiredTargets);
        }

        [Test]
        public void Spec_OldConstructor_ThresholdsEqualMax_AndAnyCharge()
        {
            var spec = new ChallengeSpec("tower", Tower, 3, 1f);
            Assert.AreEqual(3, spec.TwoStarCharges);
            Assert.AreEqual(3, spec.ThreeStarCharges);
            Assert.IsEmpty(spec.AllowedCharges);
            Assert.AreEqual(3, StarRating.Rate(spec, ChallengeStatus.Completed, 3));
        }

        [Test]
        public void Spec_RejectsBadThresholds()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Spec(max: 5, two: 3, three: 0), "3-star below 1");
            Assert.Throws<ArgumentOutOfRangeException>(() => Spec(max: 5, two: 2, three: 3), "3-star above 2-star");
            Assert.Throws<ArgumentOutOfRangeException>(() => Spec(max: 3, two: 4, three: 1), "2-star above max");
            Assert.Throws<ArgumentException>(() => new ChallengeSpec("tower", Tower, 3, 1f, 2, 1, new[] { default(ObjectId) }));
            Assert.DoesNotThrow(() => Spec(max: 1, two: 1, three: 1));
        }

        // --- ChallengeResult ---

        [Test]
        public void Result_For_UsesStarRating()
        {
            var result = ChallengeResult.For(Spec(), ChallengeStatus.Completed, 2);
            Assert.AreEqual(2, result.Stars);
            Assert.IsTrue(result.IsCompleted);
            Assert.AreEqual(0, ChallengeResult.For(Spec(), ChallengeStatus.Failed, 2).Stars);
        }

        [Test]
        public void Result_RejectsInconsistentValues()
        {
            Assert.Throws<ArgumentException>(() => new ChallengeResult(ChallengeStatus.Failed, 1, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ChallengeResult(ChallengeStatus.Completed, 1, 4));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ChallengeResult(ChallengeStatus.Completed, -1, 1));
        }

        // --- ChallengeProgress.Reset ---

        [Test]
        public void Progress_Reset_ClearsChargesAndTargets()
        {
            var progress = new ChallengeProgress(Spec(max: 2, two: 2, three: 1));
            progress.TryUseCharge();
            progress.TryUseCharge();
            progress.RecordDestroyed(1);
            progress.Reset();

            Assert.AreEqual(0, progress.ChargesUsed);
            Assert.AreEqual(2, progress.ChargesLeft);
            Assert.AreEqual(0, progress.TargetsDestroyed);
            progress.RecordDestroyed(1);
            progress.RecordDestroyed(2);
            Assert.AreEqual(ChallengeStatus.Completed, progress.Evaluate(false), "targets still count after a reset");
        }
    }
}
