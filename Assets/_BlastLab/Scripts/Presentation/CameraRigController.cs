using BlastLab.Application;
using UnityEngine;
using UnityEngine.InputSystem;
using EnhancedTouch = UnityEngine.InputSystem.EnhancedTouch;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Orbit camera for the Sandbox. Touch: 1 finger turns, 2 fingers pan, pinch zooms.
    /// Mouse (Editor): left drag turns, right or middle drag pans, wheel zooms.
    /// Gestures that start on UI (e.g. the Back button) are ignored, and so are gestures the build controller owns
    /// (pressing or dragging a placed object, see <see cref="SetEditGestureOwner"/>). The rules live in <see cref="OrbitCamera"/>.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraRigController : MonoBehaviour
    {
        private const float WheelNotch = 120f; // Input System reports one mouse wheel notch as 120 on Windows
        private const float MaxShakeOffset = 0.35f;   // world units at full shake
        private const float MaxShakeRoll = 2.5f;      // degrees at full shake
        private const float ShakeFrequency = 22f;
        private const float ShakeDecayPerSecond = 1.6f;

        private float trauma;
        private float sensitivity = 1f;

        [SerializeField] private CameraSettings settings;

        private OrbitCamera orbit;
        private bool gestureBlockedByUi;
        private bool dragging;
        private IEditGestureOwner editOwner;
        private bool editOwned;
        private float yawVelocity;
        private float pitchVelocity;

        private readonly UiHitTester ui = new UiHitTester();

        /// <summary>Current camera state, for debugging and future systems.</summary>
        public OrbitCamera Orbit => orbit;

        /// <summary>Player setting that scales turning and panning speed (1 = as in <see cref="CameraSettings"/>).</summary>
        public float Sensitivity
        {
            get => sensitivity;
            set => sensitivity = Mathf.Max(0.1f, value);
        }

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

        /// <summary>
        /// Lets the build controller claim the pointer: while it owns the gesture (a press on a placed object, a drag
        /// and the rest of that gesture) the camera neither turns, pans nor zooms.
        /// </summary>
        public void SetEditGestureOwner(IEditGestureOwner owner) => editOwner = owner;

        private void Update()
        {
            var deltaTime = Time.unscaledDeltaTime;
            var touches = EnhancedTouch.Touch.activeTouches;

            if (editOwner != null && editOwner.IsGestureOwnedByEdit)
            {
                YieldToEdit();
                orbit.Tick(deltaTime, settings.InertiaDamping);
                return;
            }
            editOwned = false;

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

        // The finger belongs to an edit: drop any turn in progress (no inertia either) and forget a UI block,
        // so the camera can take the rest of the gesture cleanly if the edit lets it go (moved off an unselected object).
        private void YieldToEdit()
        {
            if (editOwned) return;
            editOwned = true;
            dragging = false;
            gestureBlockedByUi = false;
            yawVelocity = pitchVelocity = 0f;
            orbit.StopInertia();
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
            var degreesPerPixel = settings.RotateDegreesPerScreen * sensitivity / Mathf.Max(1, Screen.height);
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
            var unitsPerPixel = orbit.Distance * settings.PanSpeed * sensitivity / Mathf.Max(1, Screen.height);
            orbit.Pan(-screenDelta.x * unitsPerPixel, -screenDelta.y * unitsPerPixel);
        }

        private bool IsOverUi(Vector2 screenPosition) => ui.IsOverUi(screenPosition);

        /// <summary>
        /// Frames a structure (a challenge level's start objects): the camera turns to <paramref name="yaw"/> and
        /// moves so that <paramref name="bounds"/> (its bounding sphere times <paramref name="margin"/>, 1.2 = 20 % room)
        /// is centred in and fits <paramref name="freeViewport"/> — the part of the screen not covered by UI
        /// (viewport rect, 0..1). The orbit target stays on the rig's target height, on the view ray through the
        /// centre of the screen; target and distance are clamped to the rig's limits. Pitch stays.
        /// Called explicitly by the composition root; the free sandbox keeps its start view.
        /// </summary>
        public void FrameBounds(Bounds bounds, float margin, float yaw, Rect freeViewport)
        {
            if (orbit == null) return;
            var view = GetComponent<Camera>();
            var radius = bounds.extents.magnitude * Mathf.Max(1f, margin);
            if (!OrbitFraming.TrySolve(bounds.center, radius, yaw, orbit.Pitch, view.fieldOfView, Mathf.Max(0.01f, view.aspect),
                    freeViewport, settings.TargetHeight, out var targetX, out var targetZ, out var distance))
            {
                OrbitFraming.TrySolve(bounds.center, radius, yaw, orbit.Pitch, view.fieldOfView, Mathf.Max(0.01f, view.aspect),
                    new Rect(0f, 0f, 1f, 1f), settings.TargetHeight, out targetX, out targetZ, out distance);
            }
            orbit.Frame(targetX, targetZ, distance, yaw);
            yawVelocity = pitchVelocity = 0f;
            ApplyToTransform();
        }

        /// <summary>
        /// Adds camera shake, 0..1 ("trauma"). Shake strength is trauma squared, so small hits stay subtle,
        /// and it fades out over time. Several blasts add up but never exceed 1.
        /// </summary>
        public void AddShake(float amount) => trauma = Mathf.Clamp01(trauma + Mathf.Max(0f, amount));

        private void ApplyToTransform()
        {
            var rotation = Quaternion.Euler(orbit.Pitch, orbit.Yaw, 0f);
            var target = new Vector3(orbit.TargetX, settings.TargetHeight, orbit.TargetZ);
            var position = target - rotation * Vector3.forward * orbit.Distance;

            if (trauma > 0f)
            {
                // Smooth noise (not random jumps) so the shake reads as a rumble, not jitter.
                var strength = trauma * trauma;
                var time = Time.unscaledTime * ShakeFrequency;
                var offset = new Vector3(Mathf.PerlinNoise(time, 0.1f) - 0.5f, Mathf.PerlinNoise(0.3f, time) - 0.5f, 0f) * 2f;
                position += rotation * offset * (MaxShakeOffset * strength);
                rotation *= Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(time, time) - 0.5f) * 2f * MaxShakeRoll * strength);
                trauma = Mathf.Max(0f, trauma - ShakeDecayPerSecond * Time.unscaledDeltaTime);
            }

            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
