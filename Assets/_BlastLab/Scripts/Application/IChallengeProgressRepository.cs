using BlastLab.Domain;

namespace BlastLab.Application
{
    /// <summary>Loads and saves the challenge progress. Missing or damaged data gives empty progress, never an exception.</summary>
    public interface IChallengeProgressRepository
    {
        ChallengeProgressData Load();

        /// <summary>Saves the progress. Returns false with a message if it failed.</summary>
        bool TrySave(ChallengeProgressData data, out string error);
    }
}
