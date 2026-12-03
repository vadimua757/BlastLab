namespace BlastLab.Application
{
    public enum SaveSlotState
    {
        Empty = 0,
        Saved = 1,

        /// <summary>The file exists but cannot be read (and no readable backup was found).</summary>
        Damaged = 2,

        /// <summary>Saved by a newer version of the game; this version will not overwrite or load it blindly.</summary>
        FromNewerVersion = 3,
    }
}
