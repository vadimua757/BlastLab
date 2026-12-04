using System;

namespace BlastLab.Infrastructure
{
    /// <summary>JSON shape of the player settings file.</summary>
    [Serializable]
    public sealed class PreferencesFileDto
    {
        public int formatVersion;
        public string quality;
        public string detectedQuality;
        public float volume;
        public bool haptics;
        public float cameraSensitivity;
    }
}
