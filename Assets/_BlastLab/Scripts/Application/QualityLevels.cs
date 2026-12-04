using System;
using System.Collections.Generic;

namespace BlastLab.Application
{
    /// <summary>
    /// Rules for choosing a graphics quality level by name. The available names come from the engine in order from
    /// cheapest to most expensive (Low, Medium, High, and PC on desktop only).
    /// </summary>
    public static class QualityLevels
    {
        public const string Auto = "Auto";

        /// <summary>
        /// The level to use: a manual choice if the build has it; for Auto the detected level, else the platform
        /// default. Falls back to the platform default and then to the first level; null if there are no levels.
        /// </summary>
        public static string Resolve(PlayerPreferences preferences, IReadOnlyList<string> available, string platformDefault)
        {
            if (preferences == null) throw new ArgumentNullException(nameof(preferences));
            if (available == null || available.Count == 0) return null;

            var wanted = preferences.IsAutoQuality ? preferences.DetectedQuality : preferences.Quality;
            var index = IndexOf(available, wanted);
            if (index < 0) index = IndexOf(available, platformDefault);
            return available[Math.Max(0, index)];
        }

        /// <summary>The next cheaper level, or null if <paramref name="current"/> is already the cheapest or unknown.</summary>
        public static string Lower(IReadOnlyList<string> available, string current)
        {
            var index = IndexOf(available, current);
            return index > 0 ? available[index - 1] : null;
        }

        /// <summary>Settings button order: Auto, then every level, then back to Auto.</summary>
        public static string NextChoice(IReadOnlyList<string> available, string currentChoice)
        {
            if (available == null || available.Count == 0) return Auto;
            if (currentChoice == Auto) return available[0];
            var index = IndexOf(available, currentChoice);
            return index >= 0 && index < available.Count - 1 ? available[index + 1] : Auto;
        }

        public static int IndexOf(IReadOnlyList<string> available, string name)
        {
            if (available == null || string.IsNullOrEmpty(name)) return -1;
            for (var i = 0; i < available.Count; i++)
                if (string.Equals(available[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
    }
}
