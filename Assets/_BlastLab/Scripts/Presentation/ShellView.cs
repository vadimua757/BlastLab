using BlastLab.Application;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// UI of the persistent MainMenu scene: the menu screen, the Sandbox HUD and the Android back button.
    /// Shows the screen that matches the current <see cref="GameState"/>. Initialized by the composition root.
    /// </summary>
    public sealed class ShellView : MonoBehaviour
    {
        [SerializeField] private GameObject menuScreen;
        [Tooltip("Optional fade of the menu screen (UI kit). Without it the screen is simply switched on and off.")]
        [SerializeField] private ScreenTransition menuTransition;
        [SerializeField] private GameObject sandboxHud;
        [SerializeField] private Camera menuCamera;
        [SerializeField] private Button playButton;
        [SerializeField] private Button backButton;
        [SerializeField] private SettingsPanelView settingsPanel;

        private GameFlow flow;

        /// <summary>Connects the view to the game flow. Call once, before <see cref="GameFlow.Start"/>.</summary>
        public void Initialize(GameFlow gameFlow)
        {
            flow = gameFlow;
            flow.States.StateChanged += OnStateChanged;
            playButton.onClick.AddListener(OnPlayClicked);
            backButton.onClick.AddListener(OnBackClicked);
            Show(flow.States.Current);
        }

        private void OnDestroy()
        {
            if (flow == null) return;
            flow.States.StateChanged -= OnStateChanged;
            playButton.onClick.RemoveListener(OnPlayClicked);
            backButton.onClick.RemoveListener(OnBackClicked);
        }

        private void Update()
        {
            // On Android the system back button arrives as the Escape key.
            var keyboard = Keyboard.current;
            if (flow == null || keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;

            if (settingsPanel != null && settingsPanel.IsOpen)
            {
                settingsPanel.Close();
                return;
            }

            if (!flow.HandleBack())
                UnityEngine.Application.Quit();
        }

        private void OnPlayClicked() => flow.TryEnterSandbox();

        private void OnBackClicked() => flow.TryReturnToMainMenu();

        private void OnStateChanged(GameState from, GameState to) => Show(to);

        private void Show(GameState state)
        {
            var inSandbox = state == GameState.Sandbox;
            if (menuTransition == null) menuScreen.SetActive(!inSandbox);
            else if (inSandbox) menuTransition.Snap(false);
            else menuTransition.Show();
            sandboxHud.SetActive(inSandbox);
            // Sandbox has its own camera and AudioListener; the menu camera object only serves the menu.
            menuCamera.gameObject.SetActive(!inSandbox);
        }
    }
}
