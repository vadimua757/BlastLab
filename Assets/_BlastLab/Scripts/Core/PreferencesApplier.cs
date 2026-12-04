using System;
using BlastLab.Application;
using UnityEngine;

namespace BlastLab.Core
{
    /// <summary>Applies the app-wide part of <see cref="PlayerPreferences"/>: quality level and master volume.</summary>
    public static class PreferencesApplier
    {
        public const string MobileDefaultLevel = "Medium";
        public const string DesktopDefaultLevel = "PC";

        /// <summary>Level Auto starts from before it has measured anything on this device.</summary>
        public static string PlatformDefaultLevel => UnityEngine.Application.isMobilePlatform ? MobileDefaultLevel : DesktopDefaultLevel;

        public static void ApplyGlobal(PlayerPreferences preferences)
        {
            if (preferences == null) throw new ArgumentNullException(nameof(preferences));

            SetQualityLevel(ResolveQuality(preferences));
            AudioListener.volume = preferences.Volume;
        }

        /// <summary>Name of the level these preferences give in this build (Auto resolved).</summary>
        public static string ResolveQuality(PlayerPreferences preferences) =>
            QualityLevels.Resolve(preferences, QualitySettings.names, PlatformDefaultLevel);

        /// <summary>First-start settings: Auto quality and default values.</summary>
        public static PlayerPreferences PlatformDefaults() => new PlayerPreferences();

        public static void SetQualityLevel(string name)
        {
            var level = QualityLevels.IndexOf(QualitySettings.names, name);
            if (level >= 0 && level != QualitySettings.GetQualityLevel()) QualitySettings.SetQualityLevel(level, true);
        }

        /// <summary>Name of the quality level in use.</summary>
        public static string CurrentLevel => QualitySettings.names[QualitySettings.GetQualityLevel()];
    }
}
