using BlastLab.Application;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Shows and plays every blast: particles and a short light flash, a sound, camera shake and a short
    /// vibration on phones. Effects and sounds come from fixed-size pools created at scene start, so blasts
    /// create no objects or garbage. Purely visual and audio; game effects are applied by <see cref="BlastController"/>.
    /// </summary>
    public sealed class BlastEffectsView : MonoBehaviour
    {
        [SerializeField] private VfxSettings vfx;
        [SerializeField] private SoundSettings sound;
        [Tooltip("Effect prefab: particle systems (scaling mode Hierarchy) and an optional point light.")]
        [SerializeField] private GameObject blastEffectPrefab;
        [SerializeField] private CameraRigController cameraRig;

        private BoundedPool<Effect> effects;
        private BoundedPool<AudioSource> voices;
        private BlastController blasts;
        private SandboxBuilder builder;
        private float nextHapticTime;
        private bool playerHaptics = true;

        public int ActiveEffectCount => effects?.ActiveCount ?? 0;
        public int CreatedEffectCount => effects?.CreatedCount ?? 0;
        public int ActiveVoiceCount => voices?.ActiveCount ?? 0;
        public int CreatedVoiceCount => voices?.CreatedCount ?? 0;
        public int EffectBudget => vfx.MaxActiveEffects;
        public int VoiceBudget => sound.MaxVoices;

        /// <summary>The player's vibration setting; vibration also needs to be enabled in <see cref="VfxSettings"/>.</summary>
        public void SetHapticsEnabled(bool enabled) => playerHaptics = enabled;

        public void Initialize(BlastController blastController, SandboxBuilder sandboxBuilder)
        {
            blasts = blastController;
            builder = sandboxBuilder;

            effects = new BoundedPool<Effect>(CreateEffect, effect => effect.Root.SetActive(true), effect => effect.Stop(), vfx.MaxActiveEffects);
            voices = new BoundedPool<AudioSource>(CreateVoice, null, source => source.Stop(), sound.MaxVoices);

            blasts.ChargeDetonated += OnChargeDetonated;
            builder.ModeChanged += OnModeChanged;
            builder.LaunchRestarted += OnLaunchRestarted;
        }

        private void OnDestroy()
        {
            if (blasts != null) blasts.ChargeDetonated -= OnChargeDetonated;
            if (builder == null) return;
            builder.ModeChanged -= OnModeChanged;
            builder.LaunchRestarted -= OnLaunchRestarted;
        }

        private void OnChargeDetonated(int instanceId, Vector3 center, int powerLevel, BlastProfile profile)
        {
            PlayEffect(center, profile.Radius);
            PlaySound(center, powerLevel);
            Shake(center, powerLevel);
            Vibrate();
        }

        private void PlayEffect(Vector3 center, float reach)
        {
            var effect = effects.Get();
            effect.Play(center, reach * vfx.ScalePerReach, Time.time, vfx.FlashLightRangeFactor * reach);
        }

        private void PlaySound(Vector3 center, int powerLevel)
        {
            var clips = sound.BlastClips;
            if (clips == null || clips.Length == 0) return;

            var source = voices.Get();
            source.transform.position = center;
            source.clip = clips[Random.Range(0, clips.Length)];
            source.volume = sound.VolumeFor(powerLevel);
            source.pitch = Random.Range(sound.PitchRange.x, sound.PitchRange.y) * (1.08f - 0.04f * powerLevel); // bigger = deeper
            source.Play();
        }

        private void Shake(Vector3 center, int powerLevel)
        {
            if (cameraRig == null) return;
            var distance = Vector3.Distance(cameraRig.transform.position, center);
            var falloff = Mathf.Clamp01(1f - distance / vfx.ShakeDistance);
            cameraRig.AddShake(vfx.ShakeAtLevel3 * powerLevel / 3f * falloff);
        }

        private void Vibrate()
        {
            if (!vfx.HapticsEnabled || !playerHaptics || Time.unscaledTime < nextHapticTime) return;
            nextHapticTime = Time.unscaledTime + vfx.HapticCooldown;
#if UNITY_ANDROID && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
        }

        private void Update()
        {
            if (effects == null) return;
            var now = Time.time;

            // Walk backwards: releasing removes the item from the active list.
            var active = effects.Active;
            for (var i = active.Count - 1; i >= 0; i--)
            {
                var effect = active[i];
                var age = now - effect.StartTime;
                if (age >= vfx.EffectLifetime) effects.Release(effect);
                else effect.UpdateLight(age, vfx.FlashLightIntensity, vfx.FlashLightDuration);
            }

            var playing = voices.Active;
            for (var i = playing.Count - 1; i >= 0; i--)
                if (!playing[i].isPlaying) voices.Release(playing[i]);
        }

        private void OnModeChanged(SandboxMode mode)
        {
            if (mode == SandboxMode.Build) StopAll();
        }

        private void OnLaunchRestarted() => StopAll();

        private void StopAll()
        {
            effects.ReleaseAll();
            voices.ReleaseAll();
        }

        private Effect CreateEffect()
        {
            var root = Instantiate(blastEffectPrefab, transform);
            root.name = "BlastEffect";
            root.SetActive(false);
            return new Effect(root);
        }

        private AudioSource CreateVoice()
        {
            var go = new GameObject("BlastVoice");
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = sound.SpatialBlend;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 5f;
            source.maxDistance = sound.MaxDistance;
            source.dopplerLevel = 0f;
            return source;
        }

        /// <summary>One pooled effect instance and its parts.</summary>
        private sealed class Effect
        {
            private readonly ParticleSystem[] systems;
            private readonly Light flash;

            public Effect(GameObject root)
            {
                Root = root;
                systems = root.GetComponentsInChildren<ParticleSystem>(true);
                flash = root.GetComponentInChildren<Light>(true);
            }

            public GameObject Root { get; }
            public float StartTime { get; private set; }

            public void Play(Vector3 position, float scale, float startTime, float lightRange)
            {
                StartTime = startTime;
                Root.transform.position = position;
                Root.transform.localScale = Vector3.one * scale;
                if (flash != null)
                {
                    flash.range = lightRange;
                    flash.enabled = true;
                }
                for (var i = 0; i < systems.Length; i++)
                {
                    systems[i].Clear(false);
                    systems[i].Play(false);
                }
            }

            public void UpdateLight(float age, float intensity, float duration)
            {
                if (flash == null || !flash.enabled) return;
                var t = age / duration;
                if (t >= 1f) flash.enabled = false;
                else flash.intensity = intensity * (1f - t) * (1f - t);
            }

            public void Stop()
            {
                for (var i = 0; i < systems.Length; i++) systems[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (flash != null) flash.enabled = false;
                Root.SetActive(false);
            }
        }
    }
}
