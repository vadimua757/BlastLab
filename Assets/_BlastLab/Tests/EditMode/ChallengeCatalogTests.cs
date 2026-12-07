using System;
using BlastLab.Domain;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class ChallengeCatalogTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");
        private static readonly ObjectId Orb = new ObjectId("charge_orb");
        private static readonly ObjectId BigOrb = new ObjectId("charge_big");

        private static ChallengeSpec Level(string id, params PlacedObject[] objects) =>
            new ChallengeSpec(id, objects.Length > 0 ? objects : new[] { Target(1, 0) }, 3, 1f, 2, 1);

        private static PlacedObject Target(int id, int x) =>
            new PlacedObject(id, Cube, new GridVector(x, 0, 0), GridRotation.Deg0, isTarget: true);

        private static ChallengeCatalog Catalog() => new ChallengeCatalog(new[] { Level("a"), Level("b"), Level("c") });

        private static ChallengeResult Won(int charges, int stars) => new ChallengeResult(ChallengeStatus.Completed, charges, stars);

        // --- ChallengeProgressData ---

        [Test]
        public void Data_Submit_KeepsBest_NotLast()
        {
            var data = new ChallengeProgressData();
            Assert.IsTrue(data.Submit("a", Won(3, 1)));
            Assert.IsTrue(data.Submit("a", Won(1, 3)));
            Assert.IsFalse(data.Submit("a", Won(2, 2)), "worse result changes nothing");

            Assert.IsTrue(data.TryGet("a", out var record));
            Assert.AreEqual(3, record.BestStars);
            Assert.AreEqual(1, record.FewestCharges);
        }

        [Test]
        public void Data_Submit_StarsAndChargesImproveIndependently()
        {
            var data = new ChallengeProgressData();
            data.Submit("a", Won(2, 3));
            Assert.IsTrue(data.Submit("a", Won(1, 2)), "fewer charges is an improvement even with fewer stars");
            data.TryGet("a", out var record);
            Assert.AreEqual(3, record.BestStars);
            Assert.AreEqual(1, record.FewestCharges);
        }

        [Test]
        public void Data_Submit_IgnoresFailed()
        {
            var data = new ChallengeProgressData();
            Assert.IsFalse(data.Submit("a", new ChallengeResult(ChallengeStatus.Failed, 2, 0)));
            Assert.AreEqual(0, data.Count);
            Assert.AreEqual(0, data.BestStars("a"));
            Assert.AreEqual(0, data.BestStars(null));
        }

        [Test]
        public void Data_KeepsUnknownIds()
        {
            var data = new ChallengeProgressData();
            data.Set("removed_level", new ChallengeRecord(2, 3));
            Assert.AreEqual(2, data.BestStars("removed_level"));
            Assert.Throws<ArgumentException>(() => data.Set("", new ChallengeRecord(1, 1)));
        }

        // --- ChallengeCatalog ---

        [Test]
        public void Catalog_RejectsEmptyNullAndDuplicates()
        {
            Assert.Throws<ArgumentException>(() => new ChallengeCatalog(new ChallengeSpec[0]));
            Assert.Throws<ArgumentException>(() => new ChallengeCatalog(new[] { Level("a"), null }));
            Assert.Throws<ArgumentException>(() => new ChallengeCatalog(new[] { Level("a"), Level("a") }));
            Assert.Throws<ArgumentNullException>(() => new ChallengeCatalog(null));
        }

        [Test]
        public void Catalog_IndexOf_AndOrder()
        {
            var catalog = Catalog();
            Assert.AreEqual(3, catalog.Count);
            Assert.AreEqual(1, catalog.IndexOf("b"));
            Assert.AreEqual(-1, catalog.IndexOf("x"));
            Assert.AreEqual(-1, catalog.IndexOf(null));
            Assert.AreEqual("c", catalog[2].Id);
        }

        [Test]
        public void Catalog_UnlocksSequentially_AfterOneStar()
        {
            var catalog = Catalog();
            var data = new ChallengeProgressData();
            Assert.IsTrue(catalog.IsUnlocked(0, data), "first level is always open");
            Assert.IsTrue(catalog.IsUnlocked(0, null));
            Assert.IsFalse(catalog.IsUnlocked(1, data));
            Assert.IsFalse(catalog.IsUnlocked(2, data));

            data.Submit("a", Won(3, 1));
            Assert.IsTrue(catalog.IsUnlocked(1, data));
            Assert.IsFalse(catalog.IsUnlocked(2, data), "only the next one opens");

            Assert.IsFalse(catalog.IsUnlocked(-1, data));
            Assert.IsFalse(catalog.IsUnlocked(3, data));
        }

        // --- ChallengeValidator ---

        private static PlacementRules Rules() => new PlacementRules(
            new ObjectCatalog(new[]
            {
                new ObjectSpec(Cube, ObjectCategory.Block, DurabilityTier.Light, new GridVector(2, 2, 2)),
                new ObjectSpec(Orb, ObjectCategory.Charge, DurabilityTier.Light, new GridVector(1, 1, 1)),
                new ObjectSpec(BigOrb, ObjectCategory.Charge, DurabilityTier.Light, new GridVector(1, 1, 1)),
            }),
            new GridBounds(-10, 10, -10, 10, 10),
            new PlacementLimits(50, 5));

        [Test]
        public void Validator_ValidLevel_HasNoErrors()
        {
            var spec = new ChallengeSpec("ok", new[] { Target(1, 0), Target(2, 2) }, 3, 1f, 2, 1, new[] { Orb });
            CollectionAssert.IsEmpty(ChallengeValidator.Validate(spec, Rules()));
        }

        [Test]
        public void Warnings_TargetWithSomethingOnTop()
        {
            var spec = new ChallengeSpec("stack", new[]
                {
                    Target(1, 0),                                                                          // covered by #2
                    new PlacedObject(2, Cube, new GridVector(1, 2, 0), GridRotation.Deg0),                // half on top of #1
                    Target(3, 4),                                                                          // free top
                    new PlacedObject(4, Cube, new GridVector(6, 2, 0), GridRotation.Deg0),                 // beside, not on #3
                    new PlacedObject(5, Cube, new GridVector(4, 4, 0), GridRotation.Deg0, isTarget: true), // floats above #3: gap
                },
                3, 1f, 2, 1, new[] { Orb });

            var warnings = ChallengeValidator.Warnings(spec, Rules().Catalog);
            Assert.AreEqual(1, warnings.Count, string.Join("\n", warnings));
            StringAssert.Contains("target #1", warnings[0]);
            StringAssert.Contains("#2", warnings[0]);

            var clean = new ChallengeSpec("ok", new[] { Target(1, 0), Target(2, 2) }, 3, 1f, 2, 1, new[] { Orb });
            CollectionAssert.IsEmpty(ChallengeValidator.Warnings(clean, Rules().Catalog));
        }

        [Test]
        public void Validator_ReportsEveryProblem()
        {
            var spec = new ChallengeSpec("bad", new[]
                {
                    Target(1, 0),
                    Target(1, 4),                                                                         // duplicate id
                    new PlacedObject(2, Cube, new GridVector(1, 0, 0), GridRotation.Deg0),                // overlaps #1
                    new PlacedObject(3, Cube, new GridVector(9, 0, 0), GridRotation.Deg0),                // out of bounds
                    new PlacedObject(4, new ObjectId("ghost"), new GridVector(-6, 0, 0), GridRotation.Deg0), // unknown
                    new PlacedObject(5, Orb, new GridVector(-8, 0, 0), GridRotation.Deg0),                 // charge
                },
                3, 1f, 2, 1, new[] { Orb, Cube, new ObjectId("missing") });

            var errors = ChallengeValidator.Validate(spec, Rules());
            Assert.AreEqual(7, errors.Count, string.Join("\n", errors));
            StringAssert.Contains("unique", errors[0]);
            StringAssert.Contains("Overlaps", errors[1]);
            StringAssert.Contains("OutOfBounds", errors[2]);
            StringAssert.Contains("unknown object", errors[3]);
            StringAssert.Contains("cannot be charges", errors[4]);
            StringAssert.Contains("not a charge", errors[5]);
            StringAssert.Contains("not in the catalog", errors[6]);
        }
    }
}
