using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Blast sounds and their budget. (Named SoundSettings because UnityEngine.AudioSettings already exists.)
    /// Create via Assets ▸ Create ▸ BlastLab ▸ Sound Settings.
    /// </summary>
    [CreateAssetMenu(fileName = "SoundSettings", menuName = "BlastLab/Sound Settings")]
    public sealed class SoundSettings : ScriptableObject
    {
        [Tooltip("Variants picked at random for each blast.")]
        [SerializeField] private AudioClip[] blastClips;
        [Tooltip("Sounds playing at once. More blasts reuse the oldest voice.")]
        [SerializeField, Range(1, 16)] private int maxVoices = 6;
        [SerializeField, Range(0f, 1f)] private float volume = 0.9f;
        [Tooltip("Extra volume per power level above 1 (level 1 = base volume × 0.6).")]
        [SerializeField, Range(0f, 0.3f)] private float volumePerLevel = 0.1f;
        [SerializeField] private Vector2 pitchRange = new Vector2(0.9f, 1.1f);
        [Tooltip("0 = flat (same everywhere), 1 = fully positional.")]
        [SerializeField, Range(0f, 1f)] private float spatialBlend = 0.6f;
        [SerializeField, Min(1f)] private float maxDistance = 60f;

        public AudioClip[] BlastClips => blastClips;
        public int MaxVoices => maxVoices;
        public float SpatialBlend => spatialBlend;
        public float MaxDistance => maxDistance;
        public Vector2 PitchRange => pitchRange;

        /// <summary>Volume for a power level 1–5.</summary>
        public float VolumeFor(int powerLevel) =>
            Mathf.Clamp01(volume * (0.6f + volumePerLevel * (Mathf.Clamp(powerLevel, 1, 5) - 1)));
    }
}
