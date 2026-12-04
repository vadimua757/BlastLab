using System;
using System.IO;
using BlastLab.Application;
using UnityEngine;

namespace BlastLab.Infrastructure
{
    /// <summary>
    /// Stores <see cref="PlayerPreferences"/> in one JSON file. A missing, damaged or newer file gives the
    /// defaults (falling back to the backup first); values are clamped by <see cref="PlayerPreferences"/>.
    /// </summary>
    public sealed class JsonPreferencesRepository : IPreferencesRepository
    {
        public const int CurrentFormatVersion = 2; // 2: quality level name + Auto (v1 had a high-quality flag; it loads as Auto)

        private readonly string path;

        private readonly PlayerPreferences defaults;

        /// <param name="defaults">What a first start (or an unreadable file) gives; null = <see cref="PlayerPreferences"/> defaults.</param>
        public JsonPreferencesRepository(string path, PlayerPreferences defaults = null)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("A settings file path is required.", nameof(path));
            this.path = path;
            this.defaults = defaults ?? new PlayerPreferences();
        }

        public PlayerPreferences Load() =>
            TryRead(false, out var preferences) || TryRead(true, out preferences) ? preferences : defaults;

        public bool TrySave(PlayerPreferences preferences, out string error)
        {
            if (preferences == null) throw new ArgumentNullException(nameof(preferences));
            var dto = new PreferencesFileDto
            {
                formatVersion = CurrentFormatVersion,
                quality = preferences.Quality,
                detectedQuality = preferences.DetectedQuality,
                volume = preferences.Volume,
                haptics = preferences.Haptics,
                cameraSensitivity = preferences.CameraSensitivity,
            };
            try
            {
                AtomicFile.WriteAllText(path, JsonUtility.ToJson(dto, true));
                error = null;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                error = "Could not save the settings: " + e.Message;
                return false;
            }
        }

        private bool TryRead(bool fromBackup, out PlayerPreferences preferences)
        {
            preferences = null;
            try
            {
                var json = AtomicFile.ReadAllText(path, fromBackup);
                if (json == null) return false;
                var dto = JsonUtility.FromJson<PreferencesFileDto>(json);
                if (dto == null || dto.formatVersion < 1 || dto.formatVersion > CurrentFormatVersion) return false;
                preferences = new PlayerPreferences(dto.quality, dto.volume, dto.haptics, dto.cameraSensitivity, dto.detectedQuality);
                return true;
            }
            catch (Exception e) when (e is ArgumentException || e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
