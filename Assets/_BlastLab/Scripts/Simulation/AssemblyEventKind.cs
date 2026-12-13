namespace BlastLab.Simulation
{
    /// <summary>What happened to a multi-part object during one damage call (see <see cref="AssemblyDamageModel"/>).</summary>
    public enum AssemblyEventKind
    {
        /// <summary>A glass part broke into shards. <see cref="AssemblyEvent.PartIndex"/> is set.</summary>
        GlassShattered = 0,

        /// <summary>A detachable part came off. <see cref="AssemblyEvent.PartIndex"/> is set.</summary>
        PartDetached = 1,

        /// <summary>The body reached a new damage stage (dents). <see cref="AssemblyEvent.Stage"/> is set.</summary>
        BodyStageChanged = 2,

        /// <summary>The body ran out of integrity: the whole object breaks. Always the last event, at most once.</summary>
        BodyBroken = 3,
    }
}
