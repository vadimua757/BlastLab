using System;

namespace BlastLab.Domain
{
    /// <summary>Outcome of one finished attempt: won or lost, how many charges it took and the stars earned.</summary>
    public readonly struct ChallengeResult
    {
        public ChallengeResult(ChallengeStatus status, int chargesUsed, int stars)
        {
            if (chargesUsed < 0) throw new ArgumentOutOfRangeException(nameof(chargesUsed));
            if (stars < 0 || stars > StarRating.MaxStars) throw new ArgumentOutOfRangeException(nameof(stars));
            if (status != ChallengeStatus.Completed && stars != 0)
                throw new ArgumentException("Only a completed attempt earns stars.", nameof(stars));

            Status = status;
            ChargesUsed = chargesUsed;
            Stars = stars;
        }

        public ChallengeStatus Status { get; }
        public int ChargesUsed { get; }

        /// <summary>0 when not completed, otherwise 1–3.</summary>
        public int Stars { get; }

        public bool IsCompleted => Status == ChallengeStatus.Completed;

        /// <summary>Result with the stars given by <see cref="StarRating"/>.</summary>
        public static ChallengeResult For(ChallengeSpec spec, ChallengeStatus status, int chargesUsed) =>
            new ChallengeResult(status, chargesUsed, StarRating.Rate(spec, status, chargesUsed));

        public override string ToString() => $"{Status}, {ChargesUsed} charge(s), {Stars} star(s)";
    }
}
