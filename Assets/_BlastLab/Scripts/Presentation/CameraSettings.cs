using BlastLab.Application;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>Orbit camera tuning for the Sandbox. Create via Assets ▸ Create ▸ BlastLab ▸ Camera Settings.</summary>
    [CreateAssetMenu(fileName = "CameraSettings", menuName = "BlastLab/Camera Settings")]
    public sealed class CameraSettings : ScriptableObject
    {
        [Header("Start")]
        [SerializeField] private float initialYaw = 30f;
        [SerializeField, Range(0f, 89f)] private float initialPitch = 35f;
        [SerializeField, Min(0.1f)] private float initialDistance = 18f;
        [Tooltip("Height of the orbit point above the floor.")]
        [SerializeField] private float targetHeight = 0.5f;

        [Header("Limits")]
        [Tooltip("Keep above 0 so the camera never goes under the floor.")]
        [SerializeField, Range(1f, 89f)] private float minPitch = 10f;
        [SerializeField, Range(1f, 89f)] private float maxPitch = 80f;
        [SerializeField, Min(0.1f)] private float minDistance = 4f;
        [SerializeField, Min(0.1f)] private float maxDistance = 40f;
        [Tooltip("The orbit point stays within ± this value on X and Z. The floor is 50 x 50.")]
        [SerializeField, Min(0f)] private float panExtent = 20f;

        [Header("Input")]
        [Tooltip("Degrees turned when dragging across the full screen height.")]
        [SerializeField, Min(1f)] private float rotateDegreesPerScreen = 180f;
        [Tooltip("1 = the ground follows the finger at the target's distance.")]
        [SerializeField, Min(0.01f)] private float panSpeed = 1f;
        [Tooltip("Zoom per mouse wheel notch (0.1 = 10%).")]
        [SerializeField, Range(0.01f, 0.5f)] private float wheelZoomStep = 0.1f;
        [Tooltip("How fast the turning slows down after release (per second). Higher stops sooner.")]
        [SerializeField, Min(0f)] private float inertiaDamping = 5f;

        public float InitialYaw => initialYaw;
        public float InitialPitch => initialPitch;
        public float InitialDistance => initialDistance;
        public float TargetHeight => targetHeight;
        public float RotateDegreesPerScreen => rotateDegreesPerScreen;
        public float PanSpeed => panSpeed;
        public float WheelZoomStep => wheelZoomStep;
        public float InertiaDamping => inertiaDamping;

        public OrbitCameraLimits Limits =>
            new OrbitCameraLimits(minPitch, Mathf.Max(minPitch, maxPitch), minDistance, Mathf.Max(minDistance, maxDistance), panExtent);
    }
}
