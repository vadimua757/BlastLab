namespace BlastLab.Presentation
{
    /// <summary>
    /// Tells the camera that the current finger (or mouse button) belongs to an edit gesture (a press on a placed
    /// object or a drag), so the camera must not turn, pan or zoom with it.
    /// </summary>
    public interface IEditGestureOwner
    {
        bool IsGestureOwnedByEdit { get; }
    }
}
