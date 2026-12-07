using System;
using System.Collections.Generic;

namespace BlastLab.Domain
{
    /// <summary>
    /// The player's saved progress: challenge id → best record. Only completed attempts are stored; a new
    /// result replaces nothing that was better. Records of ids that are not in the current catalog are kept
    /// (a level may come back in a later version).
    /// </summary>
    public sealed class ChallengeProgressData
    {
        private readonly Dictionary<string, ChallengeRecord> records = new Dictionary<string, ChallengeRecord>(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, ChallengeRecord> Records => records;

        public int Count => records.Count;

        public bool TryGet(string challengeId, out ChallengeRecord record)
        {
            if (challengeId == null)
            {
                record = default;
                return false;
            }
            return records.TryGetValue(challengeId, out record);
        }

        /// <summary>Best stars on the challenge, 0 if never completed.</summary>
        public int BestStars(string challengeId) => TryGet(challengeId, out var record) ? record.BestStars : 0;

        /// <summary>Stores a record as is (used when loading). Replaces any record with the same id.</summary>
        public void Set(string challengeId, ChallengeRecord record)
        {
            if (string.IsNullOrEmpty(challengeId)) throw new ArgumentException("Challenge id is empty.", nameof(challengeId));
            records[challengeId] = record;
        }

        /// <summary>
        /// Adds a finished attempt. Failed attempts are ignored. Best stars and fewest charges improve independently.
        /// Returns true when the record changed (and should be saved).
        /// </summary>
        public bool Submit(string challengeId, ChallengeResult result)
        {
            if (string.IsNullOrEmpty(challengeId)) throw new ArgumentException("Challenge id is empty.", nameof(challengeId));
            if (!result.IsCompleted) return false;

            if (!records.TryGetValue(challengeId, out var old))
            {
                records[challengeId] = new ChallengeRecord(result.Stars, result.ChargesUsed);
                return true;
            }

            var stars = Math.Max(old.BestStars, result.Stars);
            var charges = Math.Min(old.FewestCharges, result.ChargesUsed);
            if (stars == old.BestStars && charges == old.FewestCharges) return false;
            records[challengeId] = new ChallengeRecord(stars, charges);
            return true;
        }
    }
}
