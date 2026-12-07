using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Sandbox UI. Build mode: catalog buttons (generated from the catalog), Undo, Redo, Rotate, Delete, Duplicate
    /// and the trash zone for drag & drop.
    /// Launch mode: Reset (same launch again), Slow (slow motion) and Pause. Always:
    /// the Build/Launch switch and a short hint when an action is refused.
    /// In a challenge (<see cref="SandboxBuilder.Restrictions"/> active) the catalog shows only the allowed charges,
    /// Launch needs a placed charge and Reset is hidden (one launch is one attempt).
    /// </summary>
    public sealed class BuildPanelView : MonoBehaviour
    {
        [SerializeField] private GameObject catalogPanel;
        [SerializeField] private RectTransform catalogContent;
        [SerializeField] private CatalogButtonView catalogButtonPrefab;
        [SerializeField] private Button undoButton;
        [SerializeField] private Button redoButton;
        [SerializeField] private Button rotateButton;
        [SerializeField] private Button deleteButton;
        [SerializeField] private Button duplicateButton;
        [SerializeField] private Button modeButton;
        [SerializeField] private Text modeLabel;
        [SerializeField] private Button resetButton;
        [SerializeField] private Button slowButton;
        [SerializeField] private Text slowLabel;
        [SerializeField] private Button pauseButton;
        [SerializeField] private Text pauseLabel;
        [SerializeField] private Text hintText;
        [Header("UI kit (optional)")]
        [SerializeField] private ThemedButton modeThemed;
        [SerializeField] private ThemedButton slowThemed;
        [SerializeField] private ThemedButton pauseThemed;
        [Tooltip("Shown and hidden together with the hint (the hint with its background panel). Empty = the hint text's own object.")]
        [SerializeField] private GameObject hintRoot;
        [Tooltip("Drop zone that deletes a dragged object; shown only while dragging one.")]
        [SerializeField] private TrashZoneView trashZone;
        [SerializeField, Min(0.5f)] private float hintSeconds = 2f;

        private readonly List<CatalogButtonView> catalogButtons = new List<CatalogButtonView>();
        private SandboxBuilder builder;
        private PlacementController placement;
        private TimeController time;
        private float hintHideTime;

        public int CatalogButtonCount => catalogButtons.Count;

        /// <summary>Catalog buttons currently shown (in a challenge only the allowed charges).</summary>
        public int VisibleCatalogButtonCount
        {
            get
            {
                var count = 0;
                foreach (var button in catalogButtons)
                    if (button.gameObject.activeSelf) count++;
                return count;
            }
        }

        /// <summary>True if the catalog button of this item is shown.</summary>
        public bool IsCatalogItemShown(ObjectId id)
        {
            foreach (var button in catalogButtons)
                if (button.Id == id) return button.gameObject.activeSelf;
            return false;
        }

        /// <summary>The trash zone for drag and drop, or null when the scene has none.</summary>
        public ITrashZone TrashZone => trashZone != null ? trashZone : null;

        /// <summary>The catalog strip (bottom of the screen); the camera keeps level framing out from under it.</summary>
        public RectTransform CatalogRect => catalogPanel != null ? (RectTransform)catalogPanel.transform : null;

        /// <summary>The tools column (right of the screen); the camera keeps level framing out from under it.</summary>
        public RectTransform ToolsRect => undoButton != null ? undoButton.transform.parent as RectTransform : null;

        private GameObject HintObject => hintRoot != null ? hintRoot : hintText.gameObject;

        public void Initialize(SandboxBuilder sandboxBuilder, PlacementController placementController, ObjectCatalogConfig catalog,
            TimeController timeController)
        {
            builder = sandboxBuilder;
            placement = placementController;
            time = timeController;

            foreach (var config in catalog.Objects)
            {
                var button = Instantiate(catalogButtonPrefab, catalogContent);
                button.Bind(config, id => placement.SelectItem(id), placement);
                catalogButtons.Add(button);
            }

            undoButton.onClick.AddListener(OnUndo);
            redoButton.onClick.AddListener(OnRedo);
            rotateButton.onClick.AddListener(placement.RotateAction);
            deleteButton.onClick.AddListener(placement.DeleteSelected);
            if (duplicateButton != null) duplicateButton.onClick.AddListener(placement.DuplicateSelected);
            modeButton.onClick.AddListener(ToggleMode);
            resetButton.onClick.AddListener(OnReset);
            slowButton.onClick.AddListener(time.ToggleSlow);
            pauseButton.onClick.AddListener(time.TogglePause);

            builder.HistoryChanged += Refresh;
            builder.ModeChanged += OnModeChanged;
            builder.RestrictionsChanged += ApplyRestrictions;
            builder.ObjectAdded += OnObjectAdded;
            builder.ObjectRemoved += OnObjectRemoved;
            placement.SelectionChanged += Refresh;
            placement.ActionFailed += ShowHint;
            time.Changed += Refresh;

            HintObject.SetActive(false);
            ApplyRestrictions();
        }

        private void OnDestroy()
        {
            if (builder == null) return;
            builder.HistoryChanged -= Refresh;
            builder.ModeChanged -= OnModeChanged;
            builder.RestrictionsChanged -= ApplyRestrictions;
            builder.ObjectAdded -= OnObjectAdded;
            builder.ObjectRemoved -= OnObjectRemoved;
            placement.SelectionChanged -= Refresh;
            placement.ActionFailed -= ShowHint;
            time.Changed -= Refresh;
            undoButton.onClick.RemoveAllListeners();
            redoButton.onClick.RemoveAllListeners();
            rotateButton.onClick.RemoveAllListeners();
            deleteButton.onClick.RemoveAllListeners();
            if (duplicateButton != null) duplicateButton.onClick.RemoveAllListeners();
            modeButton.onClick.RemoveAllListeners();
            resetButton.onClick.RemoveAllListeners();
            slowButton.onClick.RemoveAllListeners();
            pauseButton.onClick.RemoveAllListeners();
        }

        private void Update()
        {
            if (HintObject.activeSelf && Time.unscaledTime >= hintHideTime)
                HintObject.SetActive(false);
        }

        private void OnUndo() => builder.Undo();

        private void OnRedo() => builder.Redo();

        // Same launch again, running (a paused restart would look like nothing happened).
        private void OnReset()
        {
            builder.RestartLaunch();
            time.SetPaused(false);
        }

        private void ToggleMode() =>
            builder.SetMode(builder.Mode == SandboxMode.Build ? SandboxMode.Launch : SandboxMode.Build);

        private void OnModeChanged(SandboxMode mode) => Refresh();

        // Launch availability depends on the placed charges in a challenge.
        private void OnObjectAdded(PlacedObject placed) => Refresh();

        private void OnObjectRemoved(int instanceId) => Refresh();

        /// <summary>Shows only the catalog items the current rules allow and drops a chosen item that is no longer allowed.</summary>
        private void ApplyRestrictions()
        {
            foreach (var button in catalogButtons)
            {
                var allowed = builder.IsAllowed(button.Id);
                if (button.gameObject.activeSelf != allowed) button.gameObject.SetActive(allowed);
            }
            if (placement.ActiveItem.HasValue && !builder.IsAllowed(placement.ActiveItem.Value)) placement.SelectItem(null);
            Refresh();
        }

        private void Refresh()
        {
            var building = builder.Mode == SandboxMode.Build;
            catalogPanel.SetActive(building);
            undoButton.interactable = builder.CanUndo;
            redoButton.interactable = builder.CanRedo;
            rotateButton.interactable = building && (placement.ActiveItem.HasValue || placement.SelectedInstance != 0);
            deleteButton.interactable = building && placement.SelectedInstance != 0;
            if (duplicateButton != null) duplicateButton.interactable = building && placement.SelectedInstance != 0;
            modeButton.interactable = !building || builder.CanLaunch;
            modeLabel.text = building ? "Launch" : "Build";

            // Each mode shows only its own tools.
            undoButton.gameObject.SetActive(building);
            redoButton.gameObject.SetActive(building);
            rotateButton.gameObject.SetActive(building);
            deleteButton.gameObject.SetActive(building);
            if (duplicateButton != null) duplicateButton.gameObject.SetActive(building);
            resetButton.gameObject.SetActive(!building && !builder.Restrictions.IsActive);
            slowButton.gameObject.SetActive(!building);
            pauseButton.gameObject.SetActive(!building);
            slowLabel.text = time.IsSlow ? "Normal" : "Slow";
            pauseLabel.text = time.IsPaused ? "Play" : "Pause";
            if (modeThemed != null) modeThemed.SetIcon(building ? UiIcon.Launch : UiIcon.Build);
            if (slowThemed != null) slowThemed.SetSelected(time.IsSlow);
            if (pauseThemed != null) pauseThemed.SetIcon(time.IsPaused ? UiIcon.Play : UiIcon.Pause);

            foreach (var button in catalogButtons)
                button.SetSelected(placement.ActiveItem.HasValue && placement.ActiveItem.Value == button.Id);
        }

        private void ShowHint(PlacementResult result)
        {
            hintText.text = HintFor(result);
            HintObject.SetActive(true);
            hintHideTime = Time.unscaledTime + hintSeconds;
        }

        private string HintFor(PlacementResult result)
        {
            switch (result)
            {
                case PlacementResult.ObjectLocked: return "This block is part of the level";
                case PlacementResult.NotAllowed: return "Not allowed in this level";
                case PlacementResult.TooManyCharges when builder.Restrictions.IsActive: return "No charges left";
                case PlacementResult.Overlaps: return "That spot is taken";
                case PlacementResult.OutOfBounds: return "Outside the build area";
                case PlacementResult.TooManyObjects: return "Object limit reached";
                case PlacementResult.TooManyCharges: return "Blast Orb limit reached";
                case PlacementResult.EditingLocked: return "Switch to Build to edit";
                case PlacementResult.NoFreeSpace: return "No free spot nearby";
                default: return "Can't do that here";
            }
        }
    }
}
