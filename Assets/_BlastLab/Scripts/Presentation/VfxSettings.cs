using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Look and budget of blast effects. Budgets are starting values; adjust after profiling on devices.
    /// Create via Assets ▸ Create ▸ BlastLab ▸ VFX Settings.
    /// </summary>
    [CreateAssetMenu(fileName = "VfxSettings", menuName = "BlastLab/VFX Settings")]
    public sealed class VfxSettings : ScriptableObject
    {
        [Header("Budget")]
        [Tooltip("Blast effects playing at once. More blasts reuse the oldest effect.")]
        [SerializeField, Range(1, 16)] private int maxActiveEffects = 6;
        [Tooltip("Seconds before an effect is returned to the pool (longest particle must finish by then).")]
        [SerializeField, Min(0.5f)] private float effectLifetime = 3.5f;

        [Tooltip("Break effects (dust, chips) playing at once. More breaks reuse the oldest effect.")]
        [SerializeField, Range(1, 24)] private int maxBreakEffects = 10;
        [Tooltip("Break sounds started per frame, so a big collapse does not stack dozens of identical sounds.")]
        [SerializeField, Range(1, 8)] private int maxBreakSoundsPerFrame = 2;

        [Header("Splinters (TASK 015)")]
        [Tooltip("Splinter particles alive at once across all kinds.")]
        [SerializeField, Min(0)] private int maxSplinterParticles = 400;
        [Tooltip("Most splinters one break or hit shows.")]
        [SerializeField, Min(0)] private int maxSplinterPerBurst = 150;
        [Tooltip("Most splinters started per frame across the scene.")]
        [SerializeField, Min(0)] private int maxSplinterPerFrame = 250;

        [Header("Look")]
        [Tooltip("Effect scale per game unit of blast reach (prefab is authored for reach 3).")]
        [SerializeField, Min(0.05f)] private float scalePerReach = 1f / 3f;
        [SerializeField, Min(0f)] private float flashLightIntensity = 8f;
        [Tooltip("Light range as a multiple of blast reach.")]
        [SerializeField, Min(0.1f)] private float flashLightRangeFactor = 2.5f;
        [SerializeField, Min(0.01f)] private float flashLightDuration = 0.25f;

        [Header("Feedback")]
        [Tooltip("Camera shake for a level 3 blast right next to the camera target (0..1).")]
        [SerializeField, Range(0f, 1f)] private float shakeAtLevel3 = 0.45f;
        [Tooltip("Beyond this distance from the camera, blasts do not shake it.")]
        [SerializeField, Min(1f)] private float shakeDistance = 40f;
        [SerializeField] private bool hapticsEnabled = true;
        [SerializeField, Min(0f)] private float hapticCooldown = 0.15f;

        public int MaxActiveEffects => maxActiveEffects;
        public float EffectLifetime => effectLifetime;
        public int MaxBreakEffects => maxBreakEffects;
        public int MaxBreakSoundsPerFrame => maxBreakSoundsPerFrame;
        public int MaxSplinterParticles => maxSplinterParticles;
        public int MaxSplinterPerBurst => maxSplinterPerBurst;
        public int MaxSplinterPerFrame => maxSplinterPerFrame;
        public float ScalePerReach => scalePerReach;
        public float FlashLightIntensity => flashLightIntensity;
        public float FlashLightRangeFactor => flashLightRangeFactor;
        public float FlashLightDuration => flashLightDuration;
        public float ShakeAtLevel3 => shakeAtLevel3;
        public float ShakeDistance => shakeDistance;
        public bool HapticsEnabled => hapticsEnabled;
        public float HapticCooldown => hapticCooldown;
    }
}
