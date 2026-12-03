using System;
using System.Collections.Generic;

namespace BlastLab.Infrastructure
{
    /// <summary>
    /// Brings save files written by older versions up to the current format. Each step turns the JSON of
    /// version N into the JSON of version N + 1; steps run in order. When the format changes, bump
    /// <see cref="JsonLayoutRepository.CurrentFormatVersion"/> and register the step that converts old files.
    /// </summary>
    public sealed class SaveMigrator
    {
        private readonly Dictionary<int, Func<string, string>> steps = new Dictionary<int, Func<string, string>>();

        public SaveMigrator(int currentVersion)
        {
            if (currentVersion < 1) throw new ArgumentOutOfRangeException(nameof(currentVersion));
            CurrentVersion = currentVersion;
        }

        public int CurrentVersion { get; }

        /// <summary>Registers the step from <paramref name="fromVersion"/> to fromVersion + 1.</summary>
        public SaveMigrator Register(int fromVersion, Func<string, string> step)
        {
            if (fromVersion < 1 || fromVersion >= CurrentVersion) throw new ArgumentOutOfRangeException(nameof(fromVersion));
            steps[fromVersion] = step ?? throw new ArgumentNullException(nameof(step));
            return this;
        }

        /// <summary>Converts <paramref name="json"/> from <paramref name="version"/> to the current version.</summary>
        public bool TryMigrate(string json, int version, out string migrated, out string error)
        {
            migrated = json;
            error = null;
            if (version < 1 || version > CurrentVersion)
            {
                error = $"Unsupported save version {version}.";
                return false;
            }

            for (var v = version; v < CurrentVersion; v++)
            {
                if (!steps.TryGetValue(v, out var step))
                {
                    error = $"No migration from save version {v}.";
                    return false;
                }
                try
                {
                    migrated = step(migrated);
                }
                catch (Exception e)
                {
                    error = $"Migration from version {v} failed: {e.Message}";
                    return false;
                }
            }
            return true;
        }
    }
}
