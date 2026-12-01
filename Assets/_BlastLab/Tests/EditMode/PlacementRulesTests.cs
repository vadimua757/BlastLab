using System;
using BlastLab.Domain;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class PlacementRulesTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");
        private static readonly ObjectId Beam = new ObjectId("block_beam");
        private static readonly ObjectId Orb = new ObjectId("charge_orb");

        private SandboxLayout layout;
        private PlacementRules rules;

        [SetUp]
        public void SetUp()
        {
            var catalog = new ObjectCatalog(new[]
            {
                new ObjectSpec(Cube, ObjectCategory.Block, DurabilityTier.Light, new GridVector(2, 2, 2)),
                new ObjectSpec(Beam, ObjectCategory.Block, DurabilityTier.Medium, new GridVector(6, 1, 1)),
                new ObjectSpec(Orb, ObjectCategory.Charge, DurabilityTier.Fragile, new GridVector(1, 1, 1)),
            });
            layout = new SandboxLayout();
            rules = new PlacementRules(catalog, new GridBounds(-10, 10, -10, 10, 10), new PlacementLimits(maxObjects: 5, maxCharges: 1));
        }

        private PlacementResult Place(ObjectId id, int x, int y, int z, GridRotation rotation = GridRotation.Deg0) =>
            rules.TryPlace(layout, id, new GridVector(x, y, z), rotation, out _);

        [Test]
        public void Place_OnFreeCells_Succeeds()
        {
            Assert.AreEqual(PlacementResult.Ok, Place(Cube, 0, 0, 0));
            Assert.AreEqual(1, layout.Count);
        }

        [Test]
        public void Place_UnknownObject_Fails() =>
            Assert.AreEqual(PlacementResult.UnknownObject, Place(new ObjectId("block_missing"), 0, 0, 0));

        [Test]
        public void Place_OutsideBounds_Fails()
        {
            Assert.AreEqual(PlacementResult.OutOfBounds, Place(Cube, 9, 0, 0));  // 9 + 2 > 10
            Assert.AreEqual(PlacementResult.OutOfBounds, Place(Cube, 0, -1, 0)); // below the floor
            Assert.AreEqual(PlacementResult.OutOfBounds, Place(Cube, 0, 9, 0));  // too high
            Assert.AreEqual(0, layout.Count);
        }

        [Test]
        public void Place_Overlapping_Fails_ButTouching_Succeeds()
        {
            Place(Cube, 0, 0, 0);
            Assert.AreEqual(PlacementResult.Overlaps, Place(Cube, 1, 0, 1));
            Assert.AreEqual(PlacementResult.Ok, Place(Cube, 2, 0, 0)); // side by side
            Assert.AreEqual(PlacementResult.Ok, Place(Cube, 0, 2, 0)); // stacked on top
        }

        [Test]
        public void Place_UsesRotatedFootprint()
        {
            Assert.AreEqual(PlacementResult.OutOfBounds, Place(Beam, 0, 0, 5, GridRotation.Deg90)); // z 5..11
            Assert.AreEqual(PlacementResult.Ok, Place(Beam, 0, 0, 4, GridRotation.Deg90));          // z 4..10
        }

        [Test]
        public void Place_RespectsObjectAndChargeLimits()
        {
            Assert.AreEqual(PlacementResult.Ok, Place(Orb, 0, 0, 0));
            Assert.AreEqual(PlacementResult.TooManyCharges, Place(Orb, 2, 0, 0));

            Place(Cube, -10, 0, -10);
            Place(Cube, -6, 0, -10);
            Place(Cube, -2, 0, -10);
            Place(Cube, 2, 0, -10);
            Assert.AreEqual(5, layout.Count);
            Assert.AreEqual(PlacementResult.TooManyObjects, Place(Cube, 6, 0, -10));
        }

        [Test]
        public void Move_ToFreeSpot_Succeeds_AndMayOverlapItself()
        {
            rules.TryPlace(layout, Cube, new GridVector(0, 0, 0), GridRotation.Deg0, out var placed);

            Assert.AreEqual(PlacementResult.Ok, rules.TryMove(layout, placed.InstanceId, new GridVector(1, 0, 0), GridRotation.Deg90));
            layout.TryGet(placed.InstanceId, out var moved);
            Assert.AreEqual(new GridVector(1, 0, 0), moved.Position);
            Assert.AreEqual(GridRotation.Deg90, moved.Rotation);
        }

        [Test]
        public void Move_OntoAnotherObject_Fails_AndKeepsOldPosition()
        {
            rules.TryPlace(layout, Cube, new GridVector(0, 0, 0), GridRotation.Deg0, out var first);
            Place(Cube, 4, 0, 0);

            Assert.AreEqual(PlacementResult.Overlaps, rules.TryMove(layout, first.InstanceId, new GridVector(3, 0, 0), GridRotation.Deg0));
            layout.TryGet(first.InstanceId, out var unchanged);
            Assert.AreEqual(GridVector.Zero, unchanged.Position);
        }

        [Test]
        public void Move_UnknownInstance_Fails() =>
            Assert.AreEqual(PlacementResult.UnknownInstance, rules.TryMove(layout, 42, GridVector.Zero, GridRotation.Deg0));

        [Test]
        public void Layout_RemoveAndReAdd_KeepsInstanceId_ForUndo()
        {
            rules.TryPlace(layout, Cube, GridVector.Zero, GridRotation.Deg0, out var placed);
            Assert.IsTrue(layout.Remove(placed.InstanceId, out var removed));
            layout.Add(removed);

            Assert.IsTrue(layout.TryGet(placed.InstanceId, out _));
            Assert.Throws<InvalidOperationException>(() => layout.Add(removed));

            rules.TryPlace(layout, Cube, new GridVector(4, 0, 0), GridRotation.Deg0, out var next);
            Assert.AreNotEqual(placed.InstanceId, next.InstanceId);
        }
    }
}
