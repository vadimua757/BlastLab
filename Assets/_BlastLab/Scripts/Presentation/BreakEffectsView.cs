using BlastLab.Application;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Dust, chips and a break sound whenever a block breaks, coloured and voiced by its material kind
    /// (concrete dust, cement cloud, wood chips, cardboard scraps, metal sparks). Effects and voices come from
    /// fixed-size pools created at scene start.
    /// </summary>
    public sealed class BreakEffectsView : MonoBehaviour
    {
        [SerializeField] private VfxSettings vfx;
        [SerializeField] private SoundSettings sound;
        [SerializeField] private MaterialKindSettings materialKinds;
        [Tooltip("Prefab with two particle systems named Dust and Chips (scaling mode Hierarchy).")]
        [SerializeField] private GameObject breakEffectPrefab;

        private BoundedPool<Effect> effects;
        private BoundedPool<AudioSource> voices;
        private SandboxView view;
        private SandboxBuilder builder;
        private int soundsThisFrame;
        private int soundFrame = -1;

        public int ActiveEffectCount => effects?.ActiveCount ?? 0;
        public int CreatedEffectCount => effects?.CreatedCount ?? 0;
        public int EffectBudget => vfx.MaxBreakEffects;

        public void Initialize(SandboxView sandboxView, SandboxBuilder sandboxBuilder)
        {
            view = sandboxView;
            builder = sandboxBuilder;
            effects = new BoundedPool<Effect>(CreateEffect, e => e.Root.SetActive(true), e => e.Stop(), vfx.MaxBreakEffects);
            voices = new BoundedPool<AudioSource>(CreateVoice, null, s => s.Stop(), sound.MaxVoices);

            view.BlockShattered += OnBlockShattered;
            builder.ModeChanged += OnModeChanged;
            builder.LaunchRestarted += StopAll;
        }

        private void OnDestroy()
        {
            if (view != null) view.BlockShattered -= OnBlockShattered;
            if (builder == null) return;
            builder.ModeChanged -= OnModeChanged;
            builder.LaunchRestarted -= StopAll;
        }

        private void OnBlockShattered(Vector3 center, Vector3 size, MaterialKind kind)
        {
            var settings = materialKinds.Get(kind);
            effects.Get().Play(center, size, settings, Time.time);
            PlaySound(center, settings);
        }

        private void PlaySound(Vector3 center, MaterialKindSettings.Kind settings)
        {
            if (settings.breakClips == null || settings.breakClips.Length == 0) return;
            if (soundFrame != Time.frameCount)
            {
                soundFrame = Time.frameCount;
                soundsThisFrame = 0;
            }
            if (soundsThisFrame >= vfx.MaxBreakSoundsPerFrame) return;
            soundsThisFrame++;

            var source = voices.Get();
            source.transform.position = center;
            source.clip = settings.breakClips[Random.Range(0, settings.breakClips.Length)];
            source.volume = settings.volume;
            source.pitch = Random.Range(0.9f, 1.1f);
            source.Play();
        }

        private void Update()
        {
            if (effects == null) return;
            var now = Time.time;
            var active = effects.Active;
            for (var i = active.Count - 1; i >= 0; i--)
                if (now - active[i].StartTime >= vfx.EffectLifetime) effects.Release(active[i]);

            var playing = voices.Active;
            for (var i = playing.Count - 1; i >= 0; i--)
                if (!playing[i].isPlaying) voices.Release(playing[i]);
        }

        private void OnModeChanged(SandboxMode mode)
        {
            if (mode == SandboxMode.Build) StopAll();
        }

        private void StopAll()
        {
            effects.ReleaseAll();
            voices.ReleaseAll();
        }

        private Effect CreateEffect()
        {
            var root = Instantiate(breakEffectPrefab, transform);
            root.name = "BreakEffect";
            root.SetActive(false);
            return new Effect(root);
        }

        private AudioSource CreateVoice()
        {
            var go = new GameObject("BreakVoice");
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = sound.SpatialBlend;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 3f;
            source.maxDistance = sound.MaxDistance;
            source.dopplerLevel = 0f;
            return source;
        }

        /// <summary>One pooled break effect: a dust cloud and flying chips, tinted per material.</summary>
        private sealed class Effect
        {
            private readonly ParticleSystem dust;
            private readonly ParticleSystem chips;

            public Effect(GameObject root)
            {
                Root = root;
                dust = root.transform.Find("Dust").GetComponent<ParticleSystem>();
                chips = root.transform.Find("Chips").GetComponent<ParticleSystem>();
            }

            public GameObject Root { get; }
            public float StartTime { get; private set; }

            public void Play(Vector3 center, Vector3 size, MaterialKindSettings.Kind settings, float startTime)
            {
                StartTime = startTime;
                Root.transform.position = center;
                // Authored for a 1 m object.
                Root.transform.localScale = Vector3.one * Mathf.Clamp((size.x + size.y + size.z) / 3f, 0.4f, 2.5f);

                var dustMain = dust.main;
                var dustColor = settings.dustColor;
                dustColor.a *= settings.dust;
                dustMain.startColor = dustColor;
                var chipsMain = chips.main;
                chipsMain.startColor = settings.chipColor;

                dust.Clear(false);
                chips.Clear(false);
                if (settings.dust > 0.01f) dust.Play(false);
                chips.Play(false);
            }

            public void Stop()
            {
                dust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                chips.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                Root.SetActive(false);
            }
        }
    }
}
