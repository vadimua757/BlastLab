using System;
using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Makes a placed object breakable. In build mode and at the start of launch it is kinematic (holds still).
    /// When disturbed, it and every block touching it (and so on) are handed to physics, so nothing is left
    /// floating. Strong impacts cost integrity; at zero the block is replaced by debris chunks from the
    /// <see cref="DebrisPool"/>.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DestructibleBlock : MonoBehaviour
    {
        private const int MaxChunks = 64;

        // Shared scratch buffers (main thread only), so waking and breaking never allocate.
        private static readonly Vector3[] ChunkBuffer = new Vector3[MaxChunks];
        private static readonly Collider[] NeighbourBuffer = new Collider[32];
        private static readonly Stack<DestructibleBlock> WakeQueue = new Stack<DestructibleBlock>(64);

        private BlockIntegrity integrity;
        private GridVector size;
        private float cellSize;
        private DebrisPool debrisPool;
        private DestructionSettings settings;
        private Material debrisMaterial;
        private FractureSet fracture;
        private MaterialKindSettings.Kind kind;
        private Rigidbody body;
        private bool launchActive;

        /// <summary>Raised once when the block breaks. Carries the layout instance id (for challenges).</summary>
        public event Action<int> Broken;

        /// <summary>Raised when the block breaks, for dust and sound: centre, size (world units) and material kind.</summary>
        public event Action<Vector3, Vector3, MaterialKind> Shattered;

        public int InstanceId { get; private set; }
        public BlockIntegrity Integrity => integrity;
        public bool IsBroken => integrity != null && integrity.IsBroken;

        /// <summary>How many debris pieces this block breaks into.</summary>
        public int PieceCount => fracture != null && fracture.Fragments.Count > 0
            ? fracture.Fragments.Count
            : Mathf.Min(MaxChunks, size.X * size.Y * size.Z);

        /// <summary>True while physics moves the block (it was hit or lost its support).</summary>
        public bool IsAwake => body != null && !body.isKinematic;

        /// <summary>Squared speed of an awake, unbroken block; 0 while it holds still. Does not allocate.</summary>
        public float SpeedSqr => IsAwake && gameObject.activeSelf ? body.linearVelocity.sqrMagnitude : 0f;

        public void Initialize(int instanceId, BlockIntegrity blockIntegrity, GridVector unrotatedSize, float gridCellSize,
            DebrisPool pool, DestructionSettings destructionSettings, FractureSet fractureSet, MaterialKindSettings.Kind kindSettings)
        {
            InstanceId = instanceId;
            integrity = blockIntegrity;
            size = unrotatedSize;
            cellSize = gridCellSize;
            debrisPool = pool;
            settings = destructionSettings;
            fracture = fractureSet;
            kind = kindSettings;

            var visual = GetComponentInChildren<Renderer>();
            debrisMaterial = visual != null ? visual.sharedMaterial : null;

            body = GetComponent<Rigidbody>();
            body.mass = Mathf.Max(0.1f, size.X * size.Y * size.Z * settings.MassPerCell);
            body.isKinematic = true;
        }

        /// <summary>Launch starts: the block holds still until something disturbs it.</summary>
        public void EnterLaunch()
        {
            launchActive = true;
        }

        /// <summary>Back to build mode: whole again, still, visible. The caller restores the position.</summary>
        public void ResetState()
        {
            launchActive = false;
            integrity.Reset();
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
            gameObject.SetActive(true);
        }

        /// <summary>Hands this block and every block connected to it by contact to physics.</summary>
        public void Wake()
        {
            if (!CanWake) return;
            MarkAwake();
            WakeQueue.Push(this);
            ProcessWakeQueue();
        }

        private bool CanWake => launchActive && !IsBroken && body.isKinematic && gameObject.activeInHierarchy;

        private void MarkAwake()
        {
            body.isKinematic = false;
            body.WakeUp();
        }

        // Breadth of the structure is walked with an explicit stack instead of recursion,
        // because the neighbour buffer is shared.
        private static void ProcessWakeQueue()
        {
            while (WakeQueue.Count > 0) WakeQueue.Pop().QueueTouchingBlocks();
        }

        /// <summary>Applies game damage; breaks the block when integrity reaches zero.</summary>
        public void ApplyDamage(float amount)
        {
            if (!launchActive) return;
            Wake();
            if (integrity.ApplyDamage(amount)) Break();
        }

        /// <summary>Breaks the block immediately, whatever its integrity.</summary>
        public void Break()
        {
            if (!launchActive || !gameObject.activeSelf) return;
            integrity.ApplyDamage(integrity.Current);

            SpawnDebris();
            QueueTouchingBlocks();       // find the blocks it was holding up or leaning on
            gameObject.SetActive(false);
            ProcessWakeQueue();
            Broken?.Invoke(InstanceId);
            Shattered?.Invoke(BreakCenter, new Vector3(size.X, size.Y, size.Z) * cellSize, kind.kind);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!launchActive) return;

            if (body.isKinematic && collision.relativeVelocity.sqrMagnitude > settings.WakeSpeed * settings.WakeSpeed)
                Wake();

            var damage = (collision.impulse.magnitude - settings.ImpactDamageThreshold) * settings.ImpactDamagePerImpulse;
            if (damage > 0f) ApplyDamage(damage);
        }

        private Vector3 BreakCenter => transform.TransformPoint(new Vector3(0f, size.Y * cellSize * 0.5f, 0f));

        private void SpawnDebris()
        {
            if (debrisPool == null) return;
            if (fracture != null && fracture.Fragments.Count > 0)
            {
                SpawnFragments();
                return;
            }
            if (debrisMaterial == null) return;

            var count = DebrisLayout.FillCellCenters(size, cellSize, ChunkBuffer);
            var chunkSize = cellSize * settings.DebrisScale;
            var velocity = body.isKinematic ? Vector3.zero : body.linearVelocity;
            var center = transform.TransformPoint(new Vector3(0f, size.Y * cellSize * 0.5f, 0f));

            for (var i = 0; i < count; i++)
            {
                var position = transform.TransformPoint(ChunkBuffer[i]);
                var outward = (position - center).normalized;
                var scatter = (outward + UnityEngine.Random.insideUnitSphere * 0.5f) * settings.DebrisScatter;
                debrisPool.Spawn(position, transform.rotation, chunkSize, debrisMaterial, velocity + scatter);
            }
        }

        // Pre-made pieces of this object, each pushed out from the centre a little (lighter pieces fly further later,
        // when the blast push is applied as a speed change to everything that moves).
        private void SpawnFragments()
        {
            var fragments = fracture.Fragments;
            var velocity = body.isKinematic ? Vector3.zero : body.linearVelocity;
            var angular = body.isKinematic ? Vector3.zero : body.angularVelocity;
            var center = BreakCenter;
            var scatter = settings.DebrisScatter;

            for (var i = 0; i < fragments.Count; i++)
            {
                var fragment = fragments[i];
                var position = transform.TransformPoint(fragment.localPosition);
                var outward = position - center;
                outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : UnityEngine.Random.onUnitSphere;
                var push = (outward + UnityEngine.Random.insideUnitSphere * 0.3f) * (scatter * 0.5f);
                debrisPool.SpawnFragment(fragment, transform, velocity + push, angular + UnityEngine.Random.insideUnitSphere * 2f,
                    kind.physics, kind.density);
            }
        }

        // Marks resting blocks that touch this one as awake and queues them, so their own neighbours follow.
        private void QueueTouchingBlocks()
        {
            var halfExtents = new Vector3(size.X, size.Y, size.Z) * (cellSize * 0.5f) + Vector3.one * 0.05f;
            var center = transform.TransformPoint(new Vector3(0f, size.Y * cellSize * 0.5f, 0f));
            var count = Physics.OverlapBoxNonAlloc(center, halfExtents, NeighbourBuffer, transform.rotation,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            for (var i = 0; i < count; i++)
            {
                var other = NeighbourBuffer[i].attachedRigidbody;
                NeighbourBuffer[i] = null;
                if (other == null || other == body || !other.TryGetComponent<DestructibleBlock>(out var block)) continue;
                if (!block.CanWake) continue;

                block.MarkAwake();
                WakeQueue.Push(block);
            }
        }
    }
}
