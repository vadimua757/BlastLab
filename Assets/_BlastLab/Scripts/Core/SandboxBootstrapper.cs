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
    /// from the configs and hands them to the views. Everything is wired explicitly here. The scene starts as the
    /// free sandbox; the shell turns it into a challenge level with <see cref="EnterChallenge"/>.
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
        [Tooltip("Splinter particles of breaks and strong hits (TASK 015). Optional: empty = no splinters.")]
        [SerializeField] private SplinterBurstView splinters;
        [Tooltip("Splinter budgets for the splinter view.")]
        [SerializeField] private VfxSettings vfxSettings;
        [SerializeField] private CameraRigController cameraRig;
        [SerializeField] private SaveLoadPanelView saveLoadPanel;
        [SerializeField] private PerformanceOverlayView performanceOverlay;
        [Header("Challenges")]
        [SerializeField] private ChallengeSettings challengeSettings;
        [SerializeField] private ChallengeHudView challengeHud;
        [SerializeField] private ChallengeResultView challengeResult;
        [Tooltip("The scene's sun: level framing keeps it behind the camera, so the structure is seen from its lit side.")]
        [SerializeField] private Light sun;

        /// <summary>The sandbox editing service, created on Awake.</summary>
        public SandboxBuilder Builder { get; private set; }

        /// <summary>Save slots for the layout, created on Awake.</summary>
        public LayoutSaveService Saves { get; private set; }

        /// <summary>Slow motion and pause, created on Awake.</summary>
        public TimeController TimeControl { get; private set; }

        /// <summary>The challenge being played; null in the free sandbox.</summary>
        public ChallengeRunner Challenge { get; private set; }

        private AutoQualityController autoQuality;
        private BackStack backStack;
        private ChallengeEntry challengeEntry;
        private float challengeSampleTime;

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
            if (splinters != null)
            {
                if (vfxSettings != null) splinters.Initialize(sandboxView, Builder, materialKinds, vfxSettings);
                else Debug.LogWarning("SandboxBootstrapper: VFX settings are not assigned; no splinters.", this);
            }

            // Settings are changed only in the main menu, so reading them on scene load is enough.
            var preferencesRepository = new JsonPreferencesRepository(SavePaths.PreferencesFile, PreferencesApplier.PlatformDefaults());
            var preferences = preferencesRepository.Load();
            blastEffects.SetHapticsEnabled(preferences.Haptics);
            cameraRig.Sensitivity = preferences.CameraSensitivity;

            Saves = new LayoutSaveService(Builder, new JsonLayoutRepository(SavePaths.LayoutFolder, SavePaths.LayoutSlots));
            saveLoadPanel.Initialize(Saves, Builder);
            performanceOverlay.Initialize(Builder, sandboxView, blastController, debrisPool, splinters); // hides itself in release builds

            // Free sandbox until the shell calls EnterChallenge.
            if (challengeHud != null) challengeHud.gameObject.SetActive(false);
            if (challengeResult != null) challengeResult.Hide(instant: true);

            // Auto quality steps down on phones that cannot keep the frame rate; desktop and manual choices stay as set.
            if (preferences.IsAutoQuality && UnityEngine.Application.isMobilePlatform)
            {
                var targetFps = UnityEngine.Application.targetFrameRate > 0 ? UnityEngine.Application.targetFrameRate : 60;
                autoQuality = new AutoQualityController(preferencesRepository, new AutoQualityPolicy(targetFps), () => performanceOverlay.IsRunning);
            }
        }

        /// <summary>
        /// Turns this scene into a challenge level and loads <see cref="ChallengeEntry.ChallengeId"/>: no saves, no
        /// benchmark, no debug tap-to-break; the level HUD and result window take over. Once per scene load.
        /// Returns false (and logs) when the level cannot start; the caller then returns to the level list.
        /// </summary>
        public bool EnterChallenge(ChallengeEntry entry)
        {
            if (entry == null || Builder == null || Challenge != null) return false;
            if (challengeSettings == null || challengeHud == null || challengeResult == null)
            {
                Debug.LogError("SandboxBootstrapper: challenge settings, HUD or result window is not assigned.", this);
                return false;
            }

            challengeEntry = entry;
            saveLoadPanel.SetAvailable(false);
            performanceOverlay.SetBenchAvailable(false);
            launchTap.SetDebugBreakAllowed(false);

            Challenge = new ChallengeRunner(Builder, entry.Catalog, entry.Progress, challengeSettings.CreateSettleDetector);
            Challenge.LevelLoaded += OnLevelLoaded;
            Challenge.Finished += OnChallengeFinished;
            Builder.ModeChanged += OnChallengeModeChanged;
            sandboxView.BlockBroken += OnBlockBroken;
            blastController.ChargeDetonated += OnChargeDetonated;
            challengeHud.RetryClicked += OnRetry;
            challengeResult.NextClicked += OnNext;
            challengeResult.RetryClicked += OnRetry;
            challengeResult.MenuClicked += OnMenu;
            challengeResult.Hide(instant: true);
            challengeHud.gameObject.SetActive(true);

            if (Challenge.TryLoad(entry.ChallengeId, out var error)) return true;
            Debug.LogError($"SandboxBootstrapper: {error}", this);
            return false;
        }

        private void OnLevelLoaded(ChallengeSpec spec)
        {
            var name = challengeEntry.Config.TryGetConfig(spec.Id, out var config) ? config.DisplayName : spec.Id;
            challengeHud.Bind(Challenge.Session, name);
            challengeResult.Hide(instant: true);
            TimeControl.ResetToNormal();
            challengeSampleTime = 0f;
            FrameLevel();
            challengeEntry.Flow.SetActiveChallenge(spec.Id);
        }

        /// <summary>
        /// Frames the start structure (the default view is made for the whole free-sandbox area): from the sun-lit side,
        /// inside the part of the screen the HUD, catalog, tools and dev overlay leave free.
        /// </summary>
        private void FrameLevel()
        {
            if (!sandboxView.TryGetLayoutBounds(out var bounds)) return;
            var sunForward = sun != null ? sun.transform.forward : Vector3.down;
            var yaw = OrbitFraming.YawWithLightBehind(sunForward, challengeSettings.CameraYawFromSun);
            var free = UiViewport.Free(buildPanel.CatalogRect, buildPanel.ToolsRect, (RectTransform)challengeHud.transform,
                (RectTransform)performanceOverlay.transform);
            cameraRig.FrameBounds(bounds, challengeSettings.CameraFramingMargin, yaw, free);
        }

        private void OnChallengeFinished(ChallengeResult result, bool improved)
        {
            if (Challenge.LastSaveError != null) Debug.LogWarning($"SandboxBootstrapper: progress not saved: {Challenge.LastSaveError}", this);
            challengeResult.Show(result, improved, Challenge.HasNext, challengeSettings.ResultDelaySeconds);
        }

        // Back to build (Build button, Retry, Next): a result that is up or still waiting no longer applies.
        private void OnChallengeModeChanged(SandboxMode mode)
        {
            if (mode == SandboxMode.Build && challengeResult.IsShown) challengeResult.Hide(instant: false);
        }

        private void OnBlockBroken(int instanceId) => Challenge.NotifyBlockBroken(instanceId);

        private void OnChargeDetonated(int instanceId, Vector3 center, int powerLevel, BlastProfile profile) =>
            Challenge.NotifyChargeDetonated(instanceId);

        private void OnRetry()
        {
            challengeResult.Hide(instant: false);
            Challenge.Retry();
        }

        // A next level that cannot start must not leave the player in a half-loaded level: back to the level list,
        // like the shell does when the first level fails.
        private void OnNext()
        {
            if (Challenge.TryLoadNext(out var error)) return;
            Debug.LogError($"SandboxBootstrapper: {error} Back to the level list.", this);
            challengeResult.Hide(instant: true);
            challengeEntry.Flow.TryReturnToChallengeSelect();
        }

        private void OnMenu() => challengeEntry.Flow.TryReturnToChallengeSelect();

        private void Update()
        {
            autoQuality?.Tick(Time.unscaledDeltaTime);
            TickChallenge();
        }

        // The scene is sampled every few frames of game time (paused = no time passes): fastest block or debris piece.
        private void TickChallenge()
        {
            var session = Challenge?.Session;
            if (session == null || !session.IsAttemptActive)
            {
                challengeSampleTime = 0f;
                return;
            }
            challengeSampleTime += Time.deltaTime;
            if (challengeSampleTime < challengeSettings.SampleInterval) return;
            var speedSqr = Mathf.Max(sandboxView.MaxAwakeBlockSpeedSqr(), debrisPool.MaxActiveSpeedSqr());
            Challenge.Tick(challengeSampleTime, Mathf.Sqrt(speedSqr), blastController.HasPendingDetonations);
            challengeSampleTime = 0f;
        }

        private void OnDestroy()
        {
            DisconnectBack();
            TimeControl?.ResetToNormal();
            if (Challenge == null) return;
            Challenge.LevelLoaded -= OnLevelLoaded;
            Challenge.Finished -= OnChallengeFinished;
            Builder.ModeChanged -= OnChallengeModeChanged;
            Challenge.Dispose();
            if (sandboxView != null) sandboxView.BlockBroken -= OnBlockBroken;
            if (blastController != null) blastController.ChargeDetonated -= OnChargeDetonated;
            if (challengeHud != null) challengeHud.RetryClicked -= OnRetry;
            if (challengeResult != null)
            {
                challengeResult.NextClicked -= OnNext;
                challengeResult.RetryClicked -= OnRetry;
                challengeResult.MenuClicked -= OnMenu;
            }
        }
    }
}
