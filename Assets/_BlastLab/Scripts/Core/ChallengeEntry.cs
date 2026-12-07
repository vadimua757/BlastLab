using System;
using BlastLab.Application;
using BlastLab.Domain;
using BlastLab.Presentation;

namespace BlastLab.Core
{
    /// <summary>
    /// What the shell hands to the Sandbox scene when a challenge level starts: the game flow, the level catalog
    /// (config for names, Domain catalog for rules), the one progress service of the app session and the level id.
    /// </summary>
    public sealed class ChallengeEntry
    {
        public ChallengeEntry(GameFlow flow, ChallengeCatalogConfig config, ChallengeCatalog catalog,
            ChallengeProgressService progress, string challengeId)
        {
            Flow = flow ?? throw new ArgumentNullException(nameof(flow));
            Config = config ?? throw new ArgumentNullException(nameof(config));
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Progress = progress ?? throw new ArgumentNullException(nameof(progress));
            if (string.IsNullOrEmpty(challengeId)) throw new ArgumentException("Challenge id is empty.", nameof(challengeId));
            ChallengeId = challengeId;
        }

        public GameFlow Flow { get; }
        public ChallengeCatalogConfig Config { get; }
        public ChallengeCatalog Catalog { get; }
        public ChallengeProgressService Progress { get; }

        /// <summary>The level to start with.</summary>
        public string ChallengeId { get; }
    }
}
