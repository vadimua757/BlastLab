using System;
using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Domain;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using EnhancedTouch = UnityEngine.InputSystem.EnhancedTouch;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Turns taps into build actions.
    /// With a catalog item chosen: a tap places it (a translucent preview shows where while the finger is down).
    /// Without one: a tap on an object selects it, a tap on free ground moves the selected object there.
    /// A press that moves more than a few pixels is a camera drag and does nothing here.
    /// </summary>
    public sealed class PlacementController : MonoBehaviour
    {
        private const int IgnoreRaycastLayer = 2;

        [SerializeField] private Camera worldCamera;
        [SerializeField] private Material ghostValidMaterial;
        [SerializeField] private Material ghostInvalidMaterial;
        [SerializeField] private Material selectionMaterial;
        [Tooltip("How far a finger may move (share of screen height) and still count as a tap.")]
        [SerializeField, Range(0.005f, 0.1f)] private float tapSlop = 0.02f;
        [SerializeField, Min(1f)] private float maxRayDistance = 200f;

        private readonly Dictionary<ObjectId, Ghost> ghosts = new Dictionary<ObjectId, Ghost>();
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>(8);
        private PointerEventData pointerData;

        private SandboxBuilder builder;
        private SandboxView view;
        private ObjectCatalogConfig catalog;
        private float cellSize;

        private Ghost activeGhost;
        private Transform selectionMarker;

        private bool pressActive;
        private bool pressCancelled;
        private bool pressOverUi;
        private Vector2 pressStart;

        /// <summary>Raised when the chosen catalog item, placement rotation or selected object changes.</summary>
        public event Action SelectionChanged;

        /// <summary>Raised when a build action is refused, so the UI can explain why.</summary>
        public event Action<PlacementResult> ActionFailed;

        /// <summary>Catalog item to place, or null when selecting/moving objects.</summary>
        public ObjectId? ActiveItem { get; private set; }

        /// <summary>Rotation used for the next placement.</summary>
        public GridRotation PlacementRotation { get; private set; }

        /// <summary>Selected placed object, or 0 for none.</summary>
        public int SelectedInstance { get; private set; }

        public void Initialize(SandboxBuilder sandboxBuilder, SandboxView sandboxView, ObjectCatalogConfig catalogConfig, float gridCellSize)
        {
            builder = sandboxBuilder;
            view = sandboxView;
            catalog = catalogConfig;
            cellSize = gridCellSize;

            builder.ObjectMoved += OnObjectMoved;
            builder.ObjectRemoved += OnObjectRemoved;
            builder.ModeChanged += OnModeChanged;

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

        /// <summary>Rotates the next placement, or the selected object in place.</summary>
        public void RotateAction()
        {
            if (ActiveItem.HasValue)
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

        private void Update()
        {
            if (builder == null) return;
            if (builder.Mode != SandboxMode.Build)
            {
                pressActive = false;
                HidePreview();
                return;
            }

            if (!ReadPointer(out var position, out var pressed, out var released, out var hovering)) return;

            if (pressActive && !pressCancelled && (position - pressStart).magnitude > tapSlop * Screen.height)
                pressCancelled = true;

            var showPreview = pressActive ? !pressCancelled && !pressOverUi : hovering && ActiveItem.HasValue && !IsOverUi(position);
            if (showPreview) UpdatePreview(position);
            else HidePreview();

            if (released && pressActive)
            {
                if (!pressCancelled && !pressOverUi) Commit(position);
                pressActive = false;
                HidePreview();
            }
            else if (!pressed && !released)
            {
                pressActive = false;
            }
        }

        // Reads one pointer: the first finger on touch screens, the left mouse button otherwise.
        // Returns false (and cancels the press) for multi-finger gestures, which belong to the camera.
        private bool ReadPointer(out Vector2 position, out bool pressed, out bool released, out bool hovering)
        {
            position = default;
            pressed = released = hovering = false;

            var touches = EnhancedTouch.Touch.activeTouches;
            if (touches.Count > 1)
            {
                pressCancelled = true;
                HidePreview();
                return false;
            }

            if (touches.Count == 1)
            {
                var touch = touches[0];
                position = touch.screenPosition;
                if (touch.phase == UnityEngine.InputSystem.TouchPhase.Began) BeginPress(position);
                if (touch.phase == UnityEngine.InputSystem.TouchPhase.Canceled) pressCancelled = true;
                released = touch.phase == UnityEngine.InputSystem.TouchPhase.Ended || touch.phase == UnityEngine.InputSystem.TouchPhase.Canceled;
                // A very quick tap can begin and end within one frame; treat it as a press that started here.
                if (released && !pressActive && touch.phase == UnityEngine.InputSystem.TouchPhase.Ended) BeginPress(position);
                pressed = !released;
                return true;
            }

            var mouse = Mouse.current;
            if (mouse == null) return false;

            position = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) BeginPress(position);
            pressed = mouse.leftButton.isPressed;
            released = mouse.leftButton.wasReleasedThisFrame;
            hovering = !pressed && !released;
            return true;
        }

        private void BeginPress(Vector2 position)
        {
            pressActive = true;
            pressCancelled = false;
            pressStart = position;
            pressOverUi = IsOverUi(position);
        }

        private void UpdatePreview(Vector2 screenPosition)
        {
            if (!Raycast(screenPosition, out var hit)) { HidePreview(); return; }

            if (ActiveItem.HasValue && builder.Catalog.TryGet(ActiveItem.Value, out var spec))
            {
                var cell = CellFor(hit, spec.GetFootprint(PlacementRotation));
                ShowGhost(spec, cell, PlacementRotation, builder.CanPlace(spec.Id, cell, PlacementRotation) == PlacementResult.Ok);
                return;
            }

            // Moving: preview the selected object where a tap on free ground would put it.
            if (SelectedInstance != 0 && HitObject(hit) == null &&
                builder.Layout.TryGet(SelectedInstance, out var selected) &&
                builder.Catalog.TryGet(selected.ObjectId, out var selectedSpec))
            {
                var cell = CellFor(hit, selectedSpec.GetFootprint(selected.Rotation));
                ShowGhost(selectedSpec, cell, selected.Rotation,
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
            if (instanceId == SelectedInstance) SetSelectedInstance(0);
        }

        private void OnModeChanged(SandboxMode mode)
        {
            ActiveItem = null;
            SetSelectedInstance(0);
            HidePreview();
            SelectionChanged?.Invoke();
        }

        private void ShowGhost(ObjectSpec spec, GridVector cell, GridRotation rotation, bool valid)
        {
            var ghost = GetGhost(spec.Id);
            if (ghost == null) return;
            if (activeGhost != null && activeGhost != ghost) activeGhost.Root.SetActive(false);
            activeGhost = ghost;

            SandboxView.ComputePose(spec, cell, rotation, cellSize, out var position, out var worldRotation);
            ghost.Root.transform.SetPositionAndRotation(position, worldRotation);
            ghost.SetValid(valid, ghostValidMaterial, ghostInvalidMaterial);
            ghost.Root.SetActive(true);
        }

        private void HidePreview()
        {
            if (activeGhost != null) activeGhost.Root.SetActive(false);
        }

        // One preview copy per catalog item, created on first use and reused afterwards.
        private Ghost GetGhost(ObjectId id)
        {
            if (ghosts.TryGetValue(id, out var ghost)) return ghost;
            if (!catalog.TryGetConfig(id, out var config) || config.Prefab == null) return null;

            var root = Instantiate(config.Prefab, transform);
            root.name = $"Ghost_{id}";
            foreach (var collider in root.GetComponentsInChildren<Collider>()) collider.enabled = false;
            SetLayerRecursively(root.transform, IgnoreRaycastLayer);

            ghost = new Ghost(root, root.GetComponentsInChildren<Renderer>());
            ghosts.Add(id, ghost);
            return ghost;
        }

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

        private bool IsOverUi(Vector2 screenPosition)
        {
            var eventSystem = EventSystem.current; // lives in the MainMenu scene, so it cannot be a serialized reference
            if (eventSystem == null) return false;

            pointerData ??= new PointerEventData(eventSystem);
            pointerData.position = screenPosition;
            uiHits.Clear();
            eventSystem.RaycastAll(pointerData, uiHits);
            return uiHits.Count > 0;
        }

        private static void SetLayerRecursively(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            for (var i = 0; i < root.childCount; i++) SetLayerRecursively(root.GetChild(i), layer);
        }

        /// <summary>Translucent preview copy of a prefab.</summary>
        private sealed class Ghost
        {
            private readonly Renderer[] renderers;
            private bool? lastValid;

            public Ghost(GameObject root, Renderer[] renderers)
            {
                Root = root;
                this.renderers = renderers;
            }

            public GameObject Root { get; }

            public void SetValid(bool valid, Material validMaterial, Material invalidMaterial)
            {
                if (lastValid == valid) return;
                lastValid = valid;
                var material = valid ? validMaterial : invalidMaterial;
                foreach (var renderer in renderers) renderer.sharedMaterial = material;
            }
        }
    }
}
