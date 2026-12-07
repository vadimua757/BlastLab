using System;
using System.Collections.Generic;
using System.IO;
using BlastLab.Application;
using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Infrastructure
{
    /// <summary>
    /// Stores the challenge progress in one JSON file ("challenges.json"). Writes are atomic with a backup; a missing
    /// or damaged file falls back to the backup, then to empty progress; files from older versions go through
    /// <see cref="SaveMigrator"/>; a file from a newer version gives empty progress and makes the repository
    /// read-only, so it is never overwritten. Values are clamped and records of unknown levels are kept.
    /// Nothing here throws on bad data.
    /// </summary>
    public sealed class JsonChallengeProgressRepository : IChallengeProgressRepository
    {
        public const int CurrentFormatVersion = 1;

        private readonly string path;
        private readonly SaveMigrator migrator;

        public JsonChallengeProgressRepository(string path, SaveMigrator migrator = null)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("A progress file path is required.", nameof(path));
            this.path = path;
            this.migrator = migrator ?? new SaveMigrator(CurrentFormatVersion);
        }

        /// <summary>True once a file from a newer game version was found; saving is then refused.</summary>
        public bool IsReadOnly { get; private set; }

        public ChallengeProgressData Load()
        {
            var state = TryRead(fromBackup: false, out var data);
            if (state == ReadState.Ok) return data;
            if (state == ReadState.Newer)
            {
                IsReadOnly = true;
                return new ChallengeProgressData();
            }

            // Missing or broken main file: the previous version may still be fine.
            state = TryRead(fromBackup: true, out data);
            if (state == ReadState.Ok) return data;
            if (state == ReadState.Newer) IsReadOnly = true;
            return new ChallengeProgressData();
        }

        public bool TrySave(ChallengeProgressData data, out string error)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            var mainState = IsReadOnly ? ReadState.Newer : TryRead(fromBackup: false, out _);
            if (mainState == ReadState.Newer) IsReadOnly = true;
            if (IsReadOnly)
            {
                error = "The challenge progress was saved by a newer version of the game.";
                return false;
            }

            var dto = new ChallengeProgressFileDto { formatVersion = CurrentFormatVersion };
            foreach (var pair in data.Records)
            {
                dto.levels.Add(new ChallengeRecordDto
                {
                    id = pair.Key,
                    bestStars = pair.Value.BestStars,
                    fewestCharges = pair.Value.FewestCharges,
                });
            }
            dto.levels.Sort((a, b) => string.CompareOrdinal(a.id, b.id)); // stable file contents

            try
            {
                // A damaged main file (Load fell back to the backup) must not be rotated into the backup and
                // replace the good previous version there: drop it, so the write keeps the backup as it is.
                if (mainState == ReadState.Damaged && File.Exists(path)) File.Delete(path);
                AtomicFile.WriteAllText(path, JsonUtility.ToJson(dto, true));
                error = null;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                error = "Could not save the challenge progress: " + e.Message;
                return false;
            }
        }

        private enum ReadState
        {
            Ok,
            Missing,
            Damaged,
            Newer,
        }

        private ReadState TryRead(bool fromBackup, out ChallengeProgressData data)
        {
            data = null;
            string json;
            try
            {
                json = AtomicFile.ReadAllText(path, fromBackup);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return ReadState.Damaged;
            }
            if (json == null) return ReadState.Missing;

            try
            {
                var probe = JsonUtility.FromJson<VersionProbe>(json);
                if (probe == null || probe.formatVersion < 1) return ReadState.Damaged;
                if (probe.formatVersion > migrator.CurrentVersion) return ReadState.Newer;
                if (!migrator.TryMigrate(json, probe.formatVersion, out var migrated, out _)) return ReadState.Damaged;

                var dto = JsonUtility.FromJson<ChallengeProgressFileDto>(migrated);
                if (dto == null) return ReadState.Damaged;
                data = ToData(dto.levels);
                return ReadState.Ok;
            }
            catch (ArgumentException)
            {
                return ReadState.Damaged;
            }
        }

        // Bad entries are dropped, values clamped; a repeated id keeps the best of both.
        private static ChallengeProgressData ToData(List<ChallengeRecordDto> levels)
        {
            var data = new ChallengeProgressData();
            if (levels == null) return data;
            foreach (var entry in levels)
            {
                if (entry == null || string.IsNullOrEmpty(entry.id)) continue;
                var stars = Math.Min(entry.bestStars, StarRating.MaxStars);
                if (stars < 1) continue; // only completed levels are stored
                var charges = Math.Max(entry.fewestCharges, 0);

                if (data.TryGet(entry.id, out var existing))
                {
                    stars = Math.Max(stars, existing.BestStars);
                    charges = Math.Min(charges, existing.FewestCharges);
                }
                data.Set(entry.id, new ChallengeRecord(stars, charges));
            }
            return data;
        }
    }
}
