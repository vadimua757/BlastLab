using System;

namespace BlastLab.Application
{
    /// <summary>
    /// Moves the game between top-level states and loads the matching scenes.
    /// MainMenu is the persistent shell scene; Sandbox is loaded additively on top of it and unloaded on return.
    /// The state changes only after the scene operation finishes, so there is never a frame without a camera.
    /// </summary>
    public sealed class GameFlow
    {
        private readonly ISceneLoader sceneLoader;
        private readonly string sandboxSceneName;

        public GameFlow(GameStateMachine states, ISceneLoader sceneLoader, string sandboxSceneName)
        {
            States = states ?? throw new ArgumentNullException(nameof(states));
            this.sceneLoader = sceneLoader ?? throw new ArgumentNullException(nameof(sceneLoader));
            if (string.IsNullOrEmpty(sandboxSceneName))
                throw new ArgumentException("Sandbox scene name is empty.", nameof(sandboxSceneName));
            this.sandboxSceneName = sandboxSceneName;
        }

        /// <summary>Current state and change notifications.</summary>
        public GameStateMachine States { get; }

        /// <summary>True while a scene is loading or unloading. Requests made meanwhile are ignored.</summary>
        public bool IsBusy { get; private set; }

        /// <summary>Enters the main menu at startup. The MainMenu scene is already loaded.</summary>
        public void Start() => States.ChangeTo(GameState.MainMenu);

        /// <summary>Loads Sandbox, then switches to <see cref="GameState.Sandbox"/>. Returns false if not allowed now.</summary>
        public bool TryEnterSandbox()
        {
            if (IsBusy || States.Current != GameState.MainMenu)
                return false;

            IsBusy = true;
            sceneLoader.LoadAdditive(sandboxSceneName, () =>
            {
                IsBusy = false;
                States.ChangeTo(GameState.Sandbox);
            });
            return true;
        }

        /// <summary>Unloads Sandbox, then switches to <see cref="GameState.MainMenu"/>. Returns false if not allowed now.</summary>
        public bool TryReturnToMainMenu()
        {
            if (IsBusy || States.Current != GameState.Sandbox)
                return false;

            IsBusy = true;
            sceneLoader.Unload(sandboxSceneName, () =>
            {
                IsBusy = false;
                States.ChangeTo(GameState.MainMenu);
            });
            return true;
        }

        /// <summary>Handlers asked before the flow itself (open windows of the loaded scene), newest first.</summary>
        public BackStack Back { get; } = new BackStack();

        /// <summary>
        /// Handles the Android back button (Escape). Returns true when consumed: while a scene is loading it is ignored,
        /// an open window of the scene (<see cref="Back"/>) closes first, otherwise in Sandbox it goes back to the menu.
        /// Returns false in the main menu; the caller then quits the app.
        /// </summary>
        public bool HandleBack()
        {
            if (IsBusy) return true;
            if (Back.TryHandle()) return true;
            return States.Current == GameState.Sandbox && TryReturnToMainMenu();
        }
    }
}
