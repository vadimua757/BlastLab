using UnityEngine;
using UnityEngine.InputSystem;
using EnhancedTouch = UnityEngine.InputSystem.EnhancedTouch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Reads the primary pointer once per frame into a <see cref="PointerSample"/>. Touch: the finger that went down
    /// first is followed by its touch id (not by index 0, which changes when other fingers come and go); another
    /// finger going down meanwhile is a secondary tap. Mouse (when no finger is on the screen): the left button is
    /// the finger, the right button is the secondary tap. Needs EnhancedTouch enabled by the owner. No allocations.
    /// </summary>
    public sealed class PointerReader
    {
        private const int NoTouch = -1;

        private int primaryId = NoTouch;
        private int previousTouchCount;

        /// <summary>Touch id of the followed finger, or -1.</summary>
        public int PrimaryTouchId => primaryId;

        /// <summary>Fingers on the screen at the last <see cref="Read"/> (0 for the mouse).</summary>
        public int FingerCount => previousTouchCount;

        public PointerSample Read(float deltaTime)
        {
            var touches = EnhancedTouch.Touch.activeTouches;
            var touchCount = touches.Count;
            var quickTapPossible = previousTouchCount == 0;
            previousTouchCount = touchCount;
            if (touchCount > 0) return ReadTouches(touches, quickTapPossible, deltaTime);

            primaryId = NoTouch;
            var mouse = Mouse.current;
            if (mouse == null) return default;

            var position = mouse.position.ReadValue();
            var began = mouse.leftButton.wasPressedThisFrame;
            var held = mouse.leftButton.isPressed;
            var released = mouse.leftButton.wasReleasedThisFrame;
            var anyDown = held || mouse.rightButton.isPressed || mouse.middleButton.isPressed;
            var secondary = mouse.rightButton.wasPressedThisFrame;
            return new PointerSample(true, position, began, held, released, false, !held && !released, false, NoTouch, 0,
                anyDown, secondary, position, deltaTime);
        }

        private PointerSample ReadTouches(UnityEngine.InputSystem.Utilities.ReadOnlyArray<EnhancedTouch.Touch> touches, bool quickTapPossible,
            float deltaTime)
        {
            var count = touches.Count;
            var anyDown = false;
            var primaryIndex = -1;
            var secondaryTap = false;
            var secondaryPosition = default(Vector2);

            for (var i = 0; i < count; i++)
            {
                var touch = touches[i];
                var phase = touch.phase;
                if (phase != TouchPhase.Ended && phase != TouchPhase.Canceled) anyDown = true;
                if (touch.touchId == primaryId) primaryIndex = i;
            }

            var began = false;
            if (primaryIndex < 0)
            {
                // Nothing followed yet: a finger that goes down now (alone) becomes the primary one. A very quick tap
                // can begin and end within one frame (no finger was down last frame); it counts as a press that started here.
                primaryId = NoTouch;
                for (var i = 0; i < count; i++)
                {
                    var phase = touches[i].phase;
                    if (phase == TouchPhase.Began || (quickTapPossible && count == 1 && phase == TouchPhase.Ended))
                    {
                        primaryIndex = i;
                        primaryId = touches[i].touchId;
                        began = true;
                        break;
                    }
                }
            }

            if (primaryIndex < 0)
            {
                // Only fingers that are not followed (left over from a gesture whose first finger lifted).
                return new PointerSample(true, touches[0].screenPosition, false, false, false, false, false, true, NoTouch,
                    count, anyDown, false, default, deltaTime);
            }

            for (var i = 0; i < count; i++)
            {
                if (i == primaryIndex || touches[i].phase != TouchPhase.Began) continue;
                secondaryTap = true;
                secondaryPosition = touches[i].screenPosition;
                break;
            }

            var primary = touches[primaryIndex];
            var primaryPhase = primary.phase;
            var cancelled = primaryPhase == TouchPhase.Canceled;
            var released = primaryPhase == TouchPhase.Ended || cancelled;
            var id = primaryId;
            if (released) primaryId = NoTouch;

            return new PointerSample(true, primary.screenPosition, began, !released, released, cancelled, false, true, id,
                count, anyDown, secondaryTap && !began, secondaryPosition, deltaTime);
        }
    }
}
