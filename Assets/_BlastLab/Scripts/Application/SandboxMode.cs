namespace BlastLab.Application
{
    /// <summary>What the player is doing in the sandbox.</summary>
    public enum SandboxMode
    {
        /// <summary>Placing, moving and deleting objects.</summary>
        Build = 0,

        /// <summary>Editing is locked; charges are triggered here (TASK 007).</summary>
        Launch = 1,
    }
}
