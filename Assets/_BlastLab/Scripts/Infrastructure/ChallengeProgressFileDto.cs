using System;
using System.Collections.Generic;

namespace BlastLab.Infrastructure
{
    /// <summary>JSON shape of the challenge progress file.</summary>
    [Serializable]
    public sealed class ChallengeProgressFileDto
    {
        public int formatVersion;
        public List<ChallengeRecordDto> levels = new List<ChallengeRecordDto>();
    }
}
