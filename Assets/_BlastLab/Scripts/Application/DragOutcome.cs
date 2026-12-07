namespace BlastLab.Application
{
    /// <summary>What the controller should do when a drag ends. Each outcome is at most one builder command.</summary>
    public enum DragOutcome
    {
        /// <summary>No drag happened (the press was released before it became a drag): handle it as a tap.</summary>
        None = 0,
        Place = 1,
        Move = 2,
        Delete = 3,
        Cancel = 4,
    }
}
