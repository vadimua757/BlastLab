namespace BlastLab.Domain
{
    /// <summary>Outcome of a placement check. The UI shows a hint for every value except <see cref="Ok"/>.</summary>
    public enum PlacementResult
    {
        Ok = 0,
        UnknownObject = 1,
        UnknownInstance = 2,
        OutOfBounds = 3,
        Overlaps = 4,
        TooManyObjects = 5,
        TooManyCharges = 6,

        /// <summary>Editing is not allowed right now (for example, during launch).</summary>
        EditingLocked = 7,

        /// <summary>No free spot was found next to the object (duplicating).</summary>
        NoFreeSpace = 8,

        /// <summary>The object belongs to the challenge's start structure and cannot be edited.</summary>
        ObjectLocked = 9,

        /// <summary>This item cannot be placed here (for example, only allowed charges in a challenge).</summary>
        NotAllowed = 10,
    }
}
