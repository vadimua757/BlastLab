using BlastLab.Application;
using UnityEngine;
using UnityEngine.InputSystem;
using EnhancedTouch = UnityEngine.InputSystem.EnhancedTouch;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Taps in launch mode: tapping a Blast Orb sets it off. In the Editor and development builds,
    /// tapping a block breaks it directly (a testing aid). A press that moves more than a few pixels is a
    /// camera drag and is ignored.
    /// </summary>
    public sealed class LaunchTapController : MonoBehaviour
    {
        [SerializeField] private Camera worldCamera;
        [Tooltip("Editor/development builds only: tapping a block in launch mode breaks it.")]
        [SerializeField] private bool debugBreakOnTap = true;
        [SerializeField, Range(0.005f, 0.1f)] private float tapSlop = 0.02f;
        [SerializeField, Min(1f)] private float maxRayDistance = 200f;

        private readonly UiHitTester ui = new UiHitTester();
        private SandboxBuilder builder;
        private BlastController blasts;
        private bool pressActive;
        private bool pressCancelled;
        private Vector2 pressStart;
        private bool debugBreakAllowed = true;

        public void Initialize(SandboxBuilder sandboxBuilder, BlastController blastController)
        {
            builder = sandboxBuilder;
            blasts = blastController;
        }

        /// <summary>Challenge levels turn the debug "tap breaks a block" off: targets must be broken by charges.</summary>
        public void SetDebugBreakAllowed(bool allowed) => debugBreakAllowed = allowed;

        public bool IsDebugBreakAllowed => debugBreakAllowed;

        private void OnEnable() => EnhancedTouch.EnhancedTouchSupport.Enable();

        private void OnDisable() => EnhancedTouch.EnhancedTouchSupport.Disable();

        private void Update()
        {
            if (builder == null || builder.Mode != SandboxMode.Launch)
            {
                pressActive = false;
                return;
            }

            Vector2 position;
            bool began, ended;
            var touches = EnhancedTouch.Touch.activeTouches;
            if (touches.Count > 1)
            {
                pressCancelled = true;
                return;
            }

            if (touches.Count == 1)
            {
                var touch = touches[0];
                position = touch.screenPosition;
                began = touch.phase == UnityEngine.InputSystem.TouchPhase.Began;
                ended = touch.phase == UnityEngine.InputSystem.TouchPhase.Ended;
                if (touch.phase == UnityEngine.InputSystem.TouchPhase.Canceled) pressCancelled = true;
                if (ended && !pressActive) began = true; // began and ended within one frame
            }
            else if (Mouse.current != null)
            {
                position = Mouse.current.position.ReadValue();
                began = Mouse.current.leftButton.wasPressedThisFrame;
                ended = Mouse.current.leftButton.wasReleasedThisFrame;
            }
            else
            {
                return;
            }

            if (began)
            {
                pressActive = true;
                pressStart = position;
                pressCancelled = ui.IsOverUi(position);
            }

            if (pressActive && (position - pressStart).magnitude > tapSlop * Screen.height) pressCancelled = true;

            if (ended && pressActive)
            {
                if (!pressCancelled) OnTap(position);
                pressActive = false;
            }
        }

        private void OnTap(Vector2 screenPosition)
        {
            if (!Physics.Raycast(worldCamera.ScreenPointToRay(screenPosition), out var hit, maxRayDistance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;

            if (hit.collider.TryGetComponent<BlastCharge>(out var charge))
            {
                blasts.Detonate(charge);
                return;
            }

            if (!debugBreakOnTap || !debugBreakAllowed || !(UnityEngine.Application.isEditor || Debug.isDebugBuild)) return;

            var body = hit.collider.attachedRigidbody;
            if (body != null && body.TryGetComponent<DestructibleBlock>(out var block)) block.Break();
        }
    }
}
