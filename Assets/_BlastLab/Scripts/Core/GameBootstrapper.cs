using BlastLab.Application;
using BlastLab.Domain;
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

        /// <summary>Game flow created on Awake. Passed explicitly to systems that need it.</summary>
        public GameFlow Flow { get; private set; }

        private void Awake()
        {
            if (settings == null || shellView == null)
            {
                Debug.LogError("GameBootstrapper: AppSettings or ShellView is not assigned.", this);
                enabled = false;
                return;
            }

            // Full name: inside BlastLab.* the short name "Application" means the BlastLab.Application namespace.
            UnityEngine.Application.targetFrameRate = settings.TargetFrameRate;

            var states = new GameStateMachine();
            states.StateChanged += (from, to) => Debug.Log($"GameState: {from} -> {to}");

            Flow = new GameFlow(states, new SceneLoader(), settings.SandboxSceneName);
            shellView.Initialize(Flow);
            Flow.Start();
            Debug.Log($"{AppInfo.ProductName} bootstrapped.");
        }
    }
}
