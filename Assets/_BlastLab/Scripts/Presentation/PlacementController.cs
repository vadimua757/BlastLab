using System;
using BlastLab.Application;
using BlastLab.Domain;
using UnityEngine;
using EnhancedTouch = UnityEngine.InputSystem.EnhancedTouch;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Turns the pointer into build actions.
    /// Drag & drop: an item pulled up out of the catalog follows the finger as a green/red preview and is placed where
    /// it is released; a placed object is picked up by holding it (or by simply dragging it when it is already
    /// selected) and moved where it is released, or deleted over the trash zone. Releasing over a panel cancels.
    /// A second finger (or the right mouse button, or the Rotate button) turns the dragged object.
    /// Taps (the fallback): with a catalog item chosen a tap places it; without one a tap on an object selects it and
    /// a tap on free ground moves the selected object there. A press that moves more than the slop is a camera drag.
    /// The rules of a drag live in <see cref="DragSession"/>; every drop is one builder command (one undo step).
    /// Runs before the camera so <see cref="IsGestureOwnedByEdit"/> is current in the same frame.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class PlacementController : MonoBehaviour, IEditGestureOwner
    {
        private const int IgnoreRaycastLayer = 2;
        private const int MaxRayHits = 16;

        [SerializeField] private Camera worldCamera;
        [SerializeField] private Material ghostValidMaterial;
        [SerializeField] private Material ghostInvalidMaterial;
        [SerializeField] private Material selectionMaterial;
        [SerializeField, Min(1f)] private float maxRayDistance = 200f;

        private readonly UiHitTester ui = new UiHitTester();
        private readonly PointerReader reader = new PointerReader();
        private readonly DragSession session = new DragSession(DragTuning.Default);
        private readonly RaycastHit[] rayHits = new RaycastHit[MaxRayHits];

        private SandboxBuilder builder;
        private SandboxView view;
        private ObjectCatalogConfig catalog;
        private ITrashZone trash;
        private float cellSize;

        private GhostPreview ghost;
        private Transform selectionMarker;

        private bool pressActive;
        private bool pressCancelled;
        private bool pressOverUi;
        private Vector2 pressStart;

        // Moving a placed object: screen offset from the finger to the object's pivot, taken when the drag starts,
        // so the object keeps its place under the finger and a drop without movement leaves it where it was.
        private Vector2 grabOffset;
        private bool movedSincePickup;

        // After a drag the rest of the gesture (other fingers still down) stays away from the camera.
        private bool holdUntilAllReleased;

        /// <summary>Raised when the chosen catalog item, placement rotation or selected object changes.</summary>
        public event Action SelectionChanged;

        /// <summary>Raised when a build action is refused, so the UI can explain why.</summary>
        public event Action<PlacementResult> ActionFailed;

        /// <summary>Raised when a drag picks an item or object up.</summary>
        public event Action DragStarted;

        /// <summary>Raised when a drag ends, with what was done.</summary>
        public event Action<DragOutcome> DragEnded;

        /// <summary>Catalog item to place, or null when selecting/moving objects.</summary>
        public ObjectId? ActiveItem { get; private set; }

        /// <summary>Rotation used for the next placement.</summary>
        public GridRotation PlacementRotation { get; private set; }

        /// <summary>Selected placed object, or 0 for none.</summary>
        public int SelectedInstance { get; private set; }

        /// <summary>
        /// Current drag stage: Idle when nothing is pressed or dragged, Pending while a press on a placed object waits,
        /// Dragging during a drag. Dropped/Cancelled are only seen by <see cref="DragEnded"/> handlers; right after
        /// them the session is back to Idle.
        /// </summary>
        public DragState DragState => session.State;

        public DragKind DragKind => session.Kind;

        /// <summary>Rotation of the dragged object.</summary>
        public GridRotation DragRotation => session.Rotation;

        /// <summary>Drag thresholds (from PlacementSettings). Can be changed between gestures.</summary>
        public DragTuning DragTuning
        {
            get => session.Tuning;
            set => session.Tuning = value;
        }

        /// <summary>The green/red preview is shown.</summary>
        public bool IsPreviewVisible => ghost != null && ghost.IsVisible;

        /// <summary>The shown preview fits (green).</summary>
        public bool IsPreviewValid => ghost != null && ghost.IsValid;

        /// <inheritdoc />
        public bool IsGestureOwnedByEdit => session.OwnsPointer || holdUntilAllReleased;

        public void Initialize(SandboxBuilder sandboxBuilder, SandboxView sandboxView, ObjectCatalogConfig catalogConfig, float gridCellSize) =>
            Initialize(sandboxBuilder, sandboxView, catalogConfig, gridCellSize, DragTuning.Default, null);

        public void Initialize(SandboxBuilder sandboxBuilder, SandboxView sandboxView, ObjectCatalogConfig catalogConfig, float gridCellSize,
            DragTuning drag, ITrashZone trashZone)
        {
            builder = sandboxBuilder;
            view = sandboxView;
            catalog = catalogConfig;
            cellSize = gridCellSize;
            session.Tuning = drag;
            trash = trashZone;
            trash?.SetVisible(false);

            builder.ObjectMoved += OnObjectMoved;
            builder.ObjectRemoved += OnObjectRemoved;
            builder.ModeChanged += OnModeChanged;

            ghost = new GhostPreview(transform, catalog, ghostValidMaterial, ghostInvalidMaterial, cellSize);
            selectionMarker = CreateSelectionMarker();
        }

        private void OnEnable() => EnhancedTouch.EnhancedTouchSupport.Enable();

        private void OnDisable() => EnhancedTouch.EnhancedTouchSupport.Disable();

        private void OnDestroy()
        {
            if (builder == null) return;
            builder.ObjectMoved -= OnObjectMoved;
            builder.ObjectRemoved -= OnObjectRemoved;
            builder.ModeChanged -= OnModeChanged;
        }

        /// <summary>Chooses a catalog item to place. Choosing the active item again (or null) returns to selecting.</summary>
        public void SelectItem(ObjectId? id)
        {
            ActiveItem = id.HasValue && ActiveItem.HasValue && ActiveItem.Value == id.Value ? null : id;
            SetSelectedInstance(0);
            HidePreview();
            SelectionChanged?.Invoke();
        }

        /// <summary>Rotates the dragged object, otherwise the next placement, otherwise the selected object in place.</summary>
        public void RotateAction()
        {
            if (session.State == DragState.Dragging)
            {
                RotateDrag();
            }
            else if (ActiveItem.HasValue)
            {
                PlacementRotation = SandboxBuilder.Next(PlacementRotation);
                SelectionChanged?.Invoke();
            }
            else if (SelectedInstance != 0)
            {
                Report(builder.Rotate(SelectedInstance));
            }
        }

        public void DeleteSelected()
        {
            if (SelectedInstance == 0) return;
            Report(builder.Delete(SelectedInstance)); // the removal event clears the selection
        }

        /// <summary>Puts a copy of the selected object next to it and selects the copy.</summary>
        public void DuplicateSelected()
        {
            if (SelectedInstance == 0 || builder == null) return;
            var result = builder.Duplicate(SelectedInstance, out var copyId);
            if (result == PlacementResult.Ok) SetSelectedInstance(copyId);
            else Report(result);
        }

        /// <summary>
        /// Called by a catalog button when a drag begins on it: takes the item out (true) when the movement is a
        /// "pull up" or the button was held long enough, otherwise leaves the gesture to the catalog scroll (false).
        /// From then on the drag follows the pointer read by this controller.
        /// </summary>
        public bool TryBeginCatalogDrag(ObjectId id, Vector2 dragDelta, float heldSeconds, Vector2 screenPosition) =>
            TryBeginCatalogDrag(id, dragDelta, heldSeconds, screenPosition, -1);

        /// <param name="touchId">Touch id of the dragging finger, or -1 for the mouse.</param>
        public bool TryBeginCatalogDrag(ObjectId id, Vector2 dragDelta, float heldSeconds, Vector2 screenPosition, int touchId)
        {
            if (builder == null || builder.Mode != SandboxMode.Build || session.IsActive) return false;
            // Only the single finger this controller follows may take an item out (not a finger of a camera gesture).
            if (reader.FingerCount > 1) return false;
            if (touchId >= 0 && touchId != reader.PrimaryTouchId) return false;
            if (!DragSession.IsCatalogDragStart(dragDelta, heldSeconds, session.Tuning)) return false;
            if (!builder.Catalog.TryGet(id, out _)) return false;
            if (!session.BeginFromCatalog(id, PlacementRotation, screenPosition)) return false;

            SetSelectedInstance(0);
            StartDrag();
            return true;
        }

        private void Update()
        {
            if (builder == null) return;
            Process(reader.Read(Time.unscaledDeltaTime));
        }

        /// <summary>Handles one frame of pointer input. Called by Update; tests call it directly with made-up samples.</summary>
        public void Process(in PointerSample sample)
        {
            if (builder == null) return;
            if (holdUntilAllReleased && !sample.AnyDown && !sample.Released) holdUntilAllReleased = false;

            if (builder.Mode != SandboxMode.Build)
            {
                pressActive = false;
                CancelDrag();
                HidePreview();
                return;
            }

            if (!sample.HasPointer)
            {
                CancelDrag();
                return;
            }

            if (session.State == DragState.Dragging)
            {
                ProcessDrag(sample);
                return;
            }

            // Multi-finger gestures belong to the camera.
            if (sample.FingerCount > 1)
            {
                pressCancelled = true;
                CancelDrag();
                HidePreview();
                return;
            }

            var position = sample.Position;
            if (sample.Began) BeginPress(position);
            if (sample.Cancelled)
            {
                pressCancelled = true;
                CancelDrag();
            }

            if (session.State == DragState.Pending)
            {
                if (sample.Released)
                {
                    session.Release(DropTarget.World); // never became a drag: handled as a tap below
                    session.Reset();
                }
                else
                {
                    var state = session.Tick(position, sample.DeltaTime, Screen.height);
                    if (state == DragState.Dragging)
                    {
                        StartDrag();
                        ProcessDrag(sample);
                        return;
                    }
                    if (state == DragState.Pending)
                    {
                        HidePreview(); // holding an object: nothing to preview yet
                        return;
                    }
                    pressCancelled = true; // moved off an unselected object: the camera takes it
                    session.Reset();
                }
            }

            if (pressActive && !pressCancelled && (position - pressStart).magnitude > session.Tuning.StartSlop * Screen.height)
                pressCancelled = true;

            var showPreview = pressActive ? !pressCancelled && !pressOverUi : sample.Hover && ActiveItem.HasValue && !IsOverUi(position);
            if (showPreview) UpdatePreview(position);
            else HidePreview();

            if (sample.Released && pressActive)
            {
                if (!pressCancelled && !pressOverUi) Commit(position);
                pressActive = false;
                HidePreview();
            }
            else if (!sample.Held && !sample.Released)
            {
                pressActive = false;
            }
        }

        private void BeginPress(Vector2 position)
        {
            pressActive = true;
            pressCancelled = false;
            pressStart = position;
            pressOverUi = IsOverUi(position);

            // A press on a placed object may become a drag (long-press, or moving an already selected object).
            if (ActiveItem.HasValue || pressOverUi || !Raycast(position, out var hit)) return;
            var pressed = HitObject(hit);
            if (pressed == null || !CanStartMove(pressed.InstanceId)) return;
            builder.Layout.TryGet(pressed.InstanceId, out var placed);
            session.BeginMoveInstance(placed.InstanceId, placed.Rotation, position, placed.InstanceId == SelectedInstance);
        }

        // The single place that decides whether an object may be picked up: never a challenge's locked start structure.
        private bool CanStartMove(int instanceId) =>
            builder.Mode == SandboxMode.Build && !builder.IsLocked(instanceId) && builder.Layout.TryGet(instanceId, out _);

        // ------------------------------------------------------------------ Drag

        private void StartDrag()
        {
            pressActive = false;
            HidePreview();
            grabOffset = Vector2.zero;
            movedSincePickup = false;
            if (session.Kind == DragKind.MoveInstance)
            {
                grabOffset = PivotScreenPoint(session.InstanceId) - pressStart;
                SetSelectedInstance(session.InstanceId);
                trash?.SetVisible(true);
            }
            DragStarted?.Invoke();
        }

        private void ProcessDrag(in PointerSample sample)
        {
            if (sample.Released)
            {
                FinishDrag(sample);
                return;
            }
            if (!sample.Held)
            {
                CancelDrag(); // the pointer is gone (no release was seen)
                return;
            }

            if (sample.SecondaryTap && !IsOverUi(sample.SecondaryPosition)) RotateDrag(); // a tap on a button is the button's

            var position = sample.Position;
            var overTrash = IsOverTrash(position);
            trash?.SetHighlighted(overTrash);
            if (overTrash || IsOverUi(position))
            {
                HidePreview(); // releasing here deletes or cancels
                return;
            }

            if (session.Kind == DragKind.MoveInstance && !HasMovedSincePickup(position))
            {
                ShowAtOwnCell();
                return;
            }

            if (TryDropCell(GhostPoint(sample), out var spec, out var cell))
            {
                var valid = session.Kind == DragKind.FromCatalog
                    ? builder.CanPlace(spec.Id, cell, session.Rotation) == PlacementResult.Ok
                    : builder.CanMove(session.InstanceId, cell, session.Rotation) == PlacementResult.Ok;
                ghost.Show(spec, cell, session.Rotation, valid);
            }
            else
            {
                HidePreview();
            }
        }

        private void FinishDrag(in PointerSample sample)
        {
            if (sample.Cancelled)
            {
                CancelDrag();
                return;
            }

            var position = sample.Position;
            var target = IsOverTrash(position) ? DropTarget.Trash : IsOverUi(position) ? DropTarget.Panel : DropTarget.World;
            var outcome = session.Release(target);
            switch (outcome)
            {
                case DragOutcome.Place:
                    if (TryDropCell(GhostPoint(sample), out var placeSpec, out var placeCell))
                        Report(builder.Place(placeSpec.Id, placeCell, session.Rotation));
                    else outcome = DragOutcome.Cancel;
                    break;
                case DragOutcome.Move when !HasMovedSincePickup(position):
                    // Released where it was picked up: at most turned in place, never moved to another cell.
                    if (builder.Layout.TryGet(session.InstanceId, out var held) && held.Rotation != session.Rotation)
                        Report(builder.Move(session.InstanceId, held.Position, session.Rotation));
                    else outcome = DragOutcome.Cancel;
                    break;
                case DragOutcome.Move:
                    if (TryDropCell(GhostPoint(sample), out _, out var moveCell))
                        Report(builder.Move(session.InstanceId, moveCell, session.Rotation));
                    else outcome = DragOutcome.Cancel;
                    break;
                case DragOutcome.Delete:
                    Report(builder.Delete(session.InstanceId));
                    break;
            }
            EndDrag(outcome);
        }

        /// <summary>Stops a press or drag without any action.</summary>
        private void CancelDrag()
        {
            if (!session.IsActive) return;
            var wasDragging = session.State == DragState.Dragging;
            session.Cancel();
            if (wasDragging)
            {
                EndDrag(DragOutcome.Cancel);
            }
            else
            {
                pressCancelled = true;
                session.Reset();
            }
        }

        private void EndDrag(DragOutcome outcome)
        {
            trash?.SetVisible(false);
            HidePreview();
            pressActive = false;
            holdUntilAllReleased = true;
            DragEnded?.Invoke(outcome); // handlers still see the finished session
            session.Reset();
        }

        private void RotateDrag()
        {
            session.RotateClockwise();
            if (session.Kind != DragKind.FromCatalog) return;
            PlacementRotation = session.Rotation; // the next placement keeps the turned rotation
            SelectionChanged?.Invoke();
        }

        private bool IsOverTrash(Vector2 position) =>
            trash != null && session.Kind == DragKind.MoveInstance && trash.Contains(position);

        // Screen point whose ray picks the drop cell; the preview and the drop use the same point.
        // Moving a placed object: its pivot keeps the offset it had from the finger at pickup (no jump, and a drop
        // without movement lands on its own cell). From the catalog on touch: the preview sits a little above the
        // finger so the finger does not hide it.
        private Vector2 GhostPoint(in PointerSample sample)
        {
            if (session.Kind == DragKind.MoveInstance) return sample.Position + grabOffset;
            return sample.IsTouch ? sample.Position + Vector2.up * (session.Tuning.GhostFingerOffset * Screen.height) : sample.Position;
        }

        // Moving a placed object: until the finger leaves the start slop (measured from the press) the object stays on
        // its own cell. The ray through its pivot cannot be trusted for that: when another object hides the pivot from
        // the camera, the ray lands on that object (its top or side), which would move the object without any
        // movement of the finger. Once it has moved, the drag stays "moved" even if it comes back.
        private bool HasMovedSincePickup(Vector2 position)
        {
            if (movedSincePickup) return true;
            var slop = session.Tuning.StartSlop * Screen.height;
            movedSincePickup = (position - pressStart).sqrMagnitude > slop * slop;
            return movedSincePickup;
        }

        private void ShowAtOwnCell()
        {
            if (!builder.Layout.TryGet(session.InstanceId, out var placed) || !builder.Catalog.TryGet(placed.ObjectId, out var spec))
            {
                HidePreview();
                return;
            }
            ghost.Show(spec, placed.Position, session.Rotation,
                builder.CanMove(session.InstanceId, placed.Position, session.Rotation) == PlacementResult.Ok);
        }

        // Bottom centre of a placed object on screen: a ray through it ends on the surface the object stands on, at
        // its pivot, which maps back to the object's own cell.
        private Vector2 PivotScreenPoint(int instanceId)
        {
            if (!builder.Layout.TryGet(instanceId, out var placed) || !builder.Catalog.TryGet(placed.ObjectId, out var spec))
                return pressStart;
            var pivot = GridPlacementMath.PivotPosition(placed.Position, spec.GetFootprint(placed.Rotation), cellSize);
            return worldCamera.WorldToScreenPoint(pivot);
        }

        // Cell under the screen point for the dragged item, ignoring the dragged object's own colliders.
        private bool TryDropCell(Vector2 screenPosition, out ObjectSpec spec, out GridVector cell)
        {
            cell = default;
            spec = null;
            var objectId = session.Item;
            if (session.Kind == DragKind.MoveInstance)
            {
                if (!builder.Layout.TryGet(session.InstanceId, out var placed)) return false;
                objectId = placed.ObjectId;
            }
            if (!builder.Catalog.TryGet(objectId, out spec)) return false;

            var skip = session.Kind == DragKind.MoveInstance ? session.InstanceId : 0;
            if (!RaycastIgnoring(screenPosition, skip, out var hit)) return false;
            cell = CellFor(hit, spec.GetFootprint(session.Rotation));
            return true;
        }

        private bool RaycastIgnoring(Vector2 screenPosition, int ignoredInstance, out RaycastHit nearest)
        {
            nearest = default;
            var count = Physics.RaycastNonAlloc(worldCamera.ScreenPointToRay(screenPosition), rayHits, maxRayDistance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var found = false;
            for (var i = 0; i < count; i++)
            {
                var hit = rayHits[i];
                if (found && hit.distance >= nearest.distance) continue;
                if (ignoredInstance != 0)
                {
                    var hitView = HitObject(hit);
                    if (hitView != null && hitView.InstanceId == ignoredInstance) continue;
                }
                nearest = hit;
                found = true;
            }
            return found;
        }

        // ------------------------------------------------------------------ Taps

        private void UpdatePreview(Vector2 screenPosition)
        {
            if (!Raycast(screenPosition, out var hit)) { HidePreview(); return; }

            if (ActiveItem.HasValue && builder.Catalog.TryGet(ActiveItem.Value, out var spec))
            {
                var cell = CellFor(hit, spec.GetFootprint(PlacementRotation));
                ghost.Show(spec, cell, PlacementRotation, builder.CanPlace(spec.Id, cell, PlacementRotation) == PlacementResult.Ok);
                return;
            }

            // Moving: preview the selected object where a tap on free ground would put it.
            if (SelectedInstance != 0 && HitObject(hit) == null &&
                builder.Layout.TryGet(SelectedInstance, out var selected) &&
                builder.Catalog.TryGet(selected.ObjectId, out var selectedSpec))
            {
                var cell = CellFor(hit, selectedSpec.GetFootprint(selected.Rotation));
                ghost.Show(selectedSpec, cell, selected.Rotation,
                    builder.CanMove(SelectedInstance, cell, selected.Rotation) == PlacementResult.Ok);
                return;
            }

            HidePreview();
        }

        private void Commit(Vector2 screenPosition)
        {
            if (!Raycast(screenPosition, out var hit))
            {
                if (!ActiveItem.HasValue) SetSelectedInstance(0);
                return;
            }

            if (ActiveItem.HasValue)
            {
                if (builder.Catalog.TryGet(ActiveItem.Value, out var spec))
                    Report(builder.Place(spec.Id, CellFor(hit, spec.GetFootprint(PlacementRotation)), PlacementRotation));
                return;
            }

            var tapped = HitObject(hit);
            if (tapped != null)
            {
                SetSelectedInstance(tapped.InstanceId == SelectedInstance ? 0 : tapped.InstanceId);
                return;
            }

            if (SelectedInstance != 0 && builder.Layout.TryGet(SelectedInstance, out var selected) &&
                builder.Catalog.TryGet(selected.ObjectId, out var selectedSpec))
            {
                Report(builder.Move(SelectedInstance, CellFor(hit, selectedSpec.GetFootprint(selected.Rotation)), selected.Rotation));
            }
        }

        private GridVector CellFor(RaycastHit hit, GridVector footprint)
        {
            var baseY = -1;
            var tapped = HitObject(hit);
            if (tapped != null && builder.Layout.TryGet(tapped.InstanceId, out var tappedObject))
                baseY = tappedObject.Position.Y;
            return GridPlacementMath.CellForSurface(hit.point, hit.normal, footprint, cellSize, baseY);
        }

        private static PlacedObjectView HitObject(RaycastHit hit) => hit.collider.GetComponentInParent<PlacedObjectView>();

        private bool Raycast(Vector2 screenPosition, out RaycastHit hit) =>
            Physics.Raycast(worldCamera.ScreenPointToRay(screenPosition), out hit, maxRayDistance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        private void Report(PlacementResult result)
        {
            if (result != PlacementResult.Ok) ActionFailed?.Invoke(result);
        }

        private void SetSelectedInstance(int instanceId)
        {
            if (SelectedInstance == instanceId) return;
            SelectedInstance = instanceId;
            UpdateSelectionMarker();
            SelectionChanged?.Invoke();
        }

        private void OnObjectMoved(PlacedObject placed)
        {
            if (placed.InstanceId == SelectedInstance) UpdateSelectionMarker();
        }

        private void OnObjectRemoved(int instanceId)
        {
            if (session.IsActive && session.Kind == DragKind.MoveInstance && session.InstanceId == instanceId) CancelDrag();
            if (instanceId == SelectedInstance) SetSelectedInstance(0);
        }

        private void OnModeChanged(SandboxMode mode)
        {
            CancelDrag();
            ActiveItem = null;
            SetSelectedInstance(0);
            HidePreview();
            SelectionChanged?.Invoke();
        }

        private void HidePreview() => ghost?.Hide();

        private Transform CreateSelectionMarker()
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = "SelectionMarker";
            marker.GetComponent<Collider>().enabled = false;
            marker.GetComponent<Renderer>().sharedMaterial = selectionMaterial;
            marker.layer = IgnoreRaycastLayer;
            marker.transform.SetParent(transform, false);
            marker.SetActive(false);
            return marker.transform;
        }

        private void UpdateSelectionMarker()
        {
            if (selectionMarker == null) return;

            if (SelectedInstance == 0 || !builder.Layout.TryGet(SelectedInstance, out var placed) ||
                !builder.Catalog.TryGet(placed.ObjectId, out var spec))
            {
                selectionMarker.gameObject.SetActive(false);
                return;
            }

            var footprint = spec.GetFootprint(placed.Rotation);
            var size = new Vector3(footprint.X, footprint.Y, footprint.Z) * cellSize + Vector3.one * 0.06f;
            var pivot = GridPlacementMath.PivotPosition(placed.Position, footprint, cellSize);
            selectionMarker.SetPositionAndRotation(pivot + Vector3.up * (footprint.Y * cellSize * 0.5f), Quaternion.identity);
            selectionMarker.localScale = size;
            selectionMarker.gameObject.SetActive(true);
        }

        private bool IsOverUi(Vector2 screenPosition) => ui.IsOverUi(screenPosition);
    }
}
