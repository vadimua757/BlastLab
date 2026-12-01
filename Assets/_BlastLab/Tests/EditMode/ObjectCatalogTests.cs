using System;
using BlastLab.Domain;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class ObjectCatalogTests
    {
        private static ObjectSpec Spec(string id, ObjectCategory category = ObjectCategory.Block, int x = 2, int y = 2, int z = 2) =>
            new ObjectSpec(new ObjectId(id), category, DurabilityTier.Medium, new GridVector(x, y, z));

        [TestCase("block_cube")]
        [TestCase("charge_orb2")]
        public void ObjectId_AcceptsValid(string value) => Assert.IsTrue(ObjectId.IsValid(value));

        [TestCase("")]
        [TestCase(null)]
        [TestCase("Block")]
        [TestCase("block cube")]
        [TestCase("block-cube")]
        public void ObjectId_RejectsInvalid(string value)
        {
            Assert.IsFalse(ObjectId.IsValid(value));
            Assert.Throws<ArgumentException>(() => new ObjectId(value));
        }

        [Test]
        public void ObjectId_EqualityByValue() => Assert.AreEqual(new ObjectId("block_cube"), new ObjectId("block_cube"));

        [Test]
        public void Spec_RejectsZeroSize() =>
            Assert.Throws<ArgumentException>(() => Spec("block_flat", y: 0));

        [Test]
        public void Spec_RotationSwapsXAndZ()
        {
            var beam = Spec("block_beam", x: 6, y: 1, z: 1);
            Assert.AreEqual(new GridVector(6, 1, 1), beam.GetFootprint(GridRotation.Deg0));
            Assert.AreEqual(new GridVector(1, 1, 6), beam.GetFootprint(GridRotation.Deg90));
            Assert.AreEqual(new GridVector(6, 1, 1), beam.GetFootprint(GridRotation.Deg180));
            Assert.AreEqual(new GridVector(1, 1, 6), beam.GetFootprint(GridRotation.Deg270));
        }

        [Test]
        public void Catalog_RejectsDuplicateIds() =>
            Assert.Throws<ArgumentException>(() => new ObjectCatalog(new[] { Spec("block_cube"), Spec("block_cube") }));

        [Test]
        public void Catalog_KeepsOrder_AndFindsById()
        {
            var catalog = new ObjectCatalog(new[] { Spec("block_b"), Spec("block_a") });
            Assert.AreEqual("block_b", catalog.All[0].Id.Value);
            Assert.IsTrue(catalog.TryGet(new ObjectId("block_a"), out var found));
            Assert.AreEqual("block_a", found.Id.Value);
            Assert.IsFalse(catalog.Contains(new ObjectId("block_missing")));
        }
    }
}
