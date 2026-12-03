using System;

namespace BlastLab.Application
{
    /// <summary>What the save screen shows for one slot.</summary>
    public readonly struct SaveSlotInfo
    {
        public SaveSlotInfo(int slot, SaveSlotState state, DateTime savedAtUtc, int objectCount)
        {
            Slot = slot;
            State = state;
            SavedAtUtc = savedAtUtc;
            ObjectCount = objectCount;
        }

        public int Slot { get; }
        public SaveSlotState State { get; }
        public DateTime SavedAtUtc { get; }
        public int ObjectCount { get; }
    }
}
