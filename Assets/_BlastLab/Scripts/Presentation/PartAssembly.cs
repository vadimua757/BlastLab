using System;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Shows the gradual damage of a multi-part object (see <see cref="AssemblyDamageModel"/>): hides parts that shatter
    /// or come off and shows their pieces from the <see cref="DebrisPool"/>, swaps the body mesh for pre-made dent stages.
    /// Thin adapter on the prefab root, next to the root BoxCollider; <see cref="DestructibleBlock"/> drives it.
    /// Passive until <see cref="Initialize"/> (the build ghost instantiates the same prefab). Never creates objects, meshes
    /// or materials, and does not allocate while damage is applied.
    /// </summary>
    public sealed class PartAssembly : MonoBehaviour
    {
        [Tooltip("One per AssemblyConfig part, same order. Each on its own child object (hidden when the part goes).")]
        [SerializeField] private Renderer[] partRenderers = Array.Empty<Renderer>();
        [Tooltip("Body mesh, swapped for AssemblyConfig dent stages.")]
        [SerializeField] private MeshFilter bodyFilter;

        private AssemblyConfig config;
        private AssemblyDamageModel model;
        private DebrisPool pool;
        private DestructionSettings settings;
        private MaterialKindSettings.Kind[] partKinds;
        private Rigidbody body;
        private Mesh intactMesh;
        private Vector3 bodyCenter;

        /// <summary>A glass part shattered while the body still stands: centre, size (world) and material, for sparkle and sound.</summary>
        public event Action<Vector3, Vector3, MaterialKind> PartShattered;

        public bool IsInitialized => model != null;

        /// <summary>The damage state; null until <see cref="Initialize"/>.</summary>
        public AssemblyDamageModel Model => model;

        public AssemblyConfig Config => config;
        public int PartCount => partRenderers.Length;
        public Renderer GetPartRenderer(int index) => partRenderers[index];
        public MeshFilter BodyFilter => bodyFilter;

        /// <summary>Pool pieces of the parts still in place.</summary>
        public int RemainingPieceCount
        {
            get
            {
                if (model == null) return 0;
                var count = 0;
                var parts = config.Parts;
                for (var i = 0; i < parts.Count; i++)
                    if (!model.IsGone(i)) count += parts[i].pieces.Length;
                return count;
            }
        }

        /// <summary>Editor tools only: binds the part renderers (same order as the config's parts) and the body mesh.</summary>
        public void Bind(Renderer[] renderers, MeshFilter body)
        {
            partRenderers = renderers ?? Array.Empty<Renderer>();
            bodyFilter = body;
        }

        /// <summary>
        /// Arms the object. <paramref name="bodyIntegrity"/> is the object's integrity, shared with its
        /// <see cref="DestructibleBlock"/>; <paramref name="tierIntegrity"/> is the durability-tier integrity the part
        /// scales are relative to. Returns false (and stays passive) if the prefab does not match the config.
        /// </summary>
        public bool Initialize(AssemblyConfig assemblyConfig, BlockIntegrity bodyIntegrity, float tierIntegrity, DebrisPool debrisPool,
            MaterialKindSettings kinds, DestructionSettings destructionSettings)
        {
            if (assemblyConfig == null || bodyIntegrity == null) return false;
            if (partRenderers.Length != assemblyConfig.Parts.Count)
            {
                Debug.LogError($"{name}: {partRenderers.Length} part renderers for {assemblyConfig.Parts.Count} parts in {assemblyConfig.name}.", this);
                return false;
            }

            config = assemblyConfig;
            pool = debrisPool;
            settings = destructionSettings;
            body = GetComponent<Rigidbody>();
            intactMesh = bodyFilter != null ? bodyFilter.sharedMesh : null;

            Vector3 extents;
            if (TryGetComponent<BoxCollider>(out var box))
            {
                bodyCenter = box.center;
                extents = box.size * 0.5f;
            }
            else
            {
                var bounds = intactMesh != null ? intactMesh.bounds : new Bounds(Vector3.zero, Vector3.zero);
                bodyCenter = bounds.center;
                extents = bounds.extents;
            }

            var parts = config.Parts;
            partKinds = new MaterialKindSettings.Kind[parts.Count];
            for (var i = 0; i < parts.Count; i++) partKinds[i] = kinds != null ? kinds.Get(parts[i].material) : default;

            model = config.CreateModel(bodyIntegrity, tierIntegrity, bodyCenter, extents);
            return true;
        }

        /// <summary>Applies a Blast Orb at <paramref name="worldCenter"/>. True if the body broke on this call.</summary>
        public bool ApplyBlast(BlastProfile profile, Vector3 worldCenter)
        {
            if (model == null) return false;
            return Handle(model.ApplyBlast(profile, transform.InverseTransformPoint(worldCenter)), true);
        }

        /// <summary>Impact damage to the body. True if the body broke on this call.</summary>
        public bool ApplyImpact(float amount)
        {
            if (model == null) return false;
            return Handle(model.ApplyBodyDamage(amount), true);
        }

        /// <summary>The object breaks as a whole: remaining parts come off (no separate glass effects).</summary>
        public void DetachRemaining()
        {
            if (model == null) return;
            Handle(model.BreakAll(), false);
        }

        /// <summary>Whole again: all parts shown, intact body mesh, full integrity.</summary>
        public void ResetState()
        {
            if (model == null) return;
            model.Reset();
            for (var i = 0; i < partRenderers.Length; i++)
                if (partRenderers[i] != null) partRenderers[i].gameObject.SetActive(true);
            if (bodyFilter != null && intactMesh != null) bodyFilter.sharedMesh = intactMesh;
        }

        private bool Handle(int count, bool effects)
        {
            // Glass sparkle/sound only while the body stands; when it breaks the object's own effect covers it.
            effects = effects && !model.IsBroken;
            var bodyBroken = false;
            for (var i = 0; i < count; i++)
            {
                var e = model.GetEvent(i);
                switch (e.Kind)
                {
                    case AssemblyEventKind.GlassShattered:
                    case AssemblyEventKind.PartDetached:
                        RemovePart(e.PartIndex, effects && e.Kind == AssemblyEventKind.GlassShattered);
                        break;
                    case AssemblyEventKind.BodyStageChanged:
                        ShowStage(e.Stage);
                        break;
                    case AssemblyEventKind.BodyBroken:
                        bodyBroken = true;
                        break;
                }
            }
            return bodyBroken;
        }

        private void ShowStage(int stage)
        {
            var meshes = config.BodyStageMeshes;
            if (bodyFilter == null || meshes.Count == 0 || stage <= 0) return;
            var mesh = meshes[Mathf.Min(stage, meshes.Count) - 1];
            if (mesh != null) bodyFilter.sharedMesh = mesh;
        }

        private void RemovePart(int index, bool effects)
        {
            var renderer = partRenderers[index];
            if (renderer != null) renderer.gameObject.SetActive(false);

            var part = config.Parts[index];
            var kind = partKinds[index];
            if (pool != null && part.pieces.Length > 0)
            {
                var moving = body != null && !body.isKinematic;
                var velocity = moving ? body.linearVelocity : Vector3.zero;
                var angular = moving ? body.angularVelocity : Vector3.zero;
                var center = transform.TransformPoint(bodyCenter);
                var scatter = settings != null ? settings.DebrisScatter * 0.5f : 0.75f;
                var lifetime = kind.LifetimeOr(settings != null ? settings.DebrisLifetime : 0f);
                var shadows = part.material != MaterialKind.Glass;

                for (var p = 0; p < part.pieces.Length; p++)
                {
                    var outward = transform.TransformPoint(part.pieces[p].localPosition) - center;
                    outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : UnityEngine.Random.onUnitSphere;
                    var push = (outward + UnityEngine.Random.insideUnitSphere * 0.3f) * scatter;
                    pool.SpawnFragment(part.pieces[p], transform, velocity + push, angular + UnityEngine.Random.insideUnitSphere * 2f,
                        kind.physics, kind.density, lifetime, shadows);
                }
            }

            if (effects && part.kind == AssemblyPartKind.Glass)
                PartShattered?.Invoke(transform.TransformPoint(part.localCenter),
                    Vector3.Scale(part.localExtents * 2f, transform.lossyScale), part.material);
        }
    }
}
