namespace BlastLab.Application
{
    /// <summary>Loads and saves <see cref="PlayerPreferences"/>. Missing or damaged data gives the defaults.</summary>
    public interface IPreferencesRepository
    {
        PlayerPreferences Load();

        bool TrySave(PlayerPreferences preferences, out string error);
    }
}
