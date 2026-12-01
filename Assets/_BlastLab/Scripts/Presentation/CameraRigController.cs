using System.Collections.Generic;
using BlastLab.Application;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using EnhancedTouch = UnityEngine.InputSystem.EnhancedTouch;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Orbit camera for the Sandbox. Touch: 1 finger turns, 2 fingers pan, pinch zooms.
    /// Mouse (Editor): left drag turns, right or middle drag pans, wheel zooms.
    /// Gestures that start on UI (e.g. the Back button) are ignored. The rules live in <see cref="OrbitCamera"/>.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraRigController : MonoBehaviour
    {
        private const float WheelNotch = 120f; // Input System reports one mouse wheel notch as 120 on Windows

        [SerializeField] private CameraSettings settings;

        private OrbitCamera orbit;
        private bool gestureBlockedByUi;
        private bool dragging;
        private float yawVelocity;
        private float pitchVelocity;

        // Reused for UI hit tests so that no garbage is created per gesture.
        private PointerEventData pointerData;
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>(8);

        /// <summary>Current camera state, for debugging and future systems.</summary>
        public OrbitCamera Orbit => orbit;

        private void Awake()
        {
            if (settings == null)
            {
                Debug.LogError("CameraRigController: CameraSettings is not assigned.", this);
                enabled = false;
                return;
            }

            orbit = new OrbitCamera(settings.Limits, settings.InitialYaw, settings.InitialPitch, settings.InitialDistance);
            ApplyToTransform();
        }

        private void OnEnable() => EnhancedTouch.EnhancedTouchSupport.Enable();

        private void OnDisable() => EnhancedTouch.EnhancedTouchSupport.Disable();

        private void Update()
        {
            var deltaTime = Time.unscaledDeltaTime;
            var touches = EnhancedTouch.Touch.activeTouches;

            if (touches.Count > 0) HandleTouches(touches, deltaTime);
            else if (Mouse.current != null) HandleMouse(Mouse.current, deltaTime);
            else EndGesture();

            if (!dragging) orbit.Tick(deltaTime, settings.InertiaDamping);
        }

        private void LateUpdate()
        {
            if (orbit != null) ApplyToTransform();
        }

        private void HandleTouches(UnityEngine.InputSystem.Utilities.ReadOnlyArray<EnhancedTouch.Touch> touches, float deltaTime)
        {
            var first = touches[0];
            if (first.phase == UnityEngine.InputSystem.TouchPhase.Began && touches.Count == 1)
                BeginGesture(first.screenPosition);

            if (gestureBlockedByUi) return;

            if (touches.Count == 1)
            {
                RotateBy(first.delta, deltaTime);
                return;
            }

            // Two or more fingers: pan with the average movement, zoom with the change in finger spread.
            dragging = false;
            var second = touches[1];
            PanBy((first.delta + second.delta) * 0.5f);

            var current = Vector2.Distance(first.screenPosition, second.screenPosition);
            var previous = Vector2.Distance(first.screenPosition - first.delta, second.screenPosition - second.delta);
            if (current > 1f && previous > 1f)
                orbit.Zoom(previous / current);
        }

        private void HandleMouse(Mouse mouse, float deltaTime)
        {
            var anyButton = mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed;
            var pressedNow = mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame;
            var position = mouse.position.ReadValue();

            if (pressedNow) BeginGesture(position);

            if (!anyButton)
            {
                EndGesture();
                var scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0f && !IsOverUi(position))
                    orbit.Zoom(Mathf.Pow(1f - settings.WheelZoomStep, scroll / WheelNotch));
                return;
            }

            if (gestureBlockedByUi) return;

            var delta = mouse.delta.ReadValue();
            if (mouse.leftButton.isPressed) RotateBy(delta, deltaTime);
            else PanBy(delta);
        }

        private void BeginGesture(Vector2 screenPosition)
        {
            gestureBlockedByUi = IsOverUi(screenPosition);
            orbit.StopInertia();
            yawVelocity = pitchVelocity = 0f;
        }

        private void EndGesture()
        {
            // Releasing a turning drag hands its last speed to the inertia.
            if (dragging) orbit.SetRotationVelocity(yawVelocity, pitchVelocity);
            dragging = false;
            gestureBlockedByUi = false;
        }

        private void RotateBy(Vector2 screenDelta, float deltaTime)
        {
            var degreesPerPixel = settings.RotateDegreesPerScreen / Mathf.Max(1, Screen.height);
            var deltaYaw = screenDelta.x * degreesPerPixel;
            var deltaPitch = -screenDelta.y * degreesPerPixel;

            orbit.Rotate(deltaYaw, deltaPitch);
            dragging = true;

            if (deltaTime > 0f)
            {
                yawVelocity = deltaYaw / deltaTime;
                pitchVelocity = deltaPitch / deltaTime;
            }
        }

        private void PanBy(Vector2 screenDelta)
        {
            // "Grab the ground": the target moves against the finger, scaled so the ground keeps up at the target's distance.
            var unitsPerPixel = orbit.Distance * settings.PanSpeed / Mathf.Max(1, Screen.height);
            orbit.Pan(-screenDelta.x * unitsPerPixel, -screenDelta.y * unitsPerPixel);
        }

        private bool IsOverUi(Vector2 screenPosition)
        {
            var eventSystem = EventSystem.current; // lives in the MainMenu scene, so it cannot be a serialized reference
            if (eventSystem == null) return false;

            pointerData ??= new PointerEventData(eventSystem);
            pointerData.position = screenPosition;
            uiHits.Clear();
            eventSystem.RaycastAll(pointerData, uiHits);
            return uiHits.Count > 0;
        }

        private void ApplyToTransform()
        {
            var rotation = Quaternion.Euler(orbit.Pitch, orbit.Yaw, 0f);
            var target = new Vector3(orbit.TargetX, settings.TargetHeight, orbit.TargetZ);
            transform.SetPositionAndRotation(target - rotation * Vector3.forward * orbit.Distance, rotation);
        }
    }
}
