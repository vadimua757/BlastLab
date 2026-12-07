using BlastLab.Application;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// UI of the persistent MainMenu scene: the menu screen, the challenge level list, the HUD shown over a loaded
    /// level (Back) and the Android back button. Shows the screen that matches the current <see cref="GameState"/>.
    /// Initialized by the composition root.
    /// </summary>
    public sealed class ShellView : MonoBehaviour
    {
        [SerializeField] private GameObject menuScreen;
        [Tooltip("Optional fade of the menu screen (UI kit). Without it the screen is simply switched on and off.")]
        [SerializeField] private ScreenTransition menuTransition;
        [SerializeField] private GameObject sandboxHud;
        [SerializeField] private Camera menuCamera;
        [SerializeField] private Button playButton;
        [Tooltip("Main menu → challenge level list. Optional: without it there is no way into challenges.")]
        [SerializeField] private Button challengesButton;
        [Tooltip("The challenge level list screen (fade in/out).")]
        [SerializeField] private ScreenTransition challengeSelectScreen;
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
            if (challengesButton != null) challengesButton.onClick.AddListener(OnChallengesClicked);
            if (challengeSelectScreen != null) challengeSelectScreen.Snap(false);
            Show(flow.States.Current);
        }

        private void OnDestroy()
        {
            if (flow == null) return;
            flow.States.StateChanged -= OnStateChanged;
            playButton.onClick.RemoveListener(OnPlayClicked);
            backButton.onClick.RemoveListener(OnBackClicked);
            if (challengesButton != null) challengesButton.onClick.RemoveListener(OnChallengesClicked);
        }

        /// <summary>False (no valid challenge catalog) greys the Challenges button out.</summary>
        public void SetChallengesAvailable(bool available)
        {
            if (challengesButton != null) challengesButton.interactable = available;
        }

        public bool AreChallengesAvailable => challengesButton != null && challengesButton.interactable;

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

        private void OnChallengesClicked() => flow.TryOpenChallengeSelect();

        // The HUD Back button: a challenge level returns to the level list, the free sandbox to the menu.
        private void OnBackClicked()
        {
            if (flow.States.Current == GameState.Challenge) flow.TryReturnToChallengeSelect();
            else flow.TryReturnToMainMenu();
        }

        private void OnStateChanged(GameState from, GameState to) => Show(to);

        private void Show(GameState state)
        {
            // A level (free sandbox or challenge) is the Sandbox scene with its own camera and AudioListener.
            var inLevel = state == GameState.Sandbox || state == GameState.Challenge;
            var inList = state == GameState.ChallengeSelect;

            if (menuTransition == null) menuScreen.SetActive(!inLevel && !inList);
            else if (inLevel) menuTransition.Snap(false);
            else if (inList) menuTransition.Hide();
            else menuTransition.Show();

            if (challengeSelectScreen != null)
            {
                if (inList) challengeSelectScreen.Show();
                else if (inLevel) challengeSelectScreen.Snap(false);
                else challengeSelectScreen.Hide();
            }

            sandboxHud.SetActive(inLevel);
            // The menu camera object only serves the menu and the level list.
            menuCamera.gameObject.SetActive(!inLevel);
        }
    }
}
