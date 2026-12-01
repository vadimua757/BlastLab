namespace BlastLab.Application
{
    /// <summary>Receives the game time settings. Implemented over UnityEngine.Time in Core; faked in tests.</summary>
    public interface ITimeTarget
    {
        /// <param name="timeScale">0 = paused, 1 = normal speed.</param>
        /// <param name="fixedDeltaTime">Physics step in seconds of game time (never 0).</param>
        void Apply(float timeScale, float fixedDeltaTime);
    }
}
