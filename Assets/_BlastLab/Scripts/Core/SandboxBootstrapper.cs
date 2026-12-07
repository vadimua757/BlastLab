using BlastLab.Application;
using BlastLab.Domain;
using BlastLab.Infrastructure;
using BlastLab.Presentation;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Core
{
    /// <summary>
    /// Composition root of the Sandbox scene: builds the catalog, placement rules and <see cref="SandboxBuilder"/>
    /// from the configs and hands them to the views. Everything is wired explicitly here.
    /// </summary>
    public sealed class SandboxBootstrapper : MonoBehaviour
    {
        [SerializeField] private ObjectCatalogConfig catalog;
        [SerializeField] private PlacementSettings placementSettings;
        [SerializeField] private SandboxView sandboxView;
        [SerializeField] private PlacementController placementController;
        [SerializeField] private BuildPanelView buildPanel;
        [SerializeField] private DestructionSettings destructionSettings;
        [SerializeField] private DebrisPool debrisPool;
        [SerializeField] private LaunchTapController launchTap;
        [SerializeField] private BlastSettings blastSettings;
        [SerializeField] private BlastController blastController;
        [SerializeField] private BlastEffectsView blastEffects;
        [SerializeField] private MaterialKindSettings materialKinds;
        [SerializeField] private BreakEffectsView breakEffects;
        [SerializeField] private CameraRigController cameraRig;
        [SerializeField] private SaveLoadPanelView saveLoadPanel;
        [SerializeField] private PerformanceOverlayView performanceOverlay;

        /// <summary>The sandbox editing service, created on Awake.</summary>
        public SandboxBuilder Builder { get; private set; }

        /// <summary>Save slots for the layout, created on Awake.</summary>
        public LayoutSaveService Saves { get; private set; }

        /// <summary>Slow motion and pause, created on Awake.</summary>
        public TimeController TimeControl { get; private set; }

        private AutoQualityController autoQuality;
        private BackStack backStack;

        /// <summary>
        /// Called by the shell's composition root once this scene is loaded inside the game flow: the scene's windows
        /// then take the back button before the flow (an open Saves window closes instead of leaving the Sandbox).
        /// Without it (scene opened on its own) the back button is simply not routed to them.
        /// </summary>
        public void ConnectBack(BackStack back)
        {
            if (back == null || backStack == back || saveLoadPanel == null) return;
            DisconnectBack();
            backStack = back;
            backStack.Add(saveLoadPanel);
        }

        private void DisconnectBack()
        {
            backStack?.Remove(saveLoadPanel);
            backStack = null;
        }

        private void Awake()
        {
            if (catalog == null || placementSettings == null || sandboxView == null || placementController == null ||
                buildPanel == null || destructionSettings == null || debrisPool == null || launchTap == null ||
                blastSettings == null || blastController == null || blastEffects == null ||
                materialKinds == null || breakEffects == null || cameraRig == null || saveLoadPanel == null || performanceOverlay == null)
            {
                Debug.LogError("SandboxBootstrapper: a reference is not assigned.", this);
                enabled = false;
                return;
            }

            var objectCatalog = catalog.BuildCatalog();
            var rules = placementSettings.CreateRules(objectCatalog);
            Builder = new SandboxBuilder(rules, new SandboxLayout());

            var cellSize = placementSettings.CellSize;
            debrisPool.Initialize(destructionSettings);
            sandboxView.Initialize(Builder, catalog, cellSize, destructionSettings, debrisPool, materialKinds);
            placementController.Initialize(Builder, sandboxView, catalog, cellSize, placementSettings.Drag, buildPanel.TrashZone);
            cameraRig.SetEditGestureOwner(placementController); // a press or drag on an object is not a camera gesture
            // Time.timeScale is global: always return to normal speed when leaving launch or the scene.
            TimeControl = new TimeController(new UnityTimeTarget(), Time.fixedDeltaTime);
            Builder.ModeChanged += mode => { if (mode == SandboxMode.Build) TimeControl.ResetToNormal(); };

            buildPanel.Initialize(Builder, placementController, catalog, TimeControl);
            blastController.Initialize(Builder, blastSettings);
            launchTap.Initialize(Builder, blastController);
            blastEffects.Initialize(blastController, Builder);
            breakEffects.Initialize(sandboxView, Builder);

            // Settings are changed only in the main menu, so reading them on scene load is enough.
            var preferencesRepository = new JsonPreferencesRepository(SavePaths.PreferencesFile, PreferencesApplier.PlatformDefaults());
            var preferences = preferencesRepository.Load();
            blastEffects.SetHapticsEnabled(preferences.Haptics);
            cameraRig.Sensitivity = preferences.CameraSensitivity;

            Saves = new LayoutSaveService(Builder, new JsonLayoutRepository(SavePaths.LayoutFolder, SavePaths.LayoutSlots));
            saveLoadPanel.Initialize(Saves, Builder);
            performanceOverlay.Initialize(Builder, sandboxView, blastController, debrisPool); // hides itself in release builds

            // Auto quality steps down on phones that cannot keep the frame rate; desktop and manual choices stay as set.
            if (preferences.IsAutoQuality && UnityEngine.Application.isMobilePlatform)
            {
                var targetFps = UnityEngine.Application.targetFrameRate > 0 ? UnityEngine.Application.targetFrameRate : 60;
                autoQuality = new AutoQualityController(preferencesRepository, new AutoQualityPolicy(targetFps), () => performanceOverlay.IsRunning);
            }
        }

        private void Update()
        {
            autoQuality?.Tick(Time.unscaledDeltaTime);
        }

        private void OnDestroy()
        {
            DisconnectBack();
            TimeControl?.ResetToNormal();
        }
    }
}
