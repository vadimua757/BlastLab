using System;

namespace BlastLab.Infrastructure
{
    /// <summary>Only the version, read first to decide whether a migration is needed.</summary>
    [Serializable]
    public sealed class VersionProbe
    {
        public int formatVersion;
    }
}
