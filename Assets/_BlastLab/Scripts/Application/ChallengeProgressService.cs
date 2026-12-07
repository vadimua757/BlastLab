using System;
using BlastLab.Domain;

namespace BlastLab.Application
{
    /// <summary>
    /// The player's challenge progress for the whole app session: loaded once, updated with finished attempts and
    /// saved only when a record improves. Answers which levels are unlocked. One instance, shared by the menu and
    /// the level (created by the composition root).
    /// </summary>
    public sealed class ChallengeProgressService
    {
        private readonly IChallengeProgressRepository repository;

        public ChallengeProgressService(IChallengeProgressRepository repository, ChallengeCatalog catalog)
        {
            this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Data = repository.Load() ?? new ChallengeProgressData();
        }

        /// <summary>Raised after a record improved (stars or fewest charges).</summary>
        public event Action Changed;

        public ChallengeCatalog Catalog { get; }
        public ChallengeProgressData Data { get; }

        public bool IsUnlocked(int index) => Catalog.IsUnlocked(index, Data);

        public bool IsUnlocked(string challengeId) => IsUnlocked(Catalog.IndexOf(challengeId));

        public bool TryGet(string challengeId, out ChallengeRecord record) => Data.TryGet(challengeId, out record);

        public int BestStars(string challengeId) => Data.BestStars(challengeId);

        /// <summary>
        /// Adds a finished attempt. Returns true when the record improved; it is then saved. A failed write leaves the
        /// improvement in memory for this session and reports it in <paramref name="saveError"/> (null when saved or
        /// nothing to save).
        /// </summary>
        public bool Submit(string challengeId, ChallengeResult result, out string saveError)
        {
            saveError = null;
            if (!Data.Submit(challengeId, result)) return false;
            repository.TrySave(Data, out saveError);
            Changed?.Invoke();
            return true;
        }
    }
}
