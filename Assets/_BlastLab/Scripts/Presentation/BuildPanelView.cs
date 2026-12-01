using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Sandbox build UI: catalog buttons (generated from the catalog), Undo, Redo, Rotate, Delete,
    /// the Build/Launch switch and a short hint when an action is refused.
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
        [SerializeField] private Button modeButton;
        [SerializeField] private Text modeLabel;
        [SerializeField] private Text hintText;
        [SerializeField, Min(0.5f)] private float hintSeconds = 2f;

        private readonly List<CatalogButtonView> catalogButtons = new List<CatalogButtonView>();
        private SandboxBuilder builder;
        private PlacementController placement;
        private float hintHideTime;

        public int CatalogButtonCount => catalogButtons.Count;

        public void Initialize(SandboxBuilder sandboxBuilder, PlacementController placementController, ObjectCatalogConfig catalog)
        {
            builder = sandboxBuilder;
            placement = placementController;

            foreach (var config in catalog.Objects)
            {
                var button = Instantiate(catalogButtonPrefab, catalogContent);
                button.Bind(config, id => placement.SelectItem(id));
                catalogButtons.Add(button);
            }

            undoButton.onClick.AddListener(OnUndo);
            redoButton.onClick.AddListener(OnRedo);
            rotateButton.onClick.AddListener(placement.RotateAction);
            deleteButton.onClick.AddListener(placement.DeleteSelected);
            modeButton.onClick.AddListener(ToggleMode);

            builder.HistoryChanged += Refresh;
            builder.ModeChanged += OnModeChanged;
            placement.SelectionChanged += Refresh;
            placement.ActionFailed += ShowHint;

            hintText.gameObject.SetActive(false);
            Refresh();
        }

        private void OnDestroy()
        {
            if (builder == null) return;
            builder.HistoryChanged -= Refresh;
            builder.ModeChanged -= OnModeChanged;
            placement.SelectionChanged -= Refresh;
            placement.ActionFailed -= ShowHint;
            undoButton.onClick.RemoveAllListeners();
            redoButton.onClick.RemoveAllListeners();
            rotateButton.onClick.RemoveAllListeners();
            deleteButton.onClick.RemoveAllListeners();
            modeButton.onClick.RemoveAllListeners();
        }

        private void Update()
        {
            if (hintText.gameObject.activeSelf && Time.unscaledTime >= hintHideTime)
                hintText.gameObject.SetActive(false);
        }

        private void OnUndo() => builder.Undo();

        private void OnRedo() => builder.Redo();

        private void ToggleMode() =>
            builder.SetMode(builder.Mode == SandboxMode.Build ? SandboxMode.Launch : SandboxMode.Build);

        private void OnModeChanged(SandboxMode mode) => Refresh();

        private void Refresh()
        {
            var building = builder.Mode == SandboxMode.Build;
            catalogPanel.SetActive(building);
            undoButton.interactable = builder.CanUndo;
            redoButton.interactable = builder.CanRedo;
            rotateButton.interactable = building && (placement.ActiveItem.HasValue || placement.SelectedInstance != 0);
            deleteButton.interactable = building && placement.SelectedInstance != 0;
            modeLabel.text = building ? "Launch" : "Build";

            foreach (var button in catalogButtons)
                button.SetHighlighted(placement.ActiveItem.HasValue && placement.ActiveItem.Value == button.Id);
        }

        private void ShowHint(PlacementResult result)
        {
            hintText.text = HintFor(result);
            hintText.gameObject.SetActive(true);
            hintHideTime = Time.unscaledTime + hintSeconds;
        }

        private static string HintFor(PlacementResult result)
        {
            switch (result)
            {
                case PlacementResult.Overlaps: return "That spot is taken";
                case PlacementResult.OutOfBounds: return "Outside the build area";
                case PlacementResult.TooManyObjects: return "Object limit reached";
                case PlacementResult.TooManyCharges: return "Blast Orb limit reached";
                case PlacementResult.EditingLocked: return "Switch to Build to edit";
                default: return "Can't do that here";
            }
        }
    }
}
