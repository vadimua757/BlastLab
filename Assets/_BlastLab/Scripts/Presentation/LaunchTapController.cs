using BlastLab.Application;
using UnityEngine;
using UnityEngine.InputSystem;
using EnhancedTouch = UnityEngine.InputSystem.EnhancedTouch;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Taps in launch mode. For now, in the Editor and development builds only, tapping a block breaks it,
    /// so destruction can be tried before charges exist. TASK 007 adds triggering Blast Orbs here.
    /// A press that moves more than a few pixels is a camera drag and is ignored.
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
        private bool pressActive;
        private bool pressCancelled;
        private Vector2 pressStart;

        public void Initialize(SandboxBuilder sandboxBuilder) => builder = sandboxBuilder;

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
            if (!debugBreakOnTap || !(UnityEngine.Application.isEditor || Debug.isDebugBuild)) return;

            if (!Physics.Raycast(worldCamera.ScreenPointToRay(screenPosition), out var hit, maxRayDistance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;

            var body = hit.collider.attachedRigidbody;
            if (body != null && body.TryGetComponent<DestructibleBlock>(out var block)) block.Break();
        }
    }
}
