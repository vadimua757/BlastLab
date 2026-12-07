using BlastLab.Application;
using BlastLab.Domain;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    public class DragSessionTests
    {
        private const float ScreenHeight = 1000f; // slop 0.02 → 20 px
        private static readonly ObjectId Cube = new ObjectId("block_cube");
        private static readonly DragTuning Tuning = new DragTuning(0.25f, 0.02f, 1f, 0.3f, 0.07f, true);
        private static readonly Vector2 Start = new Vector2(500f, 500f);

        private DragSession session;

        [SetUp]
        public void SetUp() => session = new DragSession(Tuning);

        [Test]
        public void FromCatalog_StartsDraggingImmediately()
        {
            Assert.IsTrue(session.BeginFromCatalog(Cube, GridRotation.Deg90, Start));
            Assert.AreEqual(DragState.Dragging, session.State);
            Assert.AreEqual(DragKind.FromCatalog, session.Kind);
            Assert.AreEqual(Cube, session.Item);
            Assert.AreEqual(GridRotation.Deg90, session.Rotation);
            Assert.IsTrue(session.OwnsPointer);
        }

        [Test]
        public void IsCatalogDragStart_HorizontalScrolls_UpwardOrHoldDrags()
        {
            Assert.IsFalse(DragSession.IsCatalogDragStart(new Vector2(40f, 5f), 0.05f, Tuning), "horizontal = scroll");
            Assert.IsFalse(DragSession.IsCatalogDragStart(new Vector2(-40f, -30f), 0.05f, Tuning), "down = scroll");
            Assert.IsFalse(DragSession.IsCatalogDragStart(new Vector2(40f, 30f), 0.05f, Tuning), "flatter than 45° = scroll");
            Assert.IsTrue(DragSession.IsCatalogDragStart(new Vector2(30f, 30f), 0.05f, Tuning), "45° up = drag");
            Assert.IsTrue(DragSession.IsCatalogDragStart(new Vector2(-5f, 40f), 0.05f, Tuning), "straight up = drag");
            Assert.IsTrue(DragSession.IsCatalogDragStart(new Vector2(40f, 0f), 0.3f, Tuning), "after holding, any direction");
            Assert.IsFalse(DragSession.IsCatalogDragStart(Vector2.zero, 0.05f, Tuning));
        }

        [Test]
        public void MoveInstance_LongPressWithoutMoving_StartsDragging()
        {
            Assert.IsTrue(session.BeginMoveInstance(3, GridRotation.Deg0, Start, isSelected: false));
            Assert.AreEqual(DragState.Pending, session.State);
            Assert.IsTrue(session.OwnsPointer, "a press on an object waits before the camera may take it");

            Assert.AreEqual(DragState.Pending, session.Tick(Start + new Vector2(5f, 0f), 0.1f, ScreenHeight));
            Assert.AreEqual(DragState.Pending, session.Tick(Start, 0.1f, ScreenHeight));
            Assert.AreEqual(DragState.Dragging, session.Tick(Start, 0.1f, ScreenHeight));
            Assert.AreEqual(3, session.InstanceId);
        }

        [Test]
        public void MoveInstance_MovingOnUnselected_CancelsForTheCamera()
        {
            session.BeginMoveInstance(3, GridRotation.Deg0, Start, isSelected: false);
            Assert.AreEqual(DragState.Cancelled, session.Tick(Start + new Vector2(0f, 25f), 0.05f, ScreenHeight));
            Assert.IsFalse(session.OwnsPointer);
            Assert.IsFalse(session.IsActive);
        }

        [Test]
        public void MoveInstance_MovingOnSelected_StartsDraggingAtOnce()
        {
            session.BeginMoveInstance(3, GridRotation.Deg0, Start, isSelected: true);
            Assert.AreEqual(DragState.Dragging, session.Tick(Start + new Vector2(25f, 0f), 0.02f, ScreenHeight));
        }

        [Test]
        public void MoveInstance_MovingOnSelected_WithoutInstantDrag_Cancels()
        {
            session.Tuning = new DragTuning(0.25f, 0.02f, 1f, 0.3f, 0.07f, false);
            session.BeginMoveInstance(3, GridRotation.Deg0, Start, isSelected: true);
            Assert.AreEqual(DragState.Cancelled, session.Tick(Start + new Vector2(25f, 0f), 0.02f, ScreenHeight));
        }

        [Test]
        public void ReleaseWhilePending_IsATap()
        {
            session.BeginMoveInstance(3, GridRotation.Deg0, Start, isSelected: false);
            session.Tick(Start, 0.1f, ScreenHeight);
            Assert.AreEqual(DragOutcome.None, session.Release(DropTarget.World));
            Assert.AreEqual(DragState.Cancelled, session.State);
        }

        [Test]
        public void Release_OverWorld_PlacesOrMoves()
        {
            session.BeginFromCatalog(Cube, GridRotation.Deg0, Start);
            Assert.AreEqual(DragOutcome.Place, session.Release(DropTarget.World));
            Assert.AreEqual(DragState.Dropped, session.State);

            StartMoveDrag();
            Assert.AreEqual(DragOutcome.Move, session.Release(DropTarget.World));
            Assert.AreEqual(DragState.Dropped, session.State);
        }

        [Test]
        public void Release_OverPanel_Cancels()
        {
            session.BeginFromCatalog(Cube, GridRotation.Deg0, Start);
            Assert.AreEqual(DragOutcome.Cancel, session.Release(DropTarget.Panel));
            Assert.AreEqual(DragState.Cancelled, session.State);

            StartMoveDrag();
            Assert.AreEqual(DragOutcome.Cancel, session.Release(DropTarget.Panel));
        }

        [Test]
        public void Release_OverTrash_DeletesPlacedObjects_CancelsCatalogItems()
        {
            StartMoveDrag();
            Assert.AreEqual(DragOutcome.Delete, session.Release(DropTarget.Trash));
            Assert.AreEqual(DragState.Dropped, session.State);

            session.BeginFromCatalog(Cube, GridRotation.Deg0, Start);
            Assert.AreEqual(DragOutcome.Cancel, session.Release(DropTarget.Trash));
        }

        [Test]
        public void SecondBegin_WhileActive_IsIgnored()
        {
            session.BeginFromCatalog(Cube, GridRotation.Deg0, Start);
            Assert.IsFalse(session.BeginMoveInstance(9, GridRotation.Deg0, Start, true));
            Assert.IsFalse(session.BeginFromCatalog(new ObjectId("block_beam"), GridRotation.Deg0, Start));
            Assert.AreEqual(DragKind.FromCatalog, session.Kind);
            Assert.AreEqual(Cube, session.Item);

            session.Release(DropTarget.World);
            Assert.IsTrue(session.BeginMoveInstance(9, GridRotation.Deg0, Start, true), "a finished drag allows the next one");
        }

        [Test]
        public void Cancel_OnModeChange_StopsTheDrag()
        {
            StartMoveDrag();
            session.Cancel(); // what the controller does when the sandbox switches to Launch
            Assert.AreEqual(DragState.Cancelled, session.State);
            Assert.AreEqual(DragOutcome.None, session.Release(DropTarget.World), "nothing happens on the later release");

            session.Reset();
            Assert.AreEqual(DragState.Idle, session.State);
            Assert.AreEqual(DragKind.None, session.Kind);
        }

        [Test]
        public void RotateClockwise_OnlyWhileDragging()
        {
            session.BeginMoveInstance(3, GridRotation.Deg0, Start, isSelected: false);
            session.RotateClockwise();
            Assert.AreEqual(GridRotation.Deg0, session.Rotation, "not while pending");

            session.Tick(Start, 0.3f, ScreenHeight);
            session.RotateClockwise();
            Assert.AreEqual(GridRotation.Deg90, session.Rotation);

            session.Release(DropTarget.World);
            session.RotateClockwise();
            Assert.AreEqual(GridRotation.Deg90, session.Rotation, "not after the drop");
        }

        [Test]
        public void OwnsPointer_FollowsTheState()
        {
            Assert.IsFalse(session.OwnsPointer, "idle");
            session.BeginMoveInstance(3, GridRotation.Deg0, Start, isSelected: false);
            Assert.IsTrue(session.OwnsPointer, "pending on an object");
            session.Tick(Start, 0.3f, ScreenHeight);
            Assert.IsTrue(session.OwnsPointer, "dragging");
            session.Release(DropTarget.World);
            Assert.IsFalse(session.OwnsPointer, "dropped");
        }

        private void StartMoveDrag()
        {
            session.BeginMoveInstance(3, GridRotation.Deg0, Start, isSelected: false);
            session.Tick(Start, Tuning.LongPressSeconds, ScreenHeight);
            Assert.AreEqual(DragState.Dragging, session.State);
        }
    }
}
