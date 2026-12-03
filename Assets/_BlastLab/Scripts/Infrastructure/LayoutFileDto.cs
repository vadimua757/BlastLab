using System;
using System.Collections.Generic;

namespace BlastLab.Infrastructure
{
    /// <summary>JSON shape of a saved layout (JsonUtility needs public fields). Change only together with a new version.</summary>
    [Serializable]
    public sealed class LayoutFileDto
    {
        public int formatVersion;
        public string savedAtUtc;
        public List<PlacedObjectDto> objects = new List<PlacedObjectDto>();
    }
}
