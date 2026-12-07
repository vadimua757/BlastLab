using System;
using System.Collections;
using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UI;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>
    /// Drag and drop building in the real Sandbox scene with simulated mouse and touch input (InputTestFixture) and an
    /// EventSystem like the one the MainMenu scene provides. Screen points are computed from the camera and the UI, so
    /// the tests do not depend on the screen size. A few checks drive <see cref="PlacementController.Process"/> directly
    /// with made-up samples (exact drop points, allocation check).
    /// The scene is unloaded at the end of each test, before the fixture restores the input system.
    /// </summary>
    public class SandboxDragPlayModeTests : InputTestFixture
    {
        private const float LongPress = 0.4f; // > PlacementSettings.longPressSeconds (0.25)
        private static readonly ObjectId Cube = new ObjectId("block_cube");

        private Mouse mouse;
        private Touchscreen touchscreen;
        private GameObject eventSystemObject;
        private SandboxBuilder builder;
        private SandboxView view;
        private PlacementController placement;
        private CameraRigController cameraRig;
        private Camera worldCamera;
        private BuildPanelView panel;
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>();

        // NUnit runs [TearDown] before [UnityTearDown]. A test that fails half way still has the scene loaded then, so
        // the fixture's input restore is put off until the scene is gone (UnloadThenRestoreInput).
        public override void TearDown()
        {
            if (!SceneManager.GetSceneByName("Sandbox").isLoaded) base.TearDown();
        }

        [UnityTearDown]
        public IEnumerator UnloadThenRestoreInput()
        {
            try
            {
                yield return Unload();
            }
            finally
            {
                base.TearDown(); // no-op when it already ran
            }
        }

        // ------------------------------------------------------------ Catalog

        [UnityTest, Timeout(60000)]
        public IEnumerator CatalogDrag_ToField_PlacesOneObject_UndoRemovesIt()
        {
            yield return LoadSandbox();
            var button = CatalogButtonFor(Cube);
            var from = ScreenCenterOf((RectTransform)button.transform);
            var field = FieldPoint();
            var starts = 0;
            placement.DragStarted += () => starts++;

            yield return MouseDrag(from, from + new Vector2(0f, Screen.height * 0.08f), field, 0f);

            Assert.AreEqual(1, starts, "pulling the item up starts one drag");
            Assert.AreEqual(1, builder.Layout.Count, "dropping on the field places the item");
            Assert.AreEqual(Cube, builder.Layout.Objects[0].ObjectId);
            Assert.IsFalse(placement.ActiveItem.HasValue, "the drag does not choose the item for tap placement");
            Assert.IsFalse(placement.IsGestureOwnedByEdit, "the gesture is released after all buttons are up");

            Assert.IsTrue(builder.Undo(), "one undo step");
            Assert.AreEqual(0, builder.Layout.Count);
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator CatalogDrag_ReleasedOverPanel_AddsNothing()
        {
            yield return LoadSandbox();
            var button = CatalogButtonFor(Cube);
            var from = ScreenCenterOf((RectTransform)button.transform);
            DragOutcome? outcome = null;
            var stateSeenByHandler = DragState.Idle;
            placement.DragEnded += o =>
            {
                outcome = o;
                stateSeenByHandler = placement.DragState;
            };

            yield return MouseDrag(from, from + new Vector2(0f, Screen.height * 0.08f), from, 0f);

            Assert.AreEqual(DragOutcome.Cancel, outcome);
            Assert.AreEqual(DragState.Cancelled, stateSeenByHandler, "DragEnded handlers see how the drag finished");
            Assert.AreEqual(DragState.Idle, placement.DragState, "then the session is idle again");
            Assert.AreEqual(0, builder.Layout.Count);
            Assert.IsFalse(builder.CanUndo);
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator CatalogHorizontalSwipe_ScrollsInsteadOfDragging()
        {
            yield return LoadSandbox();
            var button = CatalogButtonFor(Cube);
            var from = ScreenCenterOf((RectTransform)button.transform);
            var starts = 0;
            placement.DragStarted += () => starts++;
            DisableCatalogHold();

            var side = new Vector2(Screen.width * 0.12f, 0f);
            yield return MouseDrag(from, from + side * 0.5f, from + side, 0f);

            Assert.AreEqual(0, starts, "a sideways swipe on the catalog never takes an item out");
            Assert.AreEqual(0, builder.Layout.Count);
            Assert.IsFalse(placement.ActiveItem.HasValue, "a swipe is not a tap on the button");
            yield return Unload();
        }

        // ------------------------------------------------------------ Placed objects

        [UnityTest, Timeout(60000)]
        public IEnumerator LongPressBlock_DragsItToANewSpot_CameraStays_OneUndoRestores()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            var start = BlockScreenPoint(id);
            var target = GroundScreenPoint(BlockBounds(id).center + new Vector3(3f, 0f, 0f));
            var yaw = cameraRig.Orbit.Yaw;
            var pitch = cameraRig.Orbit.Pitch;

            yield return MouseDrag(start, start, target, LongPress);

            builder.Layout.TryGet(id, out var moved);
            Assert.AreNotEqual(GridVector.Zero, moved.Position, "the block moved");
            Assert.AreEqual(yaw, cameraRig.Orbit.Yaw, 1e-4f, "dragging a block does not turn the camera");
            Assert.AreEqual(pitch, cameraRig.Orbit.Pitch, 1e-4f);
            Assert.AreEqual(id, placement.SelectedInstance, "the dragged block is selected");

            Assert.IsTrue(builder.Undo());
            builder.Layout.TryGet(id, out var restored);
            Assert.AreEqual(GridVector.Zero, restored.Position, "one undo puts it back");
            Assert.IsTrue(builder.Undo(), "the placement");
            Assert.IsFalse(builder.CanUndo, "the whole drag was one record");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator DragBlockToTrash_DeletesIt_UndoRestores()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            var start = BlockScreenPoint(id);
            var trash = (TrashZoneView)panel.TrashZone;
            Assert.IsNotNull(trash, "the build panel has a trash zone");
            Assert.IsFalse(trash.IsVisible, "hidden until a drag starts");
            var trashSeen = false;
            placement.DragStarted += () => trashSeen = trash.IsVisible;

            yield return MouseDrag(start, start, () => ScreenCenterOf((RectTransform)trash.transform), LongPress);

            Assert.IsTrue(trashSeen, "the trash zone shows while dragging a placed object");
            Assert.IsFalse(trash.IsVisible, "and hides after the drop");
            Assert.IsFalse(builder.Layout.TryGet(id, out _), "dropping on the trash deletes the block");

            Assert.IsTrue(builder.Undo());
            Assert.IsTrue(builder.Layout.TryGet(id, out var back));
            Assert.AreEqual(GridVector.Zero, back.Position);
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator DropOnTakenSpot_LeavesLayoutUnchanged_AndExplains()
        {
            yield return LoadSandbox();
            var a = PlaceCube(GridVector.Zero);
            var b = PlaceCube(BesideAsSeenFromCamera(a));
            var start = PivotScreenPoint(a); // held at its pivot, the block's drop point is the finger itself
            var target = GroundScreenPoint(GroundBesideFacingCamera(b));
            var failures = new List<PlacementResult>();
            placement.ActionFailed += failures.Add;

            // Exact points through the test seam: the same code path as Update, without frame timing.
            placement.Process(PointerSample.Press(start));
            placement.Process(PointerSample.Hold(start, LongPress));
            Assert.AreEqual(DragState.Dragging, placement.DragState);
            placement.Process(PointerSample.Hold(target));
            Assert.IsTrue(placement.IsPreviewVisible);
            Assert.IsFalse(placement.IsPreviewValid, "the preview is red over a taken spot");
            placement.Process(PointerSample.Release(target));
            Assert.AreEqual(DragState.Idle, placement.DragState, "back to idle after the drop");

            builder.Layout.TryGet(a, out var after);
            Assert.AreEqual(GridVector.Zero, after.Position, "the block stays where it was");
            Assert.AreEqual(2, builder.Layout.Count);
            CollectionAssert.AreEqual(new[] { PlacementResult.Overlaps }, failures, "the hint explains why");
            Assert.IsTrue(builder.Undo());
            Assert.IsTrue(builder.Undo());
            Assert.IsFalse(builder.CanUndo, "the refused drop is not recorded");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TapFallback_TapSelects_TapOnGroundMoves()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            var block = BlockScreenPoint(id);
            var ground = GroundScreenPoint(BlockBounds(id).center + new Vector3(-3f, 0f, 0f));

            yield return MouseClick(block);
            Assert.AreEqual(id, placement.SelectedInstance, "a quick tap still selects");
            yield return MouseClick(ground);

            builder.Layout.TryGet(id, out var moved);
            Assert.AreNotEqual(GridVector.Zero, moved.Position, "a tap on the ground moves the selected block");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator DuplicateButton_CopiesSelectedBlock_AndSelectsTheCopy()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            var duplicate = GetButton("duplicateButton");
            yield return null;
            Assert.IsTrue(duplicate.gameObject.activeInHierarchy, "shown in Build");
            Assert.IsFalse(duplicate.interactable, "nothing selected yet");

            yield return MouseClick(BlockScreenPoint(id));
            Assert.AreEqual(id, placement.SelectedInstance);
            Assert.IsTrue(duplicate.interactable);
            yield return MouseClick(ScreenCenterOf((RectTransform)duplicate.transform));

            Assert.AreEqual(2, builder.Layout.Count, "one copy");
            Assert.AreNotEqual(id, placement.SelectedInstance, "the copy is selected");
            Assert.IsTrue(builder.Layout.TryGet(placement.SelectedInstance, out var copy));
            Assert.AreEqual(Cube, copy.ObjectId);
            Assert.IsTrue(builder.Undo());
            Assert.AreEqual(1, builder.Layout.Count, "one undo step");
            yield return Unload();
        }

        // ------------------------------------------------------------ Camera and touch

        [UnityTest, Timeout(60000)]
        public IEnumerator Touch_OneFingerOnGround_TurnsCamera_AndChangesNothing()
        {
            yield return LoadSandbox(withMouse: false, withTouch: true);
            PlaceCube(new GridVector(30, 0, 30)); // far from the finger
            var from = FieldPoint();
            var yaw = cameraRig.Orbit.Yaw;

            yield return TouchDrag(1, from, from + new Vector2(Screen.width * 0.15f, 0f), 0f, null);

            Assert.AreNotEqual(yaw, cameraRig.Orbit.Yaw, "one finger on the ground turns the camera");
            Assert.AreEqual(1, builder.Layout.Count);
            builder.Layout.TryGet(builder.Layout.Objects[0].InstanceId, out var block);
            Assert.AreEqual(new GridVector(30, 0, 30), block.Position, "objects are not touched");
            Assert.AreEqual(DragState.Idle, placement.DragState, "no drag was started");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Touch_SecondFingerDuringDrag_TurnsTheObject_NotTheCamera()
        {
            yield return LoadSandbox(withMouse: false, withTouch: true);
            var id = PlaceCube(GridVector.Zero);
            var start = BlockScreenPoint(id);
            var target = GroundScreenPoint(BlockBounds(id).center + new Vector3(3f, 0f, 0f));
            var secondFinger = FieldPoint() + new Vector2(-Screen.width * 0.15f, -Screen.height * 0.1f);
            Assert.IsFalse(IsOverUi(secondFinger), "precondition: the second finger lands on the field");
            var yaw = cameraRig.Orbit.Yaw;
            var distance = cameraRig.Orbit.Distance;
            var rotationDuringDrag = GridRotation.Deg0;

            yield return TouchDrag(1, start, target, LongPress, () => SecondFingerTap(secondFinger, () => rotationDuringDrag = placement.DragRotation));

            Assert.AreEqual(GridRotation.Deg90, rotationDuringDrag, "a second finger tap turns the dragged object");
            builder.Layout.TryGet(id, out var moved);
            Assert.AreEqual(GridRotation.Deg90, moved.Rotation, "the drop keeps the turn");
            Assert.AreEqual(yaw, cameraRig.Orbit.Yaw, 1e-4f, "the camera does not turn");
            Assert.AreEqual(distance, cameraRig.Orbit.Distance, 1e-4f, "nor zoom");
            yield return Unload();
        }

        // ------------------------------------------------------------ Allocations

        [UnityTest, Timeout(60000)]
        public IEnumerator DragFrames_DoNotAllocate_AfterTheFirst()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            PlaceCube(BesideAsSeenFromCamera(id));
            var start = BlockScreenPoint(id);
            var a = GroundScreenPoint(BlockBounds(id).center + new Vector3(3f, 0f, 2f));
            var b = GroundScreenPoint(GroundBesideFacingCamera(builder.Layout.Objects[1].InstanceId)); // red preview
            var trash = ScreenCenterOf((RectTransform)((TrashZoneView)panel.TrashZone).transform);

            const int frames = 30;
            var samples = new PointerSample[frames];
            for (var i = 0; i < frames; i++)
            {
                var t = (i % 10) / 9f;
                var point = i < 10 ? Vector2.Lerp(a, b, t) : i < 20 ? Vector2.Lerp(b, a, t) : Vector2.Lerp(a, b, t);
                samples[i] = PointerSample.Hold(point);
            }
            samples[25] = PointerSample.Hold(trash); // over the trash zone and back
            samples[26] = PointerSample.HoldWithSecondaryTap(b, b); // turn while dragging

            placement.Process(PointerSample.Press(start));
            placement.Process(PointerSample.Hold(start, LongPress));
            Assert.AreEqual(DragState.Dragging, placement.DragState);
            // Warm-up: the first frames create the preview copy and touch every path once.
            for (var i = 0; i < frames; i++) placement.Process(samples[i]);
            placement.Process(PointerSample.HoldWithSecondaryTap(b, b));
            placement.Process(PointerSample.HoldWithSecondaryTap(b, b));
            placement.Process(PointerSample.HoldWithSecondaryTap(b, b));

            Assert.That(() =>
            {
                for (var i = 0; i < frames; i++) placement.Process(samples[i]);
            }, Is.Not.AllocatingGCMemory(), "drag frames allocate nothing");

            Assert.AreEqual(DragState.Dragging, placement.DragState);
            placement.Process(PointerSample.Release(a));
            yield return Unload();
        }

        // ------------------------------------------------------------ QA additions: catalog drag, hints, mode switch

        [UnityTest, Timeout(60000)]
        public IEnumerator CatalogDrag_OnTakenSpot_PlacesNothing_AndShowsTheHint()
        {
            yield return LoadSandbox();
            var a = PlaceCube(GridVector.Zero);
            var target = GroundScreenPoint(GroundBesideFacingCamera(a));
            var from = ScreenCenterOf((RectTransform)CatalogButtonFor(Cube).transform);
            var failures = new List<PlacementResult>();
            placement.ActionFailed += failures.Add;

            Assert.IsTrue(placement.TryBeginCatalogDrag(Cube, new Vector2(0f, 60f), 0f, from), "pulling up takes the item out");
            placement.Process(PointerSample.Hold(target));
            Assert.IsTrue(placement.IsPreviewVisible);
            Assert.IsFalse(placement.IsPreviewValid, "red over a taken spot");
            placement.Process(PointerSample.Release(target));

            Assert.AreEqual(1, builder.Layout.Count, "nothing was added");
            CollectionAssert.AreEqual(new[] { PlacementResult.Overlaps }, failures);
            var hint = HintText();
            Assert.IsTrue(hint.gameObject.activeInHierarchy, "the hint is on screen");
            Assert.AreEqual("That spot is taken", hint.text);
            Assert.IsTrue(builder.Undo());
            Assert.IsFalse(builder.CanUndo, "the refused drop is not recorded");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator CatalogDrag_HorizontalSwipe_ScrollsTheCatalogContent()
        {
            yield return LoadSandbox();
            var button = CatalogButtonFor(Cube);
            var scroll = button.GetComponentInParent<ScrollRect>();
            Assert.IsNotNull(scroll, "the catalog is a scroll view");
            Canvas.ForceUpdateCanvases();
            Assert.Greater(scroll.content.rect.width, ((RectTransform)scroll.transform).rect.width, "precondition: the catalog is wider than its viewport");
            var before = scroll.content.anchoredPosition.x;
            var from = ScreenCenterOf((RectTransform)button.transform);
            var starts = 0;
            placement.DragStarted += () => starts++;
            DisableCatalogHold();

            // Leftwards: the content follows the finger away from its left stop (rightwards would only stretch the edge).
            var side = new Vector2(-Screen.width * 0.12f, 0f);
            yield return MouseDrag(from, from + side * 0.5f, from + side, 0f);

            Assert.AreEqual(0, starts, "no drag started");
            Assert.Less(scroll.content.anchoredPosition.x, before - 1f, "the catalog scrolled with the finger");
            Assert.AreEqual(0, builder.Layout.Count);
            Assert.IsFalse(placement.ActiveItem.HasValue, "a swipe does not choose the item");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator CatalogTap_ThenTapOnGround_PlacesWithTheTapScheme()
        {
            yield return LoadSandbox();
            var button = CatalogButtonFor(Cube);
            yield return MouseClick(ScreenCenterOf((RectTransform)button.transform));
            Assert.AreEqual(Cube, placement.ActiveItem, "a tap on the button still chooses the item");
            Assert.AreEqual(DragState.Idle, placement.DragState);

            yield return MouseClick(FieldPoint());

            Assert.AreEqual(1, builder.Layout.Count, "a tap on the ground places the chosen item");
            Assert.AreEqual(Cube, builder.Layout.Objects[0].ObjectId);
            Assert.IsTrue(builder.Undo());
            Assert.AreEqual(0, builder.Layout.Count);
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator HiddenTrashZone_DoesNotBlockTaps()
        {
            yield return LoadSandbox();
            var trash = (TrashZoneView)panel.TrashZone;
            Assert.IsFalse(trash.IsVisible);
            var point = ScreenCenterOf((RectTransform)trash.transform);
            Assert.IsFalse(IsOverUi(point), "a hidden trash zone is not hit by UI raycasts");
            Assert.IsFalse(trash.Contains(point), "and does not claim the point");
            Assert.IsTrue(Physics.Raycast(worldCamera.ScreenPointToRay(point), 500f), "precondition: the world is visible there");
            placement.SelectItem(Cube);

            yield return MouseClick(point);

            Assert.AreEqual(1, builder.Layout.Count, "a tap where the trash zone would be goes to the field");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator SwitchToLaunch_DuringDrag_CancelsIt_AndHidesGhostAndTrash()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            var start = BlockScreenPoint(id);
            var target = GroundScreenPoint(BlockBounds(id).center + new Vector3(3f, 0f, 0f));
            var trash = (TrashZoneView)panel.TrashZone;
            var duplicate = GetButton("duplicateButton");
            DragOutcome? outcome = null;
            placement.DragEnded += o => outcome = o;

            placement.Process(PointerSample.Press(start));
            placement.Process(PointerSample.Hold(start, LongPress));
            placement.Process(PointerSample.Hold(target));
            Assert.AreEqual(DragState.Dragging, placement.DragState);
            Assert.IsTrue(placement.IsPreviewVisible);
            Assert.IsTrue(trash.IsVisible);

            builder.SetMode(SandboxMode.Launch);

            Assert.AreEqual(DragState.Idle, placement.DragState, "the drag is over");
            Assert.AreEqual(DragOutcome.Cancel, outcome);
            Assert.IsFalse(placement.IsPreviewVisible, "ghost hidden");
            Assert.IsFalse(trash.IsVisible, "trash hidden");
            Assert.IsFalse(duplicate.gameObject.activeInHierarchy, "Duplicate is a Build tool");

            placement.Process(PointerSample.Release(target));
            builder.Layout.TryGet(id, out var unchanged);
            Assert.AreEqual(GridVector.Zero, unchanged.Position, "the late release changed nothing");
            Assert.AreEqual(1, builder.Layout.Count);

            builder.SetMode(SandboxMode.Build);
            placement.Process(PointerSample.Idle(target));
            Assert.IsFalse(placement.IsGestureOwnedByEdit, "the camera gets the pointer back");
            builder.Layout.TryGet(id, out var after);
            Assert.AreEqual(GridVector.Zero, after.Position);
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator SwitchToLaunch_WhileHoldingABlock_LeavesNoSelectionOrMove()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            var start = BlockScreenPoint(id);

            placement.Process(PointerSample.Press(start));
            Assert.AreEqual(DragState.Pending, placement.DragState);
            builder.SetMode(SandboxMode.Launch);
            builder.SetMode(SandboxMode.Build);
            placement.Process(PointerSample.Hold(start, LongPress));
            placement.Process(PointerSample.Release(start));

            Assert.AreEqual(0, placement.SelectedInstance, "the interrupted press is not a tap");
            builder.Layout.TryGet(id, out var block);
            Assert.AreEqual(GridVector.Zero, block.Position);
            yield return Unload();
        }

        // ------------------------------------------------------------ QA additions: Undo/Redo, duplicate limits

        [UnityTest, Timeout(60000)]
        public IEnumerator MoveDrag_UndoRedo_IsExactlyOneStep()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            var start = BlockScreenPoint(id);
            var target = GroundScreenPoint(BlockBounds(id).center + new Vector3(3f, 0f, 0f));

            placement.Process(PointerSample.Press(start));
            placement.Process(PointerSample.Hold(start, LongPress));
            for (var i = 1; i <= 10; i++) placement.Process(PointerSample.Hold(Vector2.Lerp(start, target, i / 10f)));
            placement.Process(PointerSample.Release(target));
            builder.Layout.TryGet(id, out var moved);
            var movedTo = moved.Position;
            Assert.AreNotEqual(GridVector.Zero, movedTo);

            Assert.IsTrue(builder.Undo());
            builder.Layout.TryGet(id, out var undone);
            Assert.AreEqual(GridVector.Zero, undone.Position, "one undo reverts the whole drag");
            Assert.IsTrue(builder.CanRedo);
            Assert.IsTrue(builder.Redo());
            builder.Layout.TryGet(id, out var redone);
            Assert.AreEqual(movedTo, redone.Position, "one redo repeats it");
            Assert.IsFalse(builder.CanRedo);
            Assert.IsTrue(builder.Undo());
            Assert.IsTrue(builder.Undo(), "then the placement");
            Assert.IsFalse(builder.CanUndo, "the drag added exactly one record");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator DuplicateButton_AtTheChargeLimit_ChangesNothing_AndShowsTheHint()
        {
            yield return LoadSandbox();
            var limit = 20; // PlacementSettings.maxCharges in the shipped asset
            var orb = new ObjectId("charge_tnt_crate");
            for (var i = 0; i < limit - 1; i++)
            {
                var x = -32 + (i % 5) * 16;
                var z = -24 + (i / 5) * 16;
                Assert.AreEqual(PlacementResult.Ok, builder.Place(orb, new GridVector(x, 0, z), GridRotation.Deg0), $"charge {i}");
            }
            // The last one at the origin, where the camera looks, so a click can select it.
            Assert.AreEqual(PlacementResult.Ok, builder.Place(orb, GridVector.Zero, GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.TooManyCharges, builder.Place(orb, new GridVector(-36, 0, 36), GridRotation.Deg0),
                "precondition: 20 is the limit");
            var undoBefore = builder.CanUndo;
            var lastId = builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
            var failures = new List<PlacementResult>();
            placement.ActionFailed += failures.Add;

            // Select through the tap path (the same as a finger), then press the real Duplicate button.
            Physics.SyncTransforms();
            var point = BlockScreenPoint(lastId);
            yield return MouseClick(point);
            Assert.AreEqual(lastId, placement.SelectedInstance, "precondition: the charge is selected");
            var duplicate = GetButton("duplicateButton");
            Assert.IsTrue(duplicate.interactable);
            yield return MouseClick(ScreenCenterOf((RectTransform)duplicate.transform));

            Assert.AreEqual(limit, builder.Layout.Count, "no copy past the limit");
            CollectionAssert.AreEqual(new[] { PlacementResult.TooManyCharges }, failures);
            Assert.AreEqual("Blast Orb limit reached", HintText().text);
            Assert.AreEqual(lastId, placement.SelectedInstance, "the selection stays on the original");
            Assert.IsTrue(undoBefore);
            yield return Unload();
        }

        // ------------------------------------------------------------ QA additions: camera gestures outside a drag

        [UnityTest, Timeout(60000)]
        public IEnumerator Touch_TwoFingerPinch_ZoomsTheCamera_AndChangesNothing()
        {
            yield return LoadSandbox(withMouse: false, withTouch: true);
            PlaceCube(new GridVector(30, 0, 30));
            var centre = FieldPoint();
            var gap = Screen.width * 0.06f;
            var a = centre + new Vector2(-gap, 0f);
            var b = centre + new Vector2(gap, 0f);
            var far = Screen.width * 0.16f;
            Assert.IsFalse(IsOverUi(centre + new Vector2(far, 0f)) || IsOverUi(centre + new Vector2(-far, 0f)), "precondition: the fingers stay on the field");
            var distance = cameraRig.Orbit.Distance;

            BeginTouch(1, a, queueEventOnly: true);
            yield return null;
            BeginTouch(2, b, queueEventOnly: true);
            yield return null;
            for (var i = 1; i <= 6; i++)
            {
                var k = i / 6f;
                MoveTouch(1, Vector2.Lerp(a, centre + new Vector2(-far, 0f), k), queueEventOnly: true);
                MoveTouch(2, Vector2.Lerp(b, centre + new Vector2(far, 0f), k), queueEventOnly: true);
                yield return null;
            }
            EndTouch(1, centre + new Vector2(-far, 0f), queueEventOnly: true);
            EndTouch(2, centre + new Vector2(far, 0f), queueEventOnly: true);
            yield return null;
            yield return null;

            Assert.AreNotEqual(distance, cameraRig.Orbit.Distance, "pinch zooms outside a drag");
            Assert.AreEqual(1, builder.Layout.Count);
            Assert.AreEqual(DragState.Idle, placement.DragState);
            Assert.IsFalse(placement.IsGestureOwnedByEdit);
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Touch_TwoFingerPan_MovesTheCameraTarget()
        {
            yield return LoadSandbox(withMouse: false, withTouch: true);
            var centre = FieldPoint();
            var gap = Screen.width * 0.06f;
            var a = centre + new Vector2(-gap, 0f);
            var b = centre + new Vector2(gap, 0f);
            var shift = new Vector2(0f, Screen.height * 0.12f);
            var x = cameraRig.Orbit.TargetX;
            var z = cameraRig.Orbit.TargetZ;
            var distance = cameraRig.Orbit.Distance;

            BeginTouch(1, a, queueEventOnly: true);
            yield return null;
            BeginTouch(2, b, queueEventOnly: true);
            yield return null;
            for (var i = 1; i <= 6; i++)
            {
                MoveTouch(1, a + shift * (i / 6f), queueEventOnly: true);
                MoveTouch(2, b + shift * (i / 6f), queueEventOnly: true);
                yield return null;
            }
            EndTouch(1, a + shift, queueEventOnly: true);
            EndTouch(2, b + shift, queueEventOnly: true);
            yield return null;
            yield return null;

            Assert.Greater(Mathf.Abs(cameraRig.Orbit.TargetX - x) + Mathf.Abs(cameraRig.Orbit.TargetZ - z), 0.01f, "two fingers pan");
            Assert.AreEqual(distance, cameraRig.Orbit.Distance, 0.05f, "moving together is not a zoom");
            Assert.AreEqual(0, builder.Layout.Count);
            yield return Unload();
        }

        // ------------------------------------------------------------ QA additions: allocations on the catalog path

        [UnityTest, Timeout(60000)]
        public IEnumerator CatalogDragFrames_DoNotAllocate_AfterTheFirst()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            var a = GroundScreenPoint(BlockBounds(id).center + new Vector3(3f, 0f, 2f));
            var b = GroundScreenPoint(GroundBesideFacingCamera(id)); // red preview
            var from = ScreenCenterOf((RectTransform)CatalogButtonFor(Cube).transform);

            Assert.IsTrue(placement.TryBeginCatalogDrag(Cube, new Vector2(0f, 60f), 0f, from));
            const int frames = 30;
            var samples = new PointerSample[frames];
            for (var i = 0; i < frames; i++)
                samples[i] = PointerSample.Hold(Vector2.Lerp(a, b, (i % 10) / 9f));
            samples[12] = PointerSample.Hold(from); // over the panel and back
            for (var i = 0; i < frames; i++) placement.Process(samples[i]);
            placement.Process(PointerSample.HoldWithSecondaryTap(a, a));

            Assert.That(() =>
            {
                for (var i = 0; i < frames; i++) placement.Process(samples[i]);
            }, Is.Not.AllocatingGCMemory(), "catalog drag frames allocate nothing");

            placement.Process(PointerSample.Release(from)); // cancelled over the panel
            Assert.AreEqual(1, builder.Layout.Count);
            yield return Unload();
        }

        // ------------------------------------------------------------ Touch: grab offset of a held block

        [UnityTest, Timeout(60000)]
        public IEnumerator Touch_LongPressBlock_ReleasedInPlace_ChangesNothing()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            var start = BlockScreenPoint(id); // the middle of the block, above its pivot
            var failures = new List<PlacementResult>();
            placement.ActionFailed += failures.Add;
            DragOutcome? outcome = null;
            placement.DragEnded += o => outcome = o;

            placement.Process(PointerSample.TouchPress(start));
            placement.Process(PointerSample.TouchHold(start, deltaTime: LongPress));
            Assert.AreEqual(DragState.Dragging, placement.DragState);
            placement.Process(PointerSample.TouchHold(start));
            Assert.IsTrue(placement.IsPreviewVisible);
            Assert.IsTrue(placement.IsPreviewValid, "the preview stays on the block's own spot (no jump on pickup)");
            placement.Process(PointerSample.TouchRelease(start));

            Assert.AreEqual(DragOutcome.Cancel, outcome, "a drop where it was picked up is no move");
            builder.Layout.TryGet(id, out var after);
            Assert.AreEqual(GridVector.Zero, after.Position, "released without moving: the block stays");
            CollectionAssert.IsEmpty(failures, "no 'spot taken' hint");
            Assert.IsTrue(builder.Undo(), "the placement");
            Assert.IsFalse(builder.CanUndo, "the drop in place added no record");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Touch_LongPressBlock_Moved_FollowsTheFingerDelta()
        {
            yield return LoadSandbox();
            var id = PlaceCube(GridVector.Zero);
            var start = BlockScreenPoint(id);
            Assert.IsTrue(view.TryGetView(id, out var blockView));
            var pivot = blockView.transform.position;
            var shift = new Vector3(3f, 0f, 0f);
            // The finger moves by the on-screen distance between the pivot and the pivot 3 m to the side.
            var delta = (Vector2)worldCamera.WorldToScreenPoint(pivot + shift) - (Vector2)worldCamera.WorldToScreenPoint(pivot);
            var target = start + delta;
            Assert.IsFalse(IsOverUi(target), "precondition: the target is not covered by UI");

            placement.Process(PointerSample.TouchPress(start));
            placement.Process(PointerSample.TouchHold(start, deltaTime: LongPress));
            for (var i = 1; i <= 6; i++) placement.Process(PointerSample.TouchHold(Vector2.Lerp(start, target, i / 6f)));
            placement.Process(PointerSample.TouchRelease(target));

            builder.Layout.TryGet(id, out var moved);
            Assert.AreEqual(0, moved.Position.Y);
            Assert.AreEqual(0, moved.Position.Z, "moved only sideways");
            Assert.Greater(moved.Position.X, 0);
            Assert.AreEqual((pivot + shift).x, blockView.transform.position.x, 1e-3f, "the block moved by the finger's delta");
            Assert.AreEqual(pivot.z, blockView.transform.position.z, 1e-3f);
            Assert.IsTrue(builder.Undo());
            builder.Layout.TryGet(id, out var back);
            Assert.AreEqual(GridVector.Zero, back.Position, "one undo step");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Touch_LongPressBlockHiddenBehindAnother_ReleasedInPlace_ChangesNothing()
        {
            yield return LoadSandbox();
            PlaceBlockBehindBlock(out var back, out var front);
            var start = TopScreenPoint(back);
            var failures = new List<PlacementResult>();
            placement.ActionFailed += failures.Add;
            DragOutcome? outcome = null;
            placement.DragEnded += o => outcome = o;

            placement.Process(PointerSample.TouchPress(start));
            placement.Process(PointerSample.TouchHold(start, deltaTime: LongPress));
            Assert.AreEqual(DragState.Dragging, placement.DragState);
            placement.Process(PointerSample.TouchHold(start));
            Assert.IsTrue(placement.IsPreviewVisible);
            Assert.IsTrue(placement.IsPreviewValid, "the preview stays on the block's own spot, not on the front block");
            placement.Process(PointerSample.TouchRelease(start));

            Assert.AreEqual(DragOutcome.Cancel, outcome);
            builder.Layout.TryGet(back, out var b);
            Assert.AreEqual(GridVector.Zero, b.Position, "the hidden block stays");
            Assert.AreEqual(2, builder.Layout.Count);
            CollectionAssert.IsEmpty(failures, "no 'spot taken' hint");
            Assert.IsTrue(builder.Undo());
            Assert.IsTrue(builder.Undo(), "the two placements");
            Assert.IsFalse(builder.CanUndo, "the drop in place added no record");
            yield return Unload();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Touch_LongPressBlockHiddenBehindAnother_Moved_FollowsTheFinger()
        {
            yield return LoadSandbox();
            var toCamera = PlaceBlockBehindBlock(out var back, out _);
            var start = TopScreenPoint(back);
            Assert.IsTrue(view.TryGetView(back, out var blockView));
            var pivot = blockView.transform.position;
            // 3 m sideways as the camera sees it, along a grid axis.
            var shift = Mathf.Abs(toCamera.x) > Mathf.Abs(toCamera.z) ? new Vector3(0f, 0f, 3f) : new Vector3(3f, 0f, 0f);
            var delta = (Vector2)worldCamera.WorldToScreenPoint(pivot + shift) - (Vector2)worldCamera.WorldToScreenPoint(pivot);
            var target = start + delta;
            Assert.IsFalse(IsOverUi(target), "precondition: the target is not covered by UI");

            placement.Process(PointerSample.TouchPress(start));
            placement.Process(PointerSample.TouchHold(start, deltaTime: LongPress));
            for (var i = 1; i <= 6; i++) placement.Process(PointerSample.TouchHold(Vector2.Lerp(start, target, i / 6f)));
            placement.Process(PointerSample.TouchRelease(target));

            Assert.AreEqual((pivot + shift).x, blockView.transform.position.x, 1e-3f, "the block moved by the finger's delta");
            Assert.AreEqual((pivot + shift).z, blockView.transform.position.z, 1e-3f);
            Assert.AreEqual(pivot.y, blockView.transform.position.y, 1e-3f, "still on the ground");
            Assert.IsTrue(builder.Undo());
            builder.Layout.TryGet(back, out var restored);
            Assert.AreEqual(GridVector.Zero, restored.Position, "one undo step");
            yield return Unload();
        }

        // ------------------------------------------------------------ Helpers

        /// <summary>
        /// A cube at the origin and another right in front of it (towards the camera), so the front one hides the back
        /// one's pivot from the camera. Returns the horizontal direction to the camera.
        /// </summary>
        private Vector3 PlaceBlockBehindBlock(out int back, out int front)
        {
            back = PlaceCube(GridVector.Zero);
            var bounds = BlockBounds(back);
            Assert.IsTrue(builder.Catalog.TryGet(Cube, out var spec));
            var footprint = spec.GetFootprint(GridRotation.Deg0);
            var cellSize = bounds.size.x / footprint.X;
            var toCamera = worldCamera.transform.position - bounds.center;
            toCamera.y = 0f;
            toCamera.Normalize();
            var frontCenter = bounds.center + toCamera * bounds.size.x;
            var cell = new GridVector(
                Mathf.RoundToInt(frontCenter.x / cellSize - footprint.X * 0.5f), 0,
                Mathf.RoundToInt(frontCenter.z / cellSize - footprint.Z * 0.5f));
            front = PlaceCube(cell);

            Assert.IsTrue(view.TryGetView(back, out var backView));
            var pivotPoint = (Vector2)worldCamera.WorldToScreenPoint(backView.transform.position);
            Assert.IsTrue(Physics.Raycast(worldCamera.ScreenPointToRay(pivotPoint), out var hit, 500f));
            var hitView = hit.collider.GetComponentInParent<PlacedObjectView>();
            Assert.IsTrue(hitView != null && hitView.InstanceId == front,
                $"precondition: the front block (cell {cell}) hides the back block's pivot, the ray hit {hit.collider.name}");
            return toCamera;
        }

        // A point on the block's top face (visible over a block of the same height in front of it).
        private Vector2 TopScreenPoint(int instanceId)
        {
            var bounds = BlockBounds(instanceId);
            var point = (Vector2)worldCamera.WorldToScreenPoint(bounds.center + Vector3.up * (bounds.extents.y - 0.01f));
            Assert.IsFalse(IsOverUi(point), "precondition: the block is not covered by UI");
            Assert.IsTrue(Physics.Raycast(worldCamera.ScreenPointToRay(point), out var hit, 500f));
            var hitView = hit.collider.GetComponentInParent<PlacedObjectView>();
            Assert.IsTrue(hitView != null && hitView.InstanceId == instanceId, $"precondition: block {instanceId} is visible at {point}");
            return point;
        }

        // Catalog swipes must not depend on how long the frames took: no hold time is long enough to pull an item out.
        private void DisableCatalogHold()
        {
            var t = placement.DragTuning;
            placement.DragTuning = new DragTuning(t.LongPressSeconds, t.StartSlop, t.CatalogUpwardRatio, float.MaxValue,
                t.GhostFingerOffset, t.InstantDragWhenSelected);
        }

        // The block's bottom centre on screen (it is the block itself there, seen through its front face).
        private Vector2 PivotScreenPoint(int instanceId)
        {
            Assert.IsTrue(view.TryGetView(instanceId, out var placedView));
            var point = (Vector2)worldCamera.WorldToScreenPoint(placedView.transform.position);
            Assert.IsFalse(IsOverUi(point), "precondition: the block is not covered by UI");
            Assert.IsTrue(Physics.Raycast(worldCamera.ScreenPointToRay(point), out var hit, 500f));
            var hitView = hit.collider.GetComponentInParent<PlacedObjectView>();
            Assert.IsTrue(hitView != null && hitView.InstanceId == instanceId, $"precondition: block {instanceId} is hit at its pivot {point}");
            return point;
        }

        private Text HintText()
        {
            var info = typeof(BuildPanelView).GetField("hintText", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var text = (Text)info.GetValue(panel);
            Assert.IsNotNull(text, "hintText");
            return text;
        }

        private IEnumerator LoadSandbox(bool withMouse = true, bool withTouch = false)
        {
            if (withMouse) mouse = InputSystem.AddDevice<Mouse>();
            if (withTouch) touchscreen = InputSystem.AddDevice<Touchscreen>();
            eventSystemObject = new GameObject("TestEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            // Additive: Single would unload the Test Runner's own scene.
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            yield return null;
            yield return null; // layout groups settle

            // Test code only: runtime code never searches for objects.
            var bootstrapper = Object.FindAnyObjectByType<SandboxBootstrapper>();
            Assert.IsNotNull(bootstrapper, "SandboxBootstrapper not found.");
            builder = bootstrapper.Builder;
            view = Object.FindAnyObjectByType<SandboxView>();
            placement = Object.FindAnyObjectByType<PlacementController>();
            cameraRig = Object.FindAnyObjectByType<CameraRigController>();
            panel = Object.FindAnyObjectByType<BuildPanelView>();
            worldCamera = cameraRig.GetComponent<Camera>();
            Assert.IsNotNull(EventSystem.current, "test EventSystem is current");
        }

        private IEnumerator Unload()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
            if (eventSystemObject != null) Object.Destroy(eventSystemObject);
            eventSystemObject = null;
            yield return null;
        }

        private int PlaceCube(GridVector cell)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(Cube, cell, GridRotation.Deg0));
            Physics.SyncTransforms(); // the new collider is moved into place before the next physics step
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        private CatalogButtonView CatalogButtonFor(ObjectId id)
        {
            foreach (var button in Object.FindObjectsByType<CatalogButtonView>())
                if (button.Id == id)
                {
                    var center = ScreenCenterOf((RectTransform)button.transform);
                    Assert.IsTrue(IsOverUi(center), "precondition: the catalog button is on screen");
                    return button;
                }
            Assert.Fail($"No catalog button for {id}");
            return null;
        }

        private Button GetButton(string field)
        {
            var info = typeof(BuildPanelView).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var button = (Button)info.GetValue(panel);
            Assert.IsNotNull(button, field);
            return button;
        }

        private static Vector2 ScreenCenterOf(RectTransform rect) =>
            RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));

        private Vector2 FieldPoint()
        {
            var point = new Vector2(Screen.width * 0.45f, Screen.height * 0.55f);
            Assert.IsFalse(IsOverUi(point), "precondition: the field point is not covered by UI");
            Assert.IsTrue(Physics.Raycast(worldCamera.ScreenPointToRay(point), 500f), "precondition: the field point hits the ground");
            return point;
        }

        private Bounds BlockBounds(int instanceId)
        {
            Assert.IsTrue(view.TryGetView(instanceId, out var placedView));
            return placedView.GetComponentInChildren<Collider>().bounds;
        }

        private Vector2 BlockScreenPoint(int instanceId)
        {
            var point = (Vector2)worldCamera.WorldToScreenPoint(BlockBounds(instanceId).center);
            Assert.IsFalse(IsOverUi(point), "precondition: the block is not covered by UI");
            Assert.IsTrue(Physics.Raycast(worldCamera.ScreenPointToRay(point), out var hit, 500f));
            var hitView = hit.collider.GetComponentInParent<PlacedObjectView>();
            Assert.IsTrue(hitView != null && hitView.InstanceId == instanceId,
                $"precondition: block {instanceId} is visible at {point}, the ray hit {hit.collider.name} (view {(hitView != null ? hitView.InstanceId : 0)}) at {hit.point}");
            return point;
        }

        private Vector2 GroundScreenPoint(Vector3 world)
        {
            world.y = 0f;
            var point = (Vector2)worldCamera.WorldToScreenPoint(world);
            Assert.IsFalse(IsOverUi(point), "precondition: the target is not covered by UI");
            return point;
        }

        // A cell 4 m to the side of the block as the camera sees it, so neither block hides the other.
        private GridVector BesideAsSeenFromCamera(int instanceId)
        {
            var toCamera = worldCamera.transform.position - BlockBounds(instanceId).center;
            return Mathf.Abs(toCamera.x) > Mathf.Abs(toCamera.z) ? new GridVector(0, 0, 8) : new GridVector(8, 0, 0);
        }

        // A ground point just outside the block's face that looks at the camera: a centred drop there overlaps the block.
        private Vector3 GroundBesideFacingCamera(int instanceId)
        {
            var bounds = BlockBounds(instanceId);
            var toCamera = worldCamera.transform.position - bounds.center;
            var point = bounds.center;
            if (Mathf.Abs(toCamera.x) > Mathf.Abs(toCamera.z))
                point.x += Mathf.Sign(toCamera.x) * (bounds.extents.x + 0.05f);
            else
                point.z += Mathf.Sign(toCamera.z) * (bounds.extents.z + 0.05f);
            point.y = 0f;
            return point;
        }

        private bool IsOverUi(Vector2 point)
        {
            var eventSystem = EventSystem.current;
            if (eventSystem == null) return false;
            uiHits.Clear();
            eventSystem.RaycastAll(new PointerEventData(eventSystem) { position = point }, uiHits);
            return uiHits.Count > 0;
        }

        private IEnumerator MouseClick(Vector2 point)
        {
            Move(mouse.position, point, queueEventOnly: true);
            yield return null;
            Press(mouse.leftButton, queueEventOnly: true);
            yield return null;
            Release(mouse.leftButton, queueEventOnly: true);
            yield return null;
            yield return null;
        }

        private IEnumerator MouseDrag(Vector2 from, Vector2 via, Vector2 to, float holdSeconds) =>
            MouseDrag(from, via, () => to, holdSeconds);

        /// <summary>Press at <paramref name="from"/>, hold, move to <paramref name="via"/> and on to the target, release.</summary>
        private IEnumerator MouseDrag(Vector2 from, Vector2 via, Func<Vector2> to, float holdSeconds)
        {
            Move(mouse.position, from, queueEventOnly: true);
            yield return null;
            Press(mouse.leftButton, queueEventOnly: true);
            yield return null;
            yield return HoldFor(holdSeconds);

            var position = from;
            for (var i = 1; i <= 4; i++)
            {
                position = Vector2.Lerp(from, via, i / 4f);
                Move(mouse.position, position, queueEventOnly: true);
                yield return null;
            }
            var target = to();
            for (var i = 1; i <= 8; i++)
            {
                Move(mouse.position, Vector2.Lerp(via, target, i / 8f), queueEventOnly: true);
                yield return null;
            }
            yield return null;
            Release(mouse.leftButton, queueEventOnly: true);
            yield return null;
            yield return null;
        }

        private IEnumerator TouchDrag(int touchId, Vector2 from, Vector2 to, float holdSeconds, Func<IEnumerator> midway)
        {
            BeginTouch(touchId, from, queueEventOnly: true);
            yield return null;
            yield return HoldFor(holdSeconds);

            var previous = from;
            for (var i = 1; i <= 8; i++)
            {
                var position = Vector2.Lerp(from, to, i / 8f);
                MoveTouch(touchId, position, position - previous, queueEventOnly: true);
                previous = position;
                yield return null;
                if (i == 4 && midway != null) yield return midway();
            }
            EndTouch(touchId, to, queueEventOnly: true);
            yield return null;
            yield return null;
        }

        private IEnumerator SecondFingerTap(Vector2 point, Action whileDown)
        {
            BeginTouch(2, point, queueEventOnly: true);
            yield return null;
            whileDown();
            EndTouch(2, point, queueEventOnly: true);
            yield return null;
        }

        private static IEnumerator HoldFor(float seconds)
        {
            if (seconds <= 0f) yield break;
            var end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }
    }
}
