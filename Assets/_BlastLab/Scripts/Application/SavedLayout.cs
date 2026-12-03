using System;
using System.Collections.Generic;
using BlastLab.Domain;

namespace BlastLab.Application
{
    /// <summary>A saved sandbox: the placed objects and when they were saved.</summary>
    public sealed class SavedLayout
    {
        public SavedLayout(DateTime savedAtUtc, IReadOnlyList<PlacedObject> objects, int unreadableCount = 0)
        {
            if (unreadableCount < 0) throw new ArgumentOutOfRangeException(nameof(unreadableCount));
            SavedAtUtc = savedAtUtc;
            Objects = objects ?? throw new ArgumentNullException(nameof(objects));
            UnreadableCount = unreadableCount;
        }

        public DateTime SavedAtUtc { get; }
        public IReadOnlyList<PlacedObject> Objects { get; }

        /// <summary>Entries in the file that could not be turned into objects (bad id, bad rotation) and were dropped.</summary>
        public int UnreadableCount { get; }
    }
}
