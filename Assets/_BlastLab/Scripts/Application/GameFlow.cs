using System;

namespace BlastLab.Application
{
    /// <summary>
    /// Moves the game between top-level states and loads the matching scenes.
    /// MainMenu is the persistent shell scene (the challenge level list is a screen of it); Sandbox is loaded additively
    /// on top of it for the free sandbox and for challenge levels, and unloaded on return.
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

        /// <summary>The challenge requested by <see cref="TryEnterChallenge"/>; null outside a challenge.</summary>
        public string ActiveChallengeId { get; private set; }

        /// <summary>Main menu → challenge level list (a screen of the shell, no scene load). Returns false if not allowed now.</summary>
        public bool TryOpenChallengeSelect()
        {
            if (IsBusy || States.Current != GameState.MainMenu) return false;
            States.ChangeTo(GameState.ChallengeSelect);
            return true;
        }

        /// <summary>Challenge level list → main menu. Returns false if not allowed now.</summary>
        public bool TryCloseChallengeSelect()
        {
            if (IsBusy || States.Current != GameState.ChallengeSelect) return false;
            States.ChangeTo(GameState.MainMenu);
            return true;
        }

        /// <summary>
        /// Remembers <paramref name="challengeId"/> as <see cref="ActiveChallengeId"/>, loads Sandbox, then switches to
        /// <see cref="GameState.Challenge"/> (the composition root then starts the level). Returns false if not allowed now.
        /// </summary>
        public bool TryEnterChallenge(string challengeId)
        {
            if (IsBusy || States.Current != GameState.ChallengeSelect || string.IsNullOrEmpty(challengeId))
                return false;

            IsBusy = true;
            ActiveChallengeId = challengeId;
            sceneLoader.LoadAdditive(sandboxSceneName, () =>
            {
                IsBusy = false;
                States.ChangeTo(GameState.Challenge);
            });
            return true;
        }

        /// <summary>
        /// The level changed inside the loaded Sandbox scene ("Next" on the result screen): keeps
        /// <see cref="ActiveChallengeId"/> accurate. Only in <see cref="GameState.Challenge"/> and not while a scene
        /// is loading; returns false otherwise or for an empty id.
        /// </summary>
        public bool SetActiveChallenge(string challengeId)
        {
            if (IsBusy || States.Current != GameState.Challenge || string.IsNullOrEmpty(challengeId)) return false;
            ActiveChallengeId = challengeId;
            return true;
        }

        /// <summary>Unloads Sandbox, then switches back to <see cref="GameState.ChallengeSelect"/>. Returns false if not allowed now.</summary>
        public bool TryReturnToChallengeSelect()
        {
            if (IsBusy || States.Current != GameState.Challenge)
                return false;

            IsBusy = true;
            sceneLoader.Unload(sandboxSceneName, () =>
            {
                IsBusy = false;
                ActiveChallengeId = null;
                States.ChangeTo(GameState.ChallengeSelect);
            });
            return true;
        }

        /// <summary>Handlers asked before the flow itself (open windows of the loaded scene), newest first.</summary>
        public BackStack Back { get; } = new BackStack();

        /// <summary>
        /// Handles the Android back button (Escape). Returns true when consumed: while a scene is loading it is ignored,
        /// an open window of the scene (<see cref="Back"/>) closes first, otherwise it goes one level up: Sandbox → menu,
        /// challenge level → level list, level list → menu. Returns false in the main menu; the caller then quits the app.
        /// </summary>
        public bool HandleBack()
        {
            if (IsBusy) return true;
            if (Back.TryHandle()) return true;
            switch (States.Current)
            {
                case GameState.Sandbox: return TryReturnToMainMenu();
                case GameState.Challenge: return TryReturnToChallengeSelect();
                case GameState.ChallengeSelect: return TryCloseChallengeSelect();
                default: return false;
            }
        }
    }
}
