using System;
using BlastLab.Application;
using BlastLab.Domain;
using BlastLab.Infrastructure;
using BlastLab.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BlastLab.Core
{
    /// <summary>
    /// Composition root in the MainMenu scene, which stays loaded for the whole session (Sandbox is loaded on top).
    /// Applies <see cref="AppSettings"/>, creates <see cref="GameFlow"/> and hands it to the views. Owns the one
    /// <see cref="ChallengeProgressService"/> of the app session and starts challenge levels in the loaded Sandbox.
    /// No Singletons.
    /// </summary>
    public sealed class GameBootstrapper : MonoBehaviour
    {
        [SerializeField] private AppSettings settings;
        [SerializeField] private ShellView shellView;
        [SerializeField] private SettingsPanelView settingsPanel;
        [Header("Challenges")]
        [SerializeField] private ChallengeCatalogConfig challengeCatalog;
        [SerializeField] private ChallengeSelectView challengeSelect;

        private ChallengeCatalog challenges;

        /// <summary>Game flow created on Awake. Passed explicitly to systems that need it.</summary>
        public GameFlow Flow { get; private set; }

        /// <summary>Saved challenge progress; null when the challenge catalog is missing or invalid.</summary>
        public ChallengeProgressService ChallengeProgress { get; private set; }

        private void Awake()
        {
            if (settings == null || shellView == null || settingsPanel == null)
            {
                Debug.LogError("GameBootstrapper: AppSettings, ShellView or SettingsPanelView is not assigned.", this);
                enabled = false;
                return;
            }

            // Full name: inside BlastLab.* the short name "Application" means the BlastLab.Application namespace.
            UnityEngine.Application.targetFrameRate = settings.TargetFrameRate;

            // Player settings: applied before anything is shown, edited from the menu.
            var preferencesRepository = new JsonPreferencesRepository(SavePaths.PreferencesFile, PreferencesApplier.PlatformDefaults());
            var preferences = preferencesRepository.Load();
            PreferencesApplier.ApplyGlobal(preferences);
            settingsPanel.Initialize(preferencesRepository, preferences, PreferencesApplier.ApplyGlobal,
                UnityEngine.QualitySettings.names, PreferencesApplier.ResolveQuality);

            var states = new GameStateMachine();
            states.StateChanged += (from, to) => Debug.Log($"GameState: {from} -> {to}");

            Flow = new GameFlow(states, new SceneLoader(), settings.SandboxSceneName);
            states.StateChanged += OnStateChanged;
            shellView.Initialize(Flow);
            InitializeChallenges();
            Flow.Start();
            Debug.Log($"{AppInfo.ProductName} bootstrapped.");
        }

        // An invalid level catalog must not break the rest of the game: challenges are then just unavailable.
        private void InitializeChallenges()
        {
            if (challengeCatalog == null || challengeSelect == null)
            {
                Debug.LogError("GameBootstrapper: challenge catalog or level list view is not assigned; challenges are off.", this);
                shellView.SetChallengesAvailable(false);
                return;
            }
            try
            {
                challenges = challengeCatalog.BuildCatalog();
            }
            catch (Exception e)
            {
                Debug.LogError($"GameBootstrapper: invalid challenge catalog, challenges are off. {e.Message}", challengeCatalog);
                shellView.SetChallengesAvailable(false);
                return;
            }

            ChallengeProgress = new ChallengeProgressService(new JsonChallengeProgressRepository(SavePaths.ChallengeProgressFile), challenges);
            challengeSelect.Initialize(Flow, challengeCatalog, ChallengeProgress);
            shellView.SetChallengesAvailable(true);
        }

        private void OnDestroy()
        {
            if (Flow != null) Flow.States.StateChanged -= OnStateChanged;
        }

        /// <summary>
        /// Hands the game flow's back stack to the Sandbox composition root once the scene is loaded and, for a
        /// challenge, starts the requested level there. Only the root objects of that one scene are checked, once per
        /// load (no scene-wide search).
        /// </summary>
        private void OnStateChanged(GameState from, GameState to)
        {
            if (to != GameState.Sandbox && to != GameState.Challenge) return;
            var scene = SceneManager.GetSceneByName(settings.SandboxSceneName);
            if (!scene.IsValid() || !scene.isLoaded) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent<SandboxBootstrapper>(out var sandbox)) continue;
                sandbox.ConnectBack(Flow.Back);
                if (to == GameState.Challenge) StartChallenge(sandbox);
                return;
            }
            Debug.LogWarning("GameBootstrapper: no SandboxBootstrapper at the root of the Sandbox scene; back button goes to the flow only.", this);
            if (to == GameState.Challenge) Flow.TryReturnToChallengeSelect();
        }

        private void StartChallenge(SandboxBootstrapper sandbox)
        {
            if (ChallengeProgress == null || !sandbox.EnterChallenge(new ChallengeEntry(Flow, challengeCatalog, challenges,
                    ChallengeProgress, Flow.ActiveChallengeId)))
            {
                Debug.LogError($"GameBootstrapper: challenge '{Flow.ActiveChallengeId}' could not start; back to the level list.", this);
                Flow.TryReturnToChallengeSelect();
            }
        }
    }
}
