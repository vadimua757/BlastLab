using System;

namespace BlastLab.Application
{
    /// <summary>Player settings. Values are clamped to safe ranges on creation.</summary>
    public sealed class PlayerPreferences
    {
        public const float MinSensitivity = 0.5f;
        public const float MaxSensitivity = 2f;

        public PlayerPreferences(string quality = QualityLevels.Auto, float volume = 0.8f, bool haptics = true,
            float cameraSensitivity = 1f, string detectedQuality = null)
        {
            Quality = string.IsNullOrEmpty(quality) ? QualityLevels.Auto : quality;
            Volume = Clamp(volume, 0f, 1f);
            Haptics = haptics;
            CameraSensitivity = Clamp(cameraSensitivity, MinSensitivity, MaxSensitivity);
            DetectedQuality = string.IsNullOrEmpty(detectedQuality) ? null : detectedQuality;
        }

        /// <summary>Graphics quality: <see cref="QualityLevels.Auto"/> or the name of a quality level.</summary>
        public string Quality { get; }

        /// <summary>True when the game picks the quality level itself.</summary>
        public bool IsAutoQuality => Quality == QualityLevels.Auto;

        /// <summary>The level Auto settled on for this device (it only ever steps down), or null if it has not changed yet.</summary>
        public string DetectedQuality { get; }

        /// <summary>Master volume 0..1.</summary>
        public float Volume { get; }

        /// <summary>Short vibration on blasts (phones).</summary>
        public bool Haptics { get; }

        /// <summary>Camera turn/pan speed multiplier, 0.5..2.</summary>
        public float CameraSensitivity { get; }

        public PlayerPreferences With(string quality = null, float? volume = null, bool? haptics = null,
            float? cameraSensitivity = null, string detectedQuality = null) =>
            new PlayerPreferences(quality ?? Quality, volume ?? Volume, haptics ?? Haptics,
                cameraSensitivity ?? CameraSensitivity, detectedQuality ?? DetectedQuality);

        private static float Clamp(float value, float min, float max) =>
            float.IsNaN(value) ? min : Math.Max(min, Math.Min(max, value));
    }
}
