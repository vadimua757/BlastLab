using System;
using BlastLab.Application;
using UnityEngine;

namespace BlastLab.Core
{
    /// <summary>Applies the app-wide part of <see cref="PlayerPreferences"/>: quality level and master volume.</summary>
    public static class PreferencesApplier
    {
        public const string HighQualityLevel = "PC";
        public const string LowQualityLevel = "Mobile";

        public static void ApplyGlobal(PlayerPreferences preferences)
        {
            if (preferences == null) throw new ArgumentNullException(nameof(preferences));

            var level = QualityIndex(preferences.HighQuality ? HighQualityLevel : LowQualityLevel);
            if (level >= 0 && level != QualitySettings.GetQualityLevel()) QualitySettings.SetQualityLevel(level, true);
            AudioListener.volume = preferences.Volume;
        }

        /// <summary>First-start settings: keep the quality level the platform starts with (Mobile on phones).</summary>
        public static PlayerPreferences PlatformDefaults() =>
            new PlayerPreferences(highQuality: QualitySettings.GetQualityLevel() == QualityIndex(HighQualityLevel));

        /// <summary>Index of the named quality level, or -1 if the project has no such level.</summary>
        public static int QualityIndex(string name)
        {
            var names = QualitySettings.names;
            for (var i = 0; i < names.Length; i++)
                if (string.Equals(names[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
    }
}
