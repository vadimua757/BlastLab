namespace BlastLab.Application
{
    /// <summary>
    /// Stage of a <see cref="DragSession"/>: Idle → Pending (finger down on a placed object, waiting for a long-press)
    /// → Dragging → Dropped, or Cancelled at any point.
    /// </summary>
    public enum DragState
    {
        Idle = 0,
        Pending = 1,
        Dragging = 2,
        Dropped = 3,
        Cancelled = 4,
    }
}
