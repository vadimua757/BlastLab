using System;

namespace BlastLab.Infrastructure
{
    /// <summary>One placed object in the save file.</summary>
    [Serializable]
    public sealed class PlacedObjectDto
    {
        public int instanceId;
        public string objectId;
        public int x;
        public int y;
        public int z;
        public int rotation;
        public bool isTarget;
    }
}
