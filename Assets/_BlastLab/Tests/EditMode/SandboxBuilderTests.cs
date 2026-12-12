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

        // ------------------------------------------------------------ Duplicate

        private static readonly ObjectId Orb = new ObjectId("charge_orb");

        private static SandboxBuilder CreateBuilder(GridBounds bounds, PlacementLimits limits)
        {
            var catalog = new ObjectCatalog(new[]
            {
                new ObjectSpec(Cube, ObjectCategory.Block, DurabilityTier.Light, new GridVector(2, 2, 2)),
                new ObjectSpec(Orb, ObjectCategory.Charge, DurabilityTier.Light, new GridVector(1, 1, 1)),
            });
            return new SandboxBuilder(new PlacementRules(catalog, bounds, limits), new SandboxLayout());
        }

        private PlacedObject Get(int id)
        {
            Assert.IsTrue(builder.Layout.TryGet(id, out var placed), $"instance {id} is in the layout");
            return placed;
        }

        [Test]
        public void Duplicate_PlacesCopyRightOfSource()
        {
            var source = PlaceCube(0);
            Assert.AreEqual(PlacementResult.Ok, builder.Duplicate(source, out var copyId));

            Assert.AreNotEqual(0, copyId);
            Assert.AreNotEqual(source, copyId);
            Assert.AreEqual(2, builder.Layout.Count);
            var copy = Get(copyId);
            Assert.AreEqual(Cube, copy.ObjectId);
            Assert.AreEqual(new GridVector(2, 0, 0), copy.Position, "next to the source along +X by its footprint");
            Assert.AreEqual($"add {copyId}", events[events.Count - 1]);
        }

        [Test]
        public void Duplicate_TakesNextCandidate_WhenSpotsAreTaken()
        {
            var source = PlaceCube(0);
            PlaceCube(2); // right taken
            Assert.AreEqual(PlacementResult.Ok, builder.Duplicate(source, out var left));
            Assert.AreEqual(new GridVector(-2, 0, 0), Get(left).Position);

            Assert.AreEqual(PlacementResult.Ok, builder.Duplicate(source, out var front));
            Assert.AreEqual(new GridVector(0, 0, 2), Get(front).Position);

            Assert.AreEqual(PlacementResult.Ok, builder.Duplicate(source, out var back));
            Assert.AreEqual(new GridVector(0, 0, -2), Get(back).Position);

            Assert.AreEqual(PlacementResult.Ok, builder.Duplicate(source, out var top));
            Assert.AreEqual(new GridVector(0, 2, 0), Get(top).Position, "on top when all four sides are taken");
        }

        [Test]
        public void Duplicate_SearchesRings_WhenNeighboursAndTopAreTaken()
        {
            var limited = CreateBuilder(new GridBounds(-10, 10, -10, 10, 2), new PlacementLimits(50, 5)); // no room on top
            limited.Place(Cube, GridVector.Zero, GridRotation.Deg0);
            var source = limited.Layout.Objects[0].InstanceId;
            limited.Place(Cube, new GridVector(2, 0, 0), GridRotation.Deg0);
            limited.Place(Cube, new GridVector(-2, 0, 0), GridRotation.Deg0);
            limited.Place(Cube, new GridVector(0, 0, 2), GridRotation.Deg0);
            limited.Place(Cube, new GridVector(0, 0, -2), GridRotation.Deg0);

            Assert.AreEqual(PlacementResult.Ok, limited.Duplicate(source, out var copyId));
            limited.Layout.TryGet(copyId, out var copy);
            Assert.AreEqual(new GridVector(-2, 0, -2), copy.Position, "first diagonal of ring 1 (fixed order)");
        }

        [Test]
        public void Duplicate_CopiesRotation_AndIsNeverATarget()
        {
            builder.ReplaceLayout(new[] { new PlacedObject(7, Beam, GridVector.Zero, GridRotation.Deg90, isTarget: true) });
            Assert.AreEqual(PlacementResult.Ok, builder.Duplicate(7, out var copyId));

            var copy = Get(copyId);
            Assert.AreEqual(Beam, copy.ObjectId);
            Assert.AreEqual(GridRotation.Deg90, copy.Rotation);
            Assert.IsFalse(copy.IsTarget);
            Assert.AreEqual(new GridVector(1, 0, 0), copy.Position, "the rotated beam is 1 cell wide along X");
        }

        [Test]
        public void Duplicate_NoFreeSpace_ChangesNothing()
        {
            var tiny = CreateBuilder(new GridBounds(0, 2, 0, 2, 2), new PlacementLimits(50, 5));
            tiny.Place(Cube, GridVector.Zero, GridRotation.Deg0);
            var source = tiny.Layout.Objects[0].InstanceId;

            Assert.AreEqual(PlacementResult.NoFreeSpace, tiny.Duplicate(source, out var copyId));
            Assert.AreEqual(0, copyId);
            Assert.AreEqual(1, tiny.Layout.Count);
            Assert.IsTrue(tiny.Undo());
            Assert.IsFalse(tiny.CanUndo, "the refused duplicate is not recorded");
        }

        [Test]
        public void Duplicate_RespectsChargeAndObjectLimits()
        {
            var charges = CreateBuilder(new GridBounds(-10, 10, -10, 10, 10), new PlacementLimits(50, 1));
            charges.Place(Orb, GridVector.Zero, GridRotation.Deg0);
            Assert.AreEqual(PlacementResult.TooManyCharges, charges.Duplicate(charges.Layout.Objects[0].InstanceId, out _));
            Assert.AreEqual(1, charges.Layout.Count);

            var objects = CreateBuilder(new GridBounds(-10, 10, -10, 10, 10), new PlacementLimits(1, 0));
            objects.Place(Cube, GridVector.Zero, GridRotation.Deg0);
            Assert.AreEqual(PlacementResult.TooManyObjects, objects.Duplicate(objects.Layout.Objects[0].InstanceId, out _));
            Assert.AreEqual(1, objects.Layout.Count);
        }

        [Test]
        public void Duplicate_LockedInLaunch_AndUnknownInstance()
        {
            var source = PlaceCube(0);
            Assert.AreEqual(PlacementResult.UnknownInstance, builder.Duplicate(999, out _));

            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(PlacementResult.EditingLocked, builder.Duplicate(source, out var copyId));
            Assert.AreEqual(0, copyId);
            Assert.AreEqual(1, builder.Layout.Count);
        }

        [Test]
        public void Duplicate_IsOneUndoStep_RedoKeepsInstanceId()
        {
            var source = PlaceCube(0);
            builder.Duplicate(source, out var copyId);

            Assert.IsTrue(builder.Undo());
            Assert.AreEqual(1, builder.Layout.Count);
            Assert.IsFalse(builder.Layout.TryGet(copyId, out _));
            Assert.IsTrue(builder.Layout.TryGet(source, out _), "only the copy is undone");

            Assert.IsTrue(builder.Redo());
            Assert.AreEqual(new GridVector(2, 0, 0), Get(copyId).Position, "redo restores the same instance id");
        }

        // ------------------------------------------------------------ Drag scenario

        [Test]
        public void DragMove_ManyPreviewChecks_OneMove_IsExactlyOneRecord()
        {
            var id = PlaceCube(0);
            for (var i = 0; i < 100; i++)
                builder.CanMove(id, new GridVector(i % 8, 0, 4), GridRotation.Deg0); // preview colour every frame
            Assert.AreEqual(PlacementResult.Ok, builder.Move(id, new GridVector(4, 0, 4), GridRotation.Deg0));

            Assert.IsTrue(builder.Undo());
            Assert.AreEqual(GridVector.Zero, Get(id).Position, "one undo returns the object");
            Assert.IsTrue(builder.Undo()); // the placement
            Assert.IsFalse(builder.CanUndo, "the preview checks recorded nothing");
        }

        [Test]
        public void CanMove_AndCanPlace_DoNotChangeTheLayout()
        {
            var a = PlaceCube(0);
            var b = PlaceCube(4);
            var before = new List<PlacedObject>(builder.Layout.Objects);
            var eventsBefore = events.Count;

            builder.CanMove(a, new GridVector(6, 0, 0), GridRotation.Deg90);
            builder.CanMove(b, GridVector.Zero, GridRotation.Deg0); // overlapping
            builder.CanPlace(Cube, new GridVector(-6, 0, 0), GridRotation.Deg0);
            builder.CanPlace(Cube, GridVector.Zero, GridRotation.Deg0);

            Assert.AreEqual(before.Count, builder.Layout.Count);
            for (var i = 0; i < before.Count; i++)
            {
                Assert.AreEqual(before[i].InstanceId, builder.Layout.Objects[i].InstanceId);
                Assert.AreEqual(before[i].Position, builder.Layout.Objects[i].Position);
                Assert.AreEqual(before[i].Rotation, builder.Layout.Objects[i].Rotation);
            }
            Assert.AreEqual(eventsBefore, events.Count);
        }

        // ------------------------------------------------------------ Large footprint (car 9×3×4, TASK 014)

        private static readonly ObjectId Car = new ObjectId("prop_car_sedan");

        private static SandboxBuilder CreateCarBuilder(GridBounds bounds)
        {
            var catalog = new ObjectCatalog(new[]
            {
                new ObjectSpec(Car, ObjectCategory.Prop, DurabilityTier.Medium, new GridVector(9, 3, 4)),
                new ObjectSpec(Cube, ObjectCategory.Block, DurabilityTier.Light, new GridVector(2, 2, 2)),
            });
            return new SandboxBuilder(new PlacementRules(catalog, bounds, new PlacementLimits(50, 5)), new SandboxLayout());
        }

        private static int PlaceCar(SandboxBuilder target, int x, int z, GridRotation rotation = GridRotation.Deg0)
        {
            Assert.AreEqual(PlacementResult.Ok, target.Place(Car, new GridVector(x, 0, z), rotation));
            return target.Layout.Objects[target.Layout.Count - 1].InstanceId;
        }

        [Test]
        public void LargeFootprint_PlaceMoveRotate_RespectTheEdgeAndNeighbours()
        {
            var cars = CreateCarBuilder(new GridBounds(-10, 10, -10, 10, 10));
            Assert.AreEqual(PlacementResult.OutOfBounds, cars.Place(Car, new GridVector(2, 0, 0), GridRotation.Deg0));
            var car = PlaceCar(cars, 0, 5);                                   // x 0..8, z 5..8
            Assert.AreEqual(PlacementResult.Ok, cars.Place(Cube, new GridVector(-2, 0, 5), GridRotation.Deg0));
            var cube = cars.Layout.Objects[1].InstanceId;

            Assert.AreEqual(PlacementResult.OutOfBounds, cars.Rotate(car), "rotated it would be z 5..13");
            Assert.AreEqual(PlacementResult.Overlaps, cars.Move(car, new GridVector(-1, 0, 5), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.Ok, cars.Move(car, new GridVector(0, 0, -10), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.Ok, cars.Rotate(car));             // x 0..3, z -10..-2
            Assert.IsTrue(cars.Layout.TryGet(car, out var turned));
            Assert.AreEqual(GridRotation.Deg90, turned.Rotation);
            Assert.AreEqual(PlacementResult.Ok, cars.Move(cube, new GridVector(4, 0, -4), GridRotation.Deg0), "touching the rotated car");
            Assert.AreEqual(PlacementResult.Overlaps, cars.Move(cube, new GridVector(3, 0, -4), GridRotation.Deg0));
        }

        [Test]
        public void LargeFootprint_Duplicate_PlacesCopyByItsFootprint()
        {
            var cars = CreateCarBuilder(new GridBounds(-20, 20, -20, 20, 10));
            var straight = PlaceCar(cars, 0, 0);
            Assert.AreEqual(PlacementResult.Ok, cars.Duplicate(straight, out var copy));
            Assert.IsTrue(cars.Layout.TryGet(copy, out var placed));
            Assert.AreEqual(new GridVector(9, 0, 0), placed.Position, "one car length to the right");

            var rotated = PlaceCar(cars, -20, -20, GridRotation.Deg90);
            Assert.AreEqual(PlacementResult.Ok, cars.Duplicate(rotated, out var rotatedCopy));
            Assert.IsTrue(cars.Layout.TryGet(rotatedCopy, out var placedRotated));
            Assert.AreEqual(new GridVector(-16, 0, -20), placedRotated.Position, "rotated: 4 cells wide along X");
            Assert.AreEqual(GridRotation.Deg90, placedRotated.Rotation);
        }

        [Test]
        public void LargeFootprint_Duplicate_WhenSurrounded_IsNoFreeSpace_WithoutChanges(
            [Values(GridRotation.Deg0, GridRotation.Deg90)] GridRotation rotation)
        {
            // Room for exactly three cars in a row, one car deep and high: neighbours on both sides, the edge elsewhere.
            var turned = rotation == GridRotation.Deg90;
            var bounds = turned ? new GridBounds(0, 4, -9, 18, 3) : new GridBounds(-9, 18, 0, 4, 3);
            var cars = CreateCarBuilder(bounds);
            var middle = PlaceCar(cars, 0, 0, rotation);
            if (turned)
            {
                PlaceCar(cars, 0, -9, rotation);
                PlaceCar(cars, 0, 9, rotation);
            }
            else
            {
                PlaceCar(cars, -9, 0, rotation);
                PlaceCar(cars, 9, 0, rotation);
            }

            var result = PlacementResult.Ok;
            var copy = -1;
            Assert.DoesNotThrow(() => result = cars.Duplicate(middle, out copy));
            Assert.AreEqual(PlacementResult.NoFreeSpace, result);
            Assert.AreEqual(0, copy);
            Assert.AreEqual(3, cars.Layout.Count);
        }

        [Test]
        public void LargeFootprint_Duplicate_InAnAreaOfExactlyItsSize_IsNoFreeSpace()
        {
            var cars = CreateCarBuilder(new GridBounds(0, 9, 0, 4, 3));
            var car = PlaceCar(cars, 0, 0);
            Assert.AreEqual(PlacementResult.NoFreeSpace, cars.Duplicate(car, out var copy));
            Assert.AreEqual(0, copy);
            Assert.AreEqual(1, cars.Layout.Count);
        }
    }
}
