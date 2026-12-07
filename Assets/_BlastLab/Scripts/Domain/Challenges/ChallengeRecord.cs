using System;

namespace BlastLab.Domain
{
    /// <summary>
    /// The player's best on one challenge. Best stars and fewest charges are kept separately: each can come
    /// from a different attempt.
    /// </summary>
    public readonly struct ChallengeRecord
    {
        public ChallengeRecord(int bestStars, int fewestCharges)
        {
            if (bestStars < 0 || bestStars > StarRating.MaxStars) throw new ArgumentOutOfRangeException(nameof(bestStars));
            if (fewestCharges < 0) throw new ArgumentOutOfRangeException(nameof(fewestCharges));
            BestStars = bestStars;
            FewestCharges = fewestCharges;
        }

        public int BestStars { get; }
        public int FewestCharges { get; }

        public override string ToString() => $"{BestStars} star(s), {FewestCharges} charge(s)";
    }
}
