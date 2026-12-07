using System;

namespace BlastLab.Domain
{
    /// <summary>
    /// Stars for a finished attempt, by the number of charges used: 1 star for completing the challenge,
    /// 2 for completing with at most <see cref="ChallengeSpec.TwoStarCharges"/>, 3 for at most
    /// <see cref="ChallengeSpec.ThreeStarCharges"/>. An attempt that is not completed earns 0.
    /// </summary>
    public static class StarRating
    {
        public const int MaxStars = 3;

        public static int Rate(ChallengeSpec spec, ChallengeStatus status, int chargesUsed)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            if (chargesUsed < 0) throw new ArgumentOutOfRangeException(nameof(chargesUsed), "Cannot be negative.");
            if (status != ChallengeStatus.Completed) return 0;
            if (chargesUsed <= spec.ThreeStarCharges) return 3;
            if (chargesUsed <= spec.TwoStarCharges) return 2;
            return 1;
        }
    }
}
