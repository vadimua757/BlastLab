using System;
using BlastLab.Application;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Splinter particles (TASK 015): one pooled ParticleSystem per material kind that has splinter meshes
    /// (<see cref="MaterialKindSettings.Kind.splinters"/>), made once from a template at scene start. A break shows a burst
    /// in the object's box, a strong hit a cone along the hit surface's normal. Each burst is one Emit call, capped per
    /// burst, per frame and by live particles (<see cref="VfxSettings"/>). Cleared on return to build and on restart.
    /// Without a template or without kinds that have splinters it does nothing. Purely visual: no physics, no shadows.
    /// </summary>
    public sealed class SplinterBurstView : MonoBehaviour
    {
        /// <summary>Where the emitter template lives (made by the tech-art tools).</summary>
        public const string TemplatePath = "Assets/_BlastLab/Prefabs/VFX/SplinterEmitter.prefab";

        private const float ConeAngle = 35f;
        private const float ConeRadius = 0.05f;
        private const float BoxFill = 0.8f;
        // Break bursts: the box emits along its local +Z, turned to point up; this much of each direction is random,
        // so the splinters puff up and out rather than shooting one way (0 = straight up, 1 = any direction).
        private const float BreakSpread = 0.75f;
        // Slowest splinter of a burst as a share of the look's speed.
        private const float SlowestShare = 0.35f;
        // Local +Z to world up (local Y becomes world -Z): the box scale below swaps Y and Z to match.
        private static readonly Quaternion Upward = Quaternion.Euler(-90f, 0f, 0f);

        [Tooltip("Prefab with a ParticleSystem (world space, mesh render mode, no collision, gravity, size to 0 over life). " +
                 "Meshes, material, lifetime, size and caps come from MaterialKindSettings. Empty = no splinters.")]
        [SerializeField] private GameObject emitterTemplate;

        private SandboxView view;
        private SandboxBuilder builder;
        private VfxSettings vfx;
        // Indexed by (int)MaterialKind; null where the kind has no splinters.
        private ParticleSystem[] systems = Array.Empty<ParticleSystem>();
        private Transform[] emitters = Array.Empty<Transform>();
        private SplinterLook[] looks = Array.Empty<SplinterLook>();
        private int[] kindCaps = Array.Empty<int>();
        private int emitterCount;
        private int frame = -1;
        private int emittedThisFrame;
        private bool initialized;

        /// <summary>Kinds that have an emitter.</summary>
        public int EmitterCount => emitterCount;

        /// <summary>Splinters alive now, all kinds. Does not allocate.</summary>
        public int LiveParticles
        {
            get
            {
                var live = 0;
                for (var i = 0; i < systems.Length; i++)
                    if (systems[i] != null) live += systems[i].particleCount;
                return live;
            }
        }

        /// <summary>Splinters started in the current frame.</summary>
        public int EmittedThisFrame
        {
            get
            {
                SyncFrame();
                return emittedThisFrame;
            }
        }

        public bool HasEmitter(MaterialKind kind)
        {
            var index = (int)kind;
            return index >= 0 && index < systems.Length && systems[index] != null;
        }

        /// <summary>Uses the template assigned in the scene.</summary>
        public void Initialize(SandboxView sandboxView, SandboxBuilder sandboxBuilder, MaterialKindSettings kinds, VfxSettings vfxSettings) =>
            Initialize(sandboxView, sandboxBuilder, kinds, vfxSettings, emitterTemplate);

        /// <summary>
        /// Builds the emitters from <paramref name="template"/> and subscribes to <paramref name="sandboxView"/> (breaks and
        /// chips) and <paramref name="sandboxBuilder"/> (clear on build and restart). Either may be null (tests call
        /// <see cref="PlayBreak"/> and <see cref="PlayHit"/> directly). Once per scene.
        /// </summary>
        public void Initialize(SandboxView sandboxView, SandboxBuilder sandboxBuilder, MaterialKindSettings kinds,
            VfxSettings vfxSettings, GameObject template)
        {
            if (initialized) return;
            initialized = true;
            vfx = vfxSettings;
            if (template != null && kinds != null && vfx != null) BuildEmitters(kinds, template);

            view = sandboxView;
            builder = sandboxBuilder;
            if (view != null)
            {
                view.BlockShattered += PlayBreak;
                view.BlockChipped += PlayHit;
            }
            if (builder != null)
            {
                builder.ModeChanged += OnModeChanged;
                builder.LaunchRestarted += Clear;
            }
        }

        private void OnDestroy()
        {
            if (view != null)
            {
                view.BlockShattered -= PlayBreak;
                view.BlockChipped -= PlayHit;
            }
            if (builder == null) return;
            builder.ModeChanged -= OnModeChanged;
            builder.LaunchRestarted -= Clear;
        }

        /// <summary>Splinters of a break: a burst in the object's box, more for bigger objects.</summary>
        public void PlayBreak(Vector3 center, Vector3 size, MaterialKind kind)
        {
            if (!TryGet(kind, out var system, out var look, out var emitter, out var kindCap)) return;
            var requested = SplinterCount.BreakBurst(size.x * size.y * size.z, look.breakBase, look.breakPerCubicMetre, look.breakMax);
            var count = Allowed(requested, system, kindCap);
            if (count == 0) return;

            emitter.SetPositionAndRotation(center, Upward);
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(size.x, size.z, size.y) * BoxFill;
            shape.sphericalDirectionAmount = BreakSpread;
            var main = system.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(look.speed * SlowestShare, look.speed);
            Emit(system, count);
        }

        /// <summary>Splinters of a strong hit without a break: a cone along the outward <paramref name="normal"/>.</summary>
        public void PlayHit(Vector3 point, Vector3 normal, float strength01, MaterialKind kind)
        {
            if (!TryGet(kind, out var system, out var look, out var emitter, out var kindCap)) return;
            var requested = SplinterCount.HitBurst(strength01, look.hitMin, look.hitMax);
            var count = Allowed(requested, system, kindCap);
            if (count == 0) return;

            var direction = normal.sqrMagnitude > 1e-8f ? normal : Vector3.up;
            emitter.SetPositionAndRotation(point, Quaternion.LookRotation(direction));
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = ConeAngle;
            shape.radius = ConeRadius;
            shape.scale = Vector3.one;
            shape.sphericalDirectionAmount = 0f;
            var main = system.main;
            var speed = look.speed * (0.6f + 0.4f * Mathf.Clamp01(strength01));
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * SlowestShare, speed);
            Emit(system, count);
        }

        /// <summary>Removes every splinter at once (back to build, restart).</summary>
        public void Clear()
        {
            for (var i = 0; i < systems.Length; i++)
                if (systems[i] != null) systems[i].Clear(true);
        }

        private void OnModeChanged(SandboxMode mode)
        {
            if (mode == SandboxMode.Build) Clear();
        }

        private bool TryGet(MaterialKind kind, out ParticleSystem system, out SplinterLook look, out Transform emitter, out int kindCap)
        {
            var index = (int)kind;
            if (index < 0 || index >= systems.Length || systems[index] == null)
            {
                system = null;
                look = default;
                emitter = null;
                kindCap = 0;
                return false;
            }
            system = systems[index];
            look = looks[index];
            emitter = emitters[index];
            kindCap = kindCaps[index];
            return true;
        }

        // Caps: per burst, per frame (whole scene), live of this kind and live of all kinds.
        private int Allowed(int requested, ParticleSystem system, int kindCap)
        {
            SyncFrame();
            var count = Math.Min(requested, vfx.MaxSplinterPerBurst);
            count = Math.Min(count, vfx.MaxSplinterPerFrame - emittedThisFrame);
            count = Math.Min(count, kindCap - system.particleCount);
            count = Math.Min(count, vfx.MaxSplinterParticles - LiveParticles);
            return count > 0 ? count : 0;
        }

        private void Emit(ParticleSystem system, int count)
        {
            system.Emit(count);
            emittedThisFrame += count;
        }

        private void SyncFrame()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            emittedThisFrame = 0;
        }

        private void BuildEmitters(MaterialKindSettings kinds, GameObject template)
        {
            var values = (MaterialKind[])Enum.GetValues(typeof(MaterialKind));
            var size = 0;
            foreach (var kind in values) size = Math.Max(size, (int)kind + 1);
            systems = new ParticleSystem[size];
            emitters = new Transform[size];
            looks = new SplinterLook[size];
            kindCaps = new int[size];

            foreach (var kind in values)
            {
                if ((int)kind < 0 || !kinds.Has(kind)) continue;
                var look = kinds.Get(kind).splinters;
                if (!look.IsEnabled) continue;

                var instance = Instantiate(template, transform);
                instance.name = $"Splinters_{kind}";
                instance.SetActive(true);
                var system = instance.GetComponentInChildren<ParticleSystem>(true);
                if (system == null)
                {
                    Debug.LogError("SplinterBurstView: the emitter template has no ParticleSystem.", this);
                    Destroy(instance);
                    continue;
                }

                var cap = look.maxLive > 0 ? Math.Min(look.maxLive, vfx.MaxSplinterParticles) : vfx.MaxSplinterParticles;
                Configure(system, look, cap);
                var index = (int)kind;
                systems[index] = system;
                emitters[index] = system.transform;
                looks[index] = look;
                kindCaps[index] = cap;
                emitterCount++;
            }
        }

        // Sets what must hold whatever the template says, then plays it with emission off (bursts are Emit calls) and
        // warms it up so the first real burst does not allocate.
        private static void Configure(ParticleSystem system, SplinterLook look, int cap)
        {
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Math.Max(1, cap);
            if (look.lifetime > 0f) main.startLifetime = Mathf.Min(look.lifetime, 2.5f);
            if (look.size.y > 0f) main.startSize = new ParticleSystem.MinMaxCurve(Mathf.Max(0f, look.size.x), look.size.y);
            main.startSpeed = 1f; // set per burst (a range up to the look's speed)
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = true;
            var collision = system.collision;
            collision.enabled = false;

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                var count = 0;
                for (var i = 0; i < look.meshes.Length; i++)
                    if (look.meshes[i] != null) count++;
                var meshes = new Mesh[count];
                count = 0;
                for (var i = 0; i < look.meshes.Length; i++)
                    if (look.meshes[i] != null) meshes[count++] = look.meshes[i];
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.SetMeshes(meshes);
                renderer.sharedMaterial = look.material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            system.Play(true);
            system.Emit(1);
            system.Clear(true);
        }
    }
}
