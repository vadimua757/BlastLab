namespace BlastLab.Application
{
    /// <summary>Top-level application states.</summary>
    public enum GameState
    {
        /// <summary>Nothing started yet.</summary>
        None = 0,
        MainMenu = 1,
        Sandbox = 2,

        /// <summary>Choosing a challenge level (a screen of the menu shell; no scene is loaded).</summary>
        ChallengeSelect = 3,

        /// <summary>Playing a challenge level (the Sandbox scene with challenge rules).</summary>
        Challenge = 4,
    }
}
