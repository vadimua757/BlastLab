namespace BlastLab.Simulation
{
    /// <summary>One change of a multi-part object. Part events carry the part index, stage events the new stage; else -1 / 0.</summary>
    public readonly struct AssemblyEvent
    {
        public AssemblyEvent(AssemblyEventKind kind, int partIndex, int stage)
        {
            Kind = kind;
            PartIndex = partIndex;
            Stage = stage;
        }

        public AssemblyEventKind Kind { get; }
        public int PartIndex { get; }
        public int Stage { get; }
    }
}
