using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// One frame of the primary pointer (the finger that went down first, or the left mouse button) as the build
    /// controller sees it. Built by <see cref="PointerReader"/>; tests build it directly.
    /// </summary>
    public readonly struct PointerSample
    {
        public PointerSample(bool hasPointer, Vector2 position, bool began, bool held, bool released, bool cancelled,
            bool hover, bool isTouch, int touchId, int fingerCount, bool anyDown, bool secondaryTap,
            Vector2 secondaryPosition, float deltaTime)
        {
            HasPointer = hasPointer;
            Position = position;
            Began = began;
            Held = held;
            Released = released;
            Cancelled = cancelled;
            Hover = hover;
            IsTouch = isTouch;
            TouchId = touchId;
            FingerCount = fingerCount;
            AnyDown = anyDown;
            SecondaryTap = secondaryTap;
            SecondaryPosition = secondaryPosition;
            DeltaTime = deltaTime;
        }

        /// <summary>False when there is no touch screen activity and no mouse: nothing else is meaningful.</summary>
        public bool HasPointer { get; }

        /// <summary>Screen position of the primary pointer.</summary>
        public Vector2 Position { get; }

        /// <summary>The primary pointer went down this frame.</summary>
        public bool Began { get; }

        /// <summary>The primary pointer is down (also on the frame it began, not on the frame it was released).</summary>
        public bool Held { get; }

        /// <summary>The primary pointer was released (or cancelled by the system) this frame.</summary>
        public bool Released { get; }

        /// <summary>The release was a system cancel (incoming call, palm rejection), not a lift.</summary>
        public bool Cancelled { get; }

        /// <summary>Mouse only: no button is down, the cursor is just over the screen.</summary>
        public bool Hover { get; }

        public bool IsTouch { get; }

        /// <summary>Touch id of the primary finger, -1 for the mouse or when no finger is tracked.</summary>
        public int TouchId { get; }

        /// <summary>Fingers on the screen this frame (0 for the mouse).</summary>
        public int FingerCount { get; }

        /// <summary>Any finger or mouse button is down (released-this-frame does not count).</summary>
        public bool AnyDown { get; }

        /// <summary>Another finger went down while the primary one is held, or the right mouse button was pressed.</summary>
        public bool SecondaryTap { get; }

        /// <summary>Where the <see cref="SecondaryTap"/> happened.</summary>
        public Vector2 SecondaryPosition { get; }

        /// <summary>Unscaled frame time.</summary>
        public float DeltaTime { get; }

        // ---- Factories (tests, mouse-like single pointer)

        public static PointerSample Press(Vector2 position, float deltaTime = 0.016f) =>
            new PointerSample(true, position, true, true, false, false, false, false, -1, 0, true, false, default, deltaTime);

        public static PointerSample Hold(Vector2 position, float deltaTime = 0.016f) =>
            new PointerSample(true, position, false, true, false, false, false, false, -1, 0, true, false, default, deltaTime);

        public static PointerSample Release(Vector2 position, float deltaTime = 0.016f) =>
            new PointerSample(true, position, false, false, true, false, false, false, -1, 0, false, false, default, deltaTime);

        public static PointerSample Idle(Vector2 position, float deltaTime = 0.016f) =>
            new PointerSample(true, position, false, false, false, false, true, false, -1, 0, false, false, default, deltaTime);

        /// <summary>The primary pointer is held and a second finger/right button tapped at <paramref name="secondary"/>.</summary>
        public static PointerSample HoldWithSecondaryTap(Vector2 position, Vector2 secondary, float deltaTime = 0.016f) =>
            new PointerSample(true, position, false, true, false, false, false, false, -1, 0, true, true, secondary, deltaTime);

        // ---- Factories (tests, one finger on a touch screen)

        public static PointerSample TouchPress(Vector2 position, int touchId = 1, float deltaTime = 0.016f) =>
            new PointerSample(true, position, true, true, false, false, false, true, touchId, 1, true, false, default, deltaTime);

        public static PointerSample TouchHold(Vector2 position, int touchId = 1, float deltaTime = 0.016f) =>
            new PointerSample(true, position, false, true, false, false, false, true, touchId, 1, true, false, default, deltaTime);

        /// <summary>The finger lifts (it is still counted on this frame, as the reader reports an ended touch).</summary>
        public static PointerSample TouchRelease(Vector2 position, int touchId = 1, float deltaTime = 0.016f) =>
            new PointerSample(true, position, false, false, true, false, false, true, touchId, 1, false, false, default, deltaTime);
    }
}
