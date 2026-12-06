namespace BlastLab.Application
{
    /// <summary>Something that can consume the Android back button (Escape) before the game flow, e.g. an open window.</summary>
    public interface IBackHandler
    {
        /// <summary>Returns true when the press was consumed (for example, the window was open and is now closing).</summary>
        bool TryHandleBack();
    }
}
