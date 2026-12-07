using BlastLab.Application;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Timing of challenge levels: when the scene counts as settled after the charges went off (game thresholds,
    /// scaled time), how often the scene is sampled, how long the result waits before it is shown and how the camera
    /// frames a level (margin, yaw relative to the sun).
    /// </summary>
    [CreateAssetMenu(fileName = "ChallengeSettings", menuName = "BlastLab/Challenge Settings")]
    public sealed class ChallengeSettings : ScriptableObject
    {
        [Tooltip("Fastest body speed (game units per second) that still counts as at rest.")]
        [SerializeField, Min(0.01f)] private float settleQuietSpeed = 0.25f;
        [Tooltip("How long everything must stay at rest before the attempt is evaluated.")]
        [SerializeField, Min(0.1f)] private float settleQuietSeconds = 2f;
        [Tooltip("Evaluated after this long even if something keeps moving.")]
        [SerializeField, Min(0.1f)] private float settleTimeoutSeconds = 12f;
        [Tooltip("While launched charges are still unexploded, the attempt also waits this long (game time) after the " +
                 "last detonation, so the player can set off the next charge.")]
        [SerializeField, Min(0f)] private float unexplodedGraceSeconds = 6f;
        [Tooltip("Seconds of game time between two looks at the scene (body speeds).")]
        [SerializeField, Range(0.02f, 0.5f)] private float sampleInterval = 0.1f;
        [Tooltip("Real seconds between the end of an attempt and the result screen.")]
        [SerializeField, Range(0f, 3f)] private float resultDelaySeconds = 0.8f;
        [Tooltip("On level load the camera frames the start structure: room around it (1.2 = 20 %).")]
        [SerializeField, Range(1f, 3f)] private float cameraFramingMargin = 1.15f;
        [Tooltip("Level framing looks the way the sun shines (lit side towards the camera), turned by this many degrees " +
                 "so the faces get some side light. Same for every level.")]
        [SerializeField, Range(-90f, 90f)] private float cameraYawFromSun = 35f;

        public float SettleQuietSpeed => settleQuietSpeed;
        public float SettleQuietSeconds => settleQuietSeconds;
        public float SettleTimeoutSeconds => Mathf.Max(settleTimeoutSeconds, settleQuietSeconds);
        public float UnexplodedGraceSeconds => Mathf.Max(0f, unexplodedGraceSeconds);
        public float SampleInterval => sampleInterval;
        public float ResultDelaySeconds => resultDelaySeconds;
        public float CameraFramingMargin => Mathf.Max(1f, cameraFramingMargin);
        public float CameraYawFromSun => cameraYawFromSun;

        /// <summary>A fresh settle detector for one level.</summary>
        public SettleDetector CreateSettleDetector() =>
            new SettleDetector(settleQuietSpeed, settleQuietSeconds, SettleTimeoutSeconds, UnexplodedGraceSeconds);

        private void OnValidate()
        {
            if (settleTimeoutSeconds < settleQuietSeconds) settleTimeoutSeconds = settleQuietSeconds;
        }
    }
}
