using System;
using System.Collections.Generic;

namespace BlastLab.Domain
{
    /// <summary>
    /// The challenge levels in play order. Ids are unique. The first level is always open; each next one opens
    /// once the previous level has at least one star.
    /// </summary>
    public sealed class ChallengeCatalog
    {
        private readonly List<ChallengeSpec> levels = new List<ChallengeSpec>();

        public ChallengeCatalog(IEnumerable<ChallengeSpec> specs)
        {
            if (specs == null) throw new ArgumentNullException(nameof(specs));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var spec in specs)
            {
                if (spec == null) throw new ArgumentException("Challenge catalog contains an empty entry.", nameof(specs));
                if (!ids.Add(spec.Id)) throw new ArgumentException($"Duplicate challenge id '{spec.Id}'.", nameof(specs));
                levels.Add(spec);
            }
            if (levels.Count == 0) throw new ArgumentException("Challenge catalog is empty.", nameof(specs));
        }

        public int Count => levels.Count;

        public ChallengeSpec this[int index] => levels[index];

        public IReadOnlyList<ChallengeSpec> All => levels;

        /// <summary>Play-order index of the level, or -1.</summary>
        public int IndexOf(string challengeId)
        {
            for (var i = 0; i < levels.Count; i++)
                if (string.Equals(levels[i].Id, challengeId, StringComparison.Ordinal)) return i;
            return -1;
        }

        /// <summary>Level 0 is always open; level N needs at least 1 star on level N - 1. Out of range = false.</summary>
        public bool IsUnlocked(int index, ChallengeProgressData progress)
        {
            if (index < 0 || index >= levels.Count) return false;
            if (index == 0) return true;
            return progress != null && progress.BestStars(levels[index - 1].Id) >= 1;
        }
    }
}
