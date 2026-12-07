namespace BlastLab.Application
{
    /// <summary>Where an attempt at a challenge is.</summary>
    public enum ChallengePhase
    {
        /// <summary>No level started yet.</summary>
        Idle = 0,

        /// <summary>Build mode: the player places charges.</summary>
        Planning = 1,

        /// <summary>Launched: waiting for the placed charges to go off.</summary>
        Running = 2,

        /// <summary>Every charge went off: waiting for the scene to come to rest.</summary>
        Settling = 3,

        /// <summary>Enough targets were knocked down.</summary>
        Completed = 4,

        /// <summary>The scene settled without enough targets down.</summary>
        Failed = 5,
    }
}
