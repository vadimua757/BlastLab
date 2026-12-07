using System;

namespace BlastLab.Application
{
    /// <summary>
    /// Minimal top-level state machine. Plain C# (no MonoBehaviour), created by the composition root (Core) and driven by <see cref="GameFlow"/>.
    /// Allowed transitions: None → MainMenu, MainMenu ↔ Sandbox, MainMenu ↔ ChallengeSelect ↔ Challenge.
    /// Does not load scenes itself.
    /// </summary>
    public sealed class GameStateMachine
    {
        /// <summary>Current state. Starts as <see cref="GameState.None"/>.</summary>
        public GameState Current { get; private set; } = GameState.None;

        /// <summary>Raised after a successful transition: (previous, new).</summary>
        public event Action<GameState, GameState> StateChanged;

        /// <summary>Returns true if a transition from <see cref="Current"/> to <paramref name="next"/> is allowed.</summary>
        public bool CanChangeTo(GameState next)
        {
            switch (Current)
            {
                case GameState.None: return next == GameState.MainMenu;
                case GameState.MainMenu: return next == GameState.Sandbox || next == GameState.ChallengeSelect;
                case GameState.Sandbox: return next == GameState.MainMenu;
                case GameState.ChallengeSelect: return next == GameState.MainMenu || next == GameState.Challenge;
                case GameState.Challenge: return next == GameState.ChallengeSelect;
                default: return false;
            }
        }

        /// <summary>Switches state. Throws <see cref="InvalidOperationException"/> if the transition is not allowed.</summary>
        public void ChangeTo(GameState next)
        {
            if (!CanChangeTo(next))
                throw new InvalidOperationException($"Invalid state transition {Current} -> {next}.");

            var previous = Current;
            Current = next;
            StateChanged?.Invoke(previous, next);
        }
    }
}
