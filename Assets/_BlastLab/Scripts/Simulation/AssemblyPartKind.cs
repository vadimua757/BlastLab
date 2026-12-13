namespace BlastLab.Simulation
{
    /// <summary>How a part of a multi-part object (<see cref="AssemblyDamageModel"/>) goes when it runs out of integrity.</summary>
    public enum AssemblyPartKind
    {
        /// <summary>Comes off whole (wheel, door, hood) and flies as one or a few pool pieces.</summary>
        Detachable = 0,

        /// <summary>Breaks into small shards that vanish sooner (windows).</summary>
        Glass = 1,
    }
}
