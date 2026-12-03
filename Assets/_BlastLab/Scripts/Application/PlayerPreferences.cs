using System;

namespace BlastLab.Application
{
    /// <summary>Player settings. Values are clamped to safe ranges on creation.</summary>
    public sealed class PlayerPreferences
    {
        public const float MinSensitivity = 0.5f;
        public const float MaxSensitivity = 2f;

        public PlayerPreferences(bool highQuality = true, float volume = 0.8f, bool haptics = true, float cameraSensitivity = 1f)
        {
            HighQuality = highQuality;
            Volume = Clamp(volume, 0f, 1f);
            Haptics = haptics;
            CameraSensitivity = Clamp(cameraSensitivity, MinSensitivity, MaxSensitivity);
        }

        /// <summary>True = the higher quality level (PC/High), false = the phone-friendly one.</summary>
        public bool HighQuality { get; }

        /// <summary>Master volume 0..1.</summary>
        public float Volume { get; }

        /// <summary>Short vibration on blasts (phones).</summary>
        public bool Haptics { get; }

        /// <summary>Camera turn/pan speed multiplier, 0.5..2.</summary>
        public float CameraSensitivity { get; }

        public PlayerPreferences With(bool? highQuality = null, float? volume = null, bool? haptics = null, float? cameraSensitivity = null) =>
            new PlayerPreferences(highQuality ?? HighQuality, volume ?? Volume, haptics ?? Haptics, cameraSensitivity ?? CameraSensitivity);

        private static float Clamp(float value, float min, float max) =>
            float.IsNaN(value) ? min : Math.Max(min, Math.Min(max, value));
    }
}
