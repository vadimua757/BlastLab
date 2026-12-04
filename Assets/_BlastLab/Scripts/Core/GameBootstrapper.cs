using BlastLab.Application;
using BlastLab.Domain;
using BlastLab.Infrastructure;
using BlastLab.Presentation;
using UnityEngine;

namespace BlastLab.Core
{
    /// <summary>
    /// Composition root in the MainMenu scene, which stays loaded for the whole session (Sandbox is loaded on top).
    /// Applies <see cref="AppSettings"/>, creates <see cref="GameFlow"/> and hands it to the views. No Singletons.
    /// </summary>
    public sealed class GameBootstrapper : MonoBehaviour
    {
        [SerializeField] private AppSettings settings;
        [SerializeField] private ShellView shellView;
        [SerializeField] private SettingsPanelView settingsPanel;

        /// <summary>Game flow created on Awake. Passed explicitly to systems that need it.</summary>
        public GameFlow Flow { get; private set; }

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
            shellView.Initialize(Flow);
            Flow.Start();
            Debug.Log($"{AppInfo.ProductName} bootstrapped.");
        }
    }
}
