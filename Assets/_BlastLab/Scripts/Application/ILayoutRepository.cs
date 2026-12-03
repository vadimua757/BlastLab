using System.Collections.Generic;

namespace BlastLab.Application
{
    /// <summary>Stores sandbox layouts in numbered slots. Implemented with JSON files in Infrastructure.</summary>
    public interface ILayoutRepository
    {
        int SlotCount { get; }

        IReadOnlyList<SaveSlotInfo> ListSlots();

        /// <summary>Saves a layout (and an optional PNG thumbnail). Returns false with a message if it failed.</summary>
        bool TrySave(int slot, SavedLayout layout, byte[] thumbnailPng, out string error);

        bool TryLoad(int slot, out SavedLayout layout, out string error);

        /// <summary>PNG bytes of the slot's thumbnail, or null.</summary>
        byte[] LoadThumbnail(int slot);

        void Delete(int slot);
    }
}
