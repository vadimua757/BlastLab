using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BlastLab.Application;
using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Infrastructure
{
    /// <summary>
    /// Keeps layouts as "slot_N.json" (plus "slot_N.png" thumbnails) in one folder. Writes are atomic with a
    /// backup; a damaged file falls back to the backup; files from older versions go through
    /// <see cref="SaveMigrator"/>; files from a newer version are reported and never overwritten silently.
    /// Nothing here throws on bad data: problems come back as a slot state or an error text.
    /// </summary>
    public sealed class JsonLayoutRepository : ILayoutRepository
    {
        public const int CurrentFormatVersion = 1;

        private readonly string directory;
        private readonly SaveMigrator migrator;

        public JsonLayoutRepository(string directory, int slotCount = 3, SaveMigrator migrator = null)
        {
            if (string.IsNullOrEmpty(directory)) throw new ArgumentException("A save folder is required.", nameof(directory));
            if (slotCount < 1) throw new ArgumentOutOfRangeException(nameof(slotCount));
            this.directory = directory;
            SlotCount = slotCount;
            this.migrator = migrator ?? new SaveMigrator(CurrentFormatVersion);
        }

        public int SlotCount { get; }

        public IReadOnlyList<SaveSlotInfo> ListSlots()
        {
            var slots = new List<SaveSlotInfo>(SlotCount);
            for (var slot = 0; slot < SlotCount; slot++)
            {
                var state = Read(slot, out var dto, out _);
                slots.Add(state == SaveSlotState.Saved
                    ? new SaveSlotInfo(slot, state, ParseTime(dto.savedAtUtc), dto.objects?.Count ?? 0)
                    : new SaveSlotInfo(slot, state, default, 0));
            }
            return slots;
        }

        public bool TrySave(int slot, SavedLayout layout, byte[] thumbnailPng, out string error)
        {
            error = null;
            if (!IsValidSlot(slot, out error)) return false;
            if (layout == null) throw new ArgumentNullException(nameof(layout));

            if (Read(slot, out _, out _) == SaveSlotState.FromNewerVersion)
            {
                error = "This slot was saved by a newer version of the game.";
                return false;
            }

            var dto = new LayoutFileDto
            {
                formatVersion = CurrentFormatVersion,
                savedAtUtc = layout.SavedAtUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
            };
            foreach (var placed in layout.Objects)
            {
                dto.objects.Add(new PlacedObjectDto
                {
                    instanceId = placed.InstanceId,
                    objectId = placed.ObjectId.Value,
                    x = placed.Position.X,
                    y = placed.Position.Y,
                    z = placed.Position.Z,
                    rotation = (int)placed.Rotation,
                    isTarget = placed.IsTarget,
                });
            }

            try
            {
                AtomicFile.WriteAllText(JsonPath(slot), JsonUtility.ToJson(dto, true));
                var png = PngPath(slot);
                if (thumbnailPng != null && thumbnailPng.Length > 0) AtomicFile.WriteAllBytes(png, thumbnailPng);
                else AtomicFile.Delete(png);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                error = "Could not write the save: " + e.Message;
                return false;
            }
        }

        public bool TryLoad(int slot, out SavedLayout layout, out string error)
        {
            layout = null;
            if (!IsValidSlot(slot, out error)) return false;

            var state = Read(slot, out var dto, out error);
            if (state != SaveSlotState.Saved)
            {
                if (error == null) error = state == SaveSlotState.Empty ? "This slot is empty." : "This save cannot be read.";
                return false;
            }

            var objects = new List<PlacedObject>(dto.objects?.Count ?? 0);
            var unreadable = 0;
            if (dto.objects != null)
            {
                foreach (var entry in dto.objects)
                {
                    if (entry == null || !ObjectId.IsValid(entry.objectId) || entry.rotation < 0 || entry.rotation > 3 || entry.instanceId < 1)
                    {
                        unreadable++;
                        continue;
                    }
                    objects.Add(new PlacedObject(entry.instanceId, new ObjectId(entry.objectId),
                        new GridVector(entry.x, entry.y, entry.z), (GridRotation)entry.rotation, entry.isTarget));
                }
            }

            layout = new SavedLayout(ParseTime(dto.savedAtUtc), objects, unreadable);
            return true;
        }

        public byte[] LoadThumbnail(int slot)
        {
            if (!IsValidSlot(slot, out _)) return null;
            var path = PngPath(slot);
            try
            {
                return File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        public void Delete(int slot)
        {
            if (!IsValidSlot(slot, out _)) return;
            AtomicFile.Delete(JsonPath(slot));
            AtomicFile.Delete(PngPath(slot));
        }

        private SaveSlotState Read(int slot, out LayoutFileDto dto, out string error)
        {
            var path = JsonPath(slot);
            var state = TryParse(Safe(() => AtomicFile.ReadAllText(path)), out dto, out error);
            if (state == SaveSlotState.Saved || state == SaveSlotState.FromNewerVersion) return state;

            // Missing or broken main file: the previous version may still be fine.
            var backupState = TryParse(Safe(() => AtomicFile.ReadAllText(path, fromBackup: true)), out var backup, out var backupError);
            if (backupState == SaveSlotState.Saved || backupState == SaveSlotState.FromNewerVersion)
            {
                dto = backup;
                error = backupError;
                return backupState;
            }
            return state;
        }

        private SaveSlotState TryParse(string json, out LayoutFileDto dto, out string error)
        {
            dto = null;
            error = null;
            if (json == null) return SaveSlotState.Empty;

            try
            {
                var probe = JsonUtility.FromJson<VersionProbe>(json);
                if (probe == null || probe.formatVersion < 1)
                {
                    error = "The save file is damaged.";
                    return SaveSlotState.Damaged;
                }
                if (probe.formatVersion > migrator.CurrentVersion)
                {
                    error = "This save was made by a newer version of the game.";
                    return SaveSlotState.FromNewerVersion;
                }
                if (!migrator.TryMigrate(json, probe.formatVersion, out var migrated, out error)) return SaveSlotState.Damaged;

                dto = JsonUtility.FromJson<LayoutFileDto>(migrated);
                if (dto == null)
                {
                    error = "The save file is damaged.";
                    return SaveSlotState.Damaged;
                }
                return SaveSlotState.Saved;
            }
            catch (ArgumentException)
            {
                error = "The save file is damaged.";
                return SaveSlotState.Damaged;
            }
        }

        private static string Safe(Func<string> read)
        {
            try
            {
                return read();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return string.Empty; // unreadable counts as damaged, not empty
            }
        }

        private static DateTime ParseTime(string text) =>
            DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)
                ? time.ToUniversalTime()
                : default;

        private bool IsValidSlot(int slot, out string error)
        {
            error = slot >= 0 && slot < SlotCount ? null : $"There is no slot {slot + 1}.";
            return error == null;
        }

        private string JsonPath(int slot) => Path.Combine(directory, $"slot_{slot + 1}.json");
        private string PngPath(int slot) => Path.Combine(directory, $"slot_{slot + 1}.png");
    }
}
