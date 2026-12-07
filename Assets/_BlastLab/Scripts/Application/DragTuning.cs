namespace BlastLab.Application
{
    /// <summary>
    /// Thresholds of a <see cref="DragSession"/>. Distances are shares of the screen height, times are seconds.
    /// </summary>
    public readonly struct DragTuning
    {
        public DragTuning(float longPressSeconds, float startSlop, float catalogUpwardRatio, float catalogHoldSeconds,
            float ghostFingerOffset, bool instantDragWhenSelected)
        {
            LongPressSeconds = longPressSeconds;
            StartSlop = startSlop;
            CatalogUpwardRatio = catalogUpwardRatio;
            CatalogHoldSeconds = catalogHoldSeconds;
            GhostFingerOffset = ghostFingerOffset;
            InstantDragWhenSelected = instantDragWhenSelected;
        }

        /// <summary>Hold time on a placed object (without moving past <see cref="StartSlop"/>) that starts a drag.</summary>
        public float LongPressSeconds { get; }

        /// <summary>How far a finger may move (share of screen height) and still count as a tap or a hold.</summary>
        public float StartSlop { get; }

        /// <summary>A catalog drag starts when the finger moves up at least this many times its sideways movement.</summary>
        public float CatalogUpwardRatio { get; }

        /// <summary>A catalog drag also starts in any direction after holding the button this long.</summary>
        public float CatalogHoldSeconds { get; }

        /// <summary>Touch only: the preview is shown this far (share of screen height) above the finger.</summary>
        public float GhostFingerOffset { get; }

        /// <summary>On an already selected object a drag starts as soon as the finger moves past the slop.</summary>
        public bool InstantDragWhenSelected { get; }

        /// <summary>Values used when nothing is configured (same as the PlacementSettings defaults).</summary>
        public static DragTuning Default => new DragTuning(0.25f, 0.02f, 1f, 0.3f, 0.07f, true);
    }
}
