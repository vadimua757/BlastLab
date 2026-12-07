using System;

namespace BlastLab.Infrastructure
{
    /// <summary>JSON shape of one level's best result in the challenge progress file.</summary>
    [Serializable]
    public sealed class ChallengeRecordDto
    {
        public string id;
        public int bestStars;
        public int fewestCharges;
    }
}
