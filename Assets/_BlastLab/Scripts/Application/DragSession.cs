using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Application
{
    /// <summary>
    /// Rules of one drag gesture in build mode, without Unity input or scene objects (the controller feeds it the
    /// finger position every frame and carries out the outcome).
    /// From the catalog a drag starts at once (the catalog button already decided it is a drag, see
    /// <see cref="IsCatalogDragStart"/>). On a placed object the press first waits (Pending): holding it still for
    /// <see cref="DragTuning.LongPressSeconds"/> starts the drag; moving past the slop starts it only on an already
    /// selected object (when <see cref="DragTuning.InstantDragWhenSelected"/>), otherwise the gesture is cancelled and
    /// belongs to the camera. Releasing decides the outcome by where the finger is: scene → place/move,
    /// panel → cancel, trash → delete (placed objects only).
    /// Allocation free: one instance is reused for every drag.
    /// </summary>
    public sealed class DragSession
    {
        private Vector2 start;
        private float heldSeconds;
        private bool startedOnSelected;

        public DragSession(DragTuning tuning)
        {
            Tuning = tuning;
        }

        public DragTuning Tuning { get; set; }

        public DragState State { get; private set; }
        public DragKind Kind { get; private set; }

        /// <summary>Catalog item being placed (<see cref="DragKind.FromCatalog"/> only).</summary>
        public ObjectId Item { get; private set; }

        /// <summary>Placed object being moved (<see cref="DragKind.MoveInstance"/> only), otherwise 0.</summary>
        public int InstanceId { get; private set; }

        /// <summary>Rotation the object will get when dropped.</summary>
        public GridRotation Rotation { get; private set; }

        /// <summary>A press or drag is in progress.</summary>
        public bool IsActive => State == DragState.Pending || State == DragState.Dragging;

        /// <summary>
        /// The finger belongs to the edit, not to the camera: while a press on a placed object waits for its
        /// long-press, and during a drag.
        /// </summary>
        public bool OwnsPointer =>
            State == DragState.Dragging || (State == DragState.Pending && Kind == DragKind.MoveInstance);

        /// <summary>Starts dragging a new item from the catalog. Ignored (false) while another press or drag is active.</summary>
        public bool BeginFromCatalog(ObjectId item, GridRotation rotation, Vector2 screenPosition)
        {
            if (IsActive) return false;
            Start(DragKind.FromCatalog, rotation, screenPosition);
            Item = item;
            State = DragState.Dragging;
            return true;
        }

        /// <summary>
        /// A finger went down on a placed object: waits for a long-press (or for movement, if the object is already
        /// selected). Ignored (false) while another press or drag is active.
        /// </summary>
        public bool BeginMoveInstance(int instanceId, GridRotation rotation, Vector2 screenPosition, bool isSelected)
        {
            if (IsActive) return false;
            Start(DragKind.MoveInstance, rotation, screenPosition);
            InstanceId = instanceId;
            startedOnSelected = isSelected;
            State = DragState.Pending;
            return true;
        }

        /// <summary>Advances a waiting press. Returns the state after this frame.</summary>
        public DragState Tick(Vector2 screenPosition, float deltaTime, float screenHeight)
        {
            if (State != DragState.Pending) return State;

            heldSeconds += deltaTime;
            var slop = Tuning.StartSlop * screenHeight;
            if ((screenPosition - start).sqrMagnitude > slop * slop)
            {
                State = startedOnSelected && Tuning.InstantDragWhenSelected ? DragState.Dragging : DragState.Cancelled;
            }
            else if (heldSeconds >= Tuning.LongPressSeconds)
            {
                State = DragState.Dragging;
            }
            return State;
        }

        /// <summary>Turns the dragged object 90° clockwise. Only while dragging.</summary>
        public void RotateClockwise()
        {
            if (State == DragState.Dragging) Rotation = SandboxBuilder.Next(Rotation);
        }

        /// <summary>
        /// The finger was released over <paramref name="target"/>. A press that never became a drag returns
        /// <see cref="DragOutcome.None"/> (the controller treats it as a tap).
        /// </summary>
        public DragOutcome Release(DropTarget target)
        {
            if (State == DragState.Pending)
            {
                State = DragState.Cancelled;
                return DragOutcome.None;
            }
            if (State != DragState.Dragging) return DragOutcome.None;

            switch (target)
            {
                case DropTarget.World:
                    State = DragState.Dropped;
                    return Kind == DragKind.FromCatalog ? DragOutcome.Place : DragOutcome.Move;
                case DropTarget.Trash when Kind == DragKind.MoveInstance:
                    State = DragState.Dropped;
                    return DragOutcome.Delete;
                default:
                    State = DragState.Cancelled;
                    return DragOutcome.Cancel;
            }
        }

        /// <summary>Stops an active press or drag without any action (mode change, object removed, second gesture).</summary>
        public void Cancel()
        {
            if (IsActive) State = DragState.Cancelled;
        }

        /// <summary>Back to idle, forgetting the last drag.</summary>
        public void Reset()
        {
            State = DragState.Idle;
            Kind = DragKind.None;
            Item = default;
            InstanceId = 0;
            Rotation = GridRotation.Deg0;
            heldSeconds = 0f;
            startedOnSelected = false;
        }

        /// <summary>
        /// Whether a drag that began on a catalog button takes the item out (true) or scrolls the catalog (false):
        /// after holding the button long enough, or when the finger moves upwards steeply enough.
        /// </summary>
        public static bool IsCatalogDragStart(Vector2 dragDelta, float heldSeconds, DragTuning tuning)
        {
            if (heldSeconds >= tuning.CatalogHoldSeconds) return true;
            return dragDelta.y > 0f && dragDelta.y >= tuning.CatalogUpwardRatio * Mathf.Abs(dragDelta.x);
        }

        private void Start(DragKind kind, GridRotation rotation, Vector2 screenPosition)
        {
            Reset();
            Kind = kind;
            Rotation = rotation;
            start = screenPosition;
        }
    }
}
