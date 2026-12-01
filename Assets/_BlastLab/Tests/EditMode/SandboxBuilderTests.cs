using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Domain;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class SandboxBuilderTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");
        private static readonly ObjectId Beam = new ObjectId("block_beam");

        private SandboxBuilder builder;
        private List<string> events;

        [SetUp]
        public void SetUp()
        {
            var catalog = new ObjectCatalog(new[]
            {
                new ObjectSpec(Cube, ObjectCategory.Block, DurabilityTier.Light, new GridVector(2, 2, 2)),
                new ObjectSpec(Beam, ObjectCategory.Block, DurabilityTier.Medium, new GridVector(6, 1, 1)),
            });
            var rules = new PlacementRules(catalog, new GridBounds(-10, 10, -10, 10, 10), new PlacementLimits(50, 5));
            builder = new SandboxBuilder(rules, new SandboxLayout(), historyLimit: 3);

            events = new List<string>();
            builder.ObjectAdded += p => events.Add($"add {p.InstanceId}");
            builder.ObjectMoved += p => events.Add($"move {p.InstanceId} {p.Position}");
            builder.ObjectRemoved += id => events.Add($"remove {id}");
        }

        private int PlaceCube(int x, int z = 0)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(Cube, new GridVector(x, 0, z), GridRotation.Deg0));
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        [Test]
        public void Place_AddsObject_RaisesEvent_AndEnablesUndo()
        {
            var id = PlaceCube(0);
            Assert.AreEqual(1, builder.Layout.Count);
            CollectionAssert.AreEqual(new[] { $"add {id}" }, events);
            Assert.IsTrue(builder.CanUndo);
            Assert.IsFalse(builder.CanRedo);
        }

        [Test]
        public void Place_Refused_IsNotRecorded()
        {
            PlaceCube(0);
            Assert.AreEqual(PlacementResult.Overlaps, builder.Place(Cube, new GridVector(1, 0, 0), GridRotation.Deg0));
            builder.Undo();
            Assert.IsFalse(builder.CanUndo);
        }

        [Test]
        public void UndoRedo_Place()
        {
            var id = PlaceCube(0);
            Assert.IsTrue(builder.Undo());
            Assert.AreEqual(0, builder.Layout.Count);
            Assert.IsTrue(builder.Redo());
            Assert.IsTrue(builder.Layout.TryGet(id, out _), "Redo must restore the same instance id.");
            CollectionAssert.AreEqual(new[] { $"add {id}", $"remove {id}", $"add {id}" }, events);
        }

        [Test]
        public void UndoRedo_MoveAndDelete_KeepIdsStable()
        {
            var id = PlaceCube(0);
            builder.Move(id, new GridVector(4, 0, 0), GridRotation.Deg0);
            builder.Delete(id);
            Assert.AreEqual(0, builder.Layout.Count);

            builder.Undo(); // delete
            builder.Undo(); // move
            builder.Layout.TryGet(id, out var restored);
            Assert.AreEqual(GridVector.Zero, restored.Position);

            builder.Undo(); // place
            builder.Redo();
            builder.Redo(); // the move still finds the object by id
            builder.Layout.TryGet(id, out var moved);
            Assert.AreEqual(new GridVector(4, 0, 0), moved.Position);
        }

        [Test]
        public void NewAction_ClearsRedo()
        {
            PlaceCube(0);
            builder.Undo();
            PlaceCube(4);
            Assert.IsFalse(builder.CanRedo);
        }

        [Test]
        public void History_IsLimited()
        {
            PlaceCube(-10);
            PlaceCube(-6);
            PlaceCube(-2);
            PlaceCube(2);
            var undone = 0;
            while (builder.Undo()) undone++;
            Assert.AreEqual(3, undone);
            Assert.AreEqual(1, builder.Layout.Count, "The oldest change is beyond the history limit.");
        }

        [Test]
        public void Rotate_TurnsInPlace_OrRefusesWhenBlocked()
        {
            var beam = builder.Place(Beam, new GridVector(0, 0, 0), GridRotation.Deg0);
            Assert.AreEqual(PlacementResult.Ok, beam);
            var beamId = builder.Layout.Objects[0].InstanceId;

            Assert.AreEqual(PlacementResult.Ok, builder.Rotate(beamId));
            builder.Layout.TryGet(beamId, out var turned);
            Assert.AreEqual(GridRotation.Deg90, turned.Rotation);

            PlaceCube(-4, 2); // blocks nothing yet
            builder.Place(Cube, new GridVector(0, 0, 8), GridRotation.Deg0);
            Assert.AreEqual(PlacementResult.Overlaps, builder.Move(beamId, new GridVector(0, 0, 4), GridRotation.Deg90));
        }

        [Test]
        public void Move_ToSameSpot_IsNotRecorded()
        {
            var id = PlaceCube(0);
            Assert.AreEqual(PlacementResult.Ok, builder.Move(id, GridVector.Zero, GridRotation.Deg0));
            builder.Undo();
            Assert.IsFalse(builder.CanUndo);
        }

        [Test]
        public void LaunchMode_LocksEditing_AndHistory()
        {
            var id = PlaceCube(0);
            builder.SetMode(SandboxMode.Launch);

            Assert.AreEqual(PlacementResult.EditingLocked, builder.Place(Cube, new GridVector(4, 0, 0), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.EditingLocked, builder.Delete(id));
            Assert.AreEqual(PlacementResult.EditingLocked, builder.CanPlace(Cube, new GridVector(4, 0, 0), GridRotation.Deg0));
            Assert.IsFalse(builder.CanUndo);
            Assert.IsFalse(builder.Undo());

            builder.SetMode(SandboxMode.Build);
            Assert.IsTrue(builder.CanUndo);
        }

        [Test]
        public void Next_CyclesRotation()
        {
            Assert.AreEqual(GridRotation.Deg90, SandboxBuilder.Next(GridRotation.Deg0));
            Assert.AreEqual(GridRotation.Deg0, SandboxBuilder.Next(GridRotation.Deg270));
        }
    }
}
