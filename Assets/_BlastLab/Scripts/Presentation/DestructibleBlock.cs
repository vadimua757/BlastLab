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
    /// <see cref="DebrisPool"/>. Multi-part objects (car, bicycle) also have a <see cref="PartAssembly"/>: blasts and
    /// impacts then dent the body and knock parts off first, and the body breaks last.
    /// TASK 015: the last hit point picks the side variant of the fracture set, and strong hits that do not break the
    /// object knock a few small physical chips off it (material kinds with a chip set) within the per-object piece limit
    /// and the pool reserve, and raise <see cref="Chipped"/> for splinter particles.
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
        private PartAssembly assembly;
        private bool launchActive;
        private bool hasChipEffects;
        // Last damaging hit in object space: point on the surface and the direction chips fly off (TASK 015).
        private bool hasHit;
        private Vector3 lastHitLocal;
        private Vector3 lastHitNormalLocal;
        // Side the break variant is picked for: blasts, and collisions from the side until a blast hits (landings never).
        private bool hasVariantHit;
        private bool variantFromBlast;
        private Vector3 variantHitLocal;
        private float lastChipTime = float.NegativeInfinity;
        private int brokenVariant = -1;

        /// <summary>Raised once when the block breaks. Carries the layout instance id (for challenges).</summary>
        public event Action<int> Broken;

        /// <summary>
        /// Raised when the block breaks, for dust, sound and splinters: centre, size of its world-axis-aligned box (world
        /// units, rotation included) and material kind.
        /// </summary>
        public event Action<Vector3, Vector3, MaterialKind> Shattered;

        /// <summary>
        /// Raised when a strong hit chips the block without breaking it, for splinters: hit point, outward surface normal
        /// (world), hit strength 0..1 and material kind. Raised even when no physical chip fits (pool full).
        /// </summary>
        public event Action<Vector3, Vector3, float, MaterialKind> Chipped;

        public int InstanceId { get; private set; }
        public BlockIntegrity Integrity => integrity;
        public bool IsBroken => integrity != null && integrity.IsBroken;

        /// <summary>
        /// How many debris pieces this block breaks into now (the pieces of the side variant for the last hit, or of the
        /// variant it broke with, plus the parts still attached). Physical chips are not included: see <see cref="ChipsSpawned"/>.
        /// </summary>
        public int PieceCount => BodyPieceCount + (assembly != null ? assembly.RemainingPieceCount : 0);

        /// <summary>Physical chips this block made since its last reset (strong hits and its break).</summary>
        public int ChipsSpawned { get; private set; }

        /// <summary>Variant of the fracture set used now: the one it broke with, or the one the last hit points at.</summary>
        public int CurrentVariant => IsBroken && brokenVariant >= 0 ? brokenVariant : PickVariant();

        private bool HasFragments => fracture != null && fracture.Fragments.Count > 0;

        private int BodyPieceCount => HasFragments ? fracture.CountOf(CurrentVariant) : CellChunkCount;

        private int CellChunkCount => Mathf.Min(MaxChunks, size.X * size.Y * size.Z);

        // Pieces the break needs (before it: the largest variant; after it: the one used), detached parts included.
        private int ReservedBreakPieces =>
            (HasFragments ? (IsBroken ? BodyPieceCount : fracture.MaxPiecesPerBreak) : CellChunkCount)
            + (assembly != null && assembly.Config != null ? assembly.Config.PieceCount : 0);

        private Vector3 LocalCenter => new Vector3(0f, size.Y * cellSize * 0.5f, 0f);

        /// <summary>The pre-made pieces this block breaks into (null = cell chunks). Read only.</summary>
        public FractureSet Fracture => fracture;

        /// <summary>Gradual damage of a multi-part object; null for ordinary blocks.</summary>
        public PartAssembly Assembly => assembly;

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
            hasChipEffects = kind.HasChips || kind.splinters.IsEnabled;

            var visual = GetComponentInChildren<Renderer>();
            debrisMaterial = visual != null ? visual.sharedMaterial : null;

            body = GetComponent<Rigidbody>();
            body.mass = Mathf.Max(0.1f, size.X * size.Y * size.Z * settings.MassPerCell);
            body.isKinematic = true;
        }

        /// <summary>
        /// Makes this a multi-part object. <paramref name="partAssembly"/> must already be initialized with this block's
        /// integrity (see <see cref="PartAssembly.Initialize"/>).
        /// </summary>
        public void AttachAssembly(PartAssembly partAssembly)
        {
            assembly = partAssembly != null && partAssembly.IsInitialized ? partAssembly : null;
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
            hasHit = false;
            hasVariantHit = false;
            variantFromBlast = false;
            brokenVariant = -1;
            ChipsSpawned = 0;
            lastChipTime = float.NegativeInfinity;
            integrity.Reset();
            if (assembly != null) assembly.ResetState();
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

        /// <summary>
        /// Applies game damage; breaks the block when integrity reaches zero. A multi-part object takes it on the body
        /// (dent stages may knock parts off).
        /// </summary>
        public void ApplyDamage(float amount)
        {
            if (!launchActive) return;
            Wake();
            var breaks = assembly != null ? assembly.ApplyImpact(amount) : integrity.ApplyDamage(amount);
            if (breaks) Break();
            else TryChip(amount);
        }

        /// <summary>
        /// Applies one Blast Orb centred at <paramref name="center"/>; <paramref name="closestPoint"/> is the closest point of
        /// this block's collider to it. Ordinary blocks take the damage at that point; a multi-part object shares it out
        /// between its parts and body by their own distances.
        /// </summary>
        public void ApplyBlast(BlastProfile profile, Vector3 center, Vector3 closestPoint)
        {
            if (!launchActive) return;
            BlastResolver.Evaluate(profile, center, closestPoint, out var damage, out _);
            if (damage > 0f)
            {
                RecordHit(closestPoint, center - closestPoint);
                RecordVariantHit(closestPoint, true);
            }

            if (assembly == null)
            {
                ApplyDamage(damage);
                return;
            }

            Wake();
            if (assembly.ApplyBlast(profile, center)) Break();
            else TryChip(damage);
        }

        /// <summary>Breaks the block immediately, whatever its integrity.</summary>
        public void Break()
        {
            if (!launchActive || !gameObject.activeSelf) return;
            integrity.ApplyDamage(integrity.Current);
            brokenVariant = HasFragments ? PickVariant() : 0;

            if (assembly != null) assembly.DetachRemaining(); // parts still attached fly off first
            SpawnDebris();
            SpawnChips(RandomChipCount());   // after the break pieces: chips only take what is left
            QueueTouchingBlocks();       // find the blocks it was holding up or leaning on
            gameObject.SetActive(false);
            ProcessWakeQueue();
            Broken?.Invoke(InstanceId);
            Shattered?.Invoke(BreakCenter, WorldBoxSize(), kind.kind);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!launchActive) return;

            if (body.isKinematic && collision.relativeVelocity.sqrMagnitude > settings.WakeSpeed * settings.WakeSpeed)
                Wake();

            var damage = assembly != null
                ? AssemblyImpactDamage(collision.impulse.magnitude)
                : (collision.impulse.magnitude - settings.ImpactDamageThreshold) * settings.ImpactDamagePerImpulse;
            if (!(damage > 0f)) return;
            if (collision.contactCount > 0)
            {
                // The contact normal points into this block, so its negative points into the other collider (down into
                // the ground on a landing). Chips fly away from the block's centre instead, sideways and up.
                var point = collision.GetContact(0).point;
                RecordHit(point, OutwardFromCenter(point));
                if (IsSideContact(collision.GetContact(0).normal)) RecordVariantHit(point, false);
            }
            ApplyDamage(damage);
        }

        // Horizontal direction from the block's centre to the point plus some lift; straight up when right above/below.
        private Vector3 OutwardFromCenter(Vector3 worldPoint)
        {
            var offset = worldPoint - BreakCenter;
            offset.y = 0f;
            var length = offset.magnitude;
            var outward = length > 1e-4f ? offset / length : Vector3.zero;
            return (outward + Vector3.up * 0.6f).normalized;
        }

        // A hit from the side (not a landing on the ground or something landing on top).
        private static bool IsSideContact(Vector3 normal) => normal.y * normal.y < 0.25f * normal.sqrMagnitude;

        // Remembers where the last damaging hit landed (object space) and which way chips fly; the direction is kept in
        // the upper hemisphere so chips never start inside the ground.
        private void RecordHit(Vector3 worldPoint, Vector3 worldOutward)
        {
            hasHit = true;
            if (worldOutward.y < 0f) worldOutward.y = -worldOutward.y;
            lastHitLocal = transform.InverseTransformPoint(worldPoint);
            lastHitNormalLocal = worldOutward.sqrMagnitude > 1e-8f
                ? transform.InverseTransformDirection(worldOutward).normalized
                : transform.InverseTransformDirection(Vector3.up);
        }

        // The break variant follows blasts; a side collision counts only until the first blast hit.
        private void RecordVariantHit(Vector3 worldPoint, bool fromBlast)
        {
            if (!fromBlast && variantFromBlast) return;
            hasVariantHit = true;
            variantFromBlast |= fromBlast;
            variantHitLocal = transform.InverseTransformPoint(worldPoint);
        }

        private int PickVariant() =>
            HasFragments ? fracture.PickVariant(hasVariantHit ? variantHitLocal - LocalCenter : Vector3.zero) : 0;

        // Size of the block's world-axis-aligned box: yaw (or any rotation) swaps and mixes the axes.
        private Vector3 WorldBoxSize()
        {
            var r = transform.rotation;
            var sx = size.X * cellSize;
            var sy = size.Y * cellSize;
            var sz = size.Z * cellSize;
            return Abs(r * Vector3.right) * sx + Abs(r * Vector3.up) * sy + Abs(r * Vector3.forward) * sz;
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        // A strong hit that did not break the block: a few physical chips (within budget) and the Chipped event.
        private void TryChip(float damage)
        {
            if (!hasChipEffects || !(damage >= settings.ChipHitDamage) || !gameObject.activeSelf) return;
            var now = Time.time;
            if (now - lastChipTime < settings.ChipHitCooldown) return;
            lastChipTime = now;

            SpawnChips(RandomChipCount());
            HitPose(out var point, out var normal);
            Chipped?.Invoke(point, normal, SplinterCount.Strength01(damage, settings.ChipHitDamage), kind.kind);
        }

        private int RandomChipCount() => UnityEngine.Random.Range(settings.ChipsPerHitMin, settings.ChipsPerHitMax + 1);

        // World point and chip direction of the last hit (never downward: the block may have turned since); the top of the
        // block when it was never hit.
        private void HitPose(out Vector3 point, out Vector3 normal)
        {
            if (hasHit)
            {
                point = transform.TransformPoint(lastHitLocal);
                normal = transform.TransformDirection(lastHitNormalLocal);
                if (normal.y < 0f) normal.y = -normal.y;
                return;
            }
            point = transform.TransformPoint(new Vector3(0f, size.Y * cellSize, 0f));
            normal = Vector3.up;
        }

        // Small chips from the material's chip set at the hit point, only as many as the piece limit, the pool reserve
        // and the per-frame cap allow (0 when the pool is nearly full: then only particles show).
        private void SpawnChips(int requested)
        {
            if (!kind.HasChips || debrisPool == null || requested <= 0) return;
            var allowed = ChipBudget.Allowed(requested, settings.MaxPiecesPerObject, ReservedBreakPieces, ChipsSpawned,
                debrisPool.FreeCount, settings.ChipPoolReserve, settings.MaxChipsPerFrame - debrisPool.ChipsThisFrame);
            if (allowed == 0) return;

            HitPose(out var point, out var normal);
            var chips = kind.chipSet.Fragments;
            var velocity = body.isKinematic ? Vector3.zero : body.linearVelocity;
            var speed = settings.ChipMaxSpeed * 0.5f;
            for (var i = 0; i < allowed; i++)
            {
                var chip = chips[UnityEngine.Random.Range(0, chips.Count)];
                // Outside the block and the thing it hit: along the outward direction and a little up, never lower.
                var jitter = UnityEngine.Random.insideUnitSphere * 0.04f;
                jitter.y = Mathf.Abs(jitter.y);
                var position = point + normal * 0.08f + Vector3.up * 0.05f + jitter;
                var push = (normal + UnityEngine.Random.insideUnitSphere * 0.6f) * speed;
                if (push.y < 0f) push.y = -push.y;
                if (debrisPool.TrySpawnChip(chip, position, UnityEngine.Random.rotation, debrisMaterial, velocity + push,
                        kind.physics, kind.density, settings.ChipLifetime))
                    ChipsSpawned++;
            }
        }

        // Multi-part objects are heavy (mass grows with the footprint), so their impact damage comes from the speed change
        // of the hit, not the raw impulse, and one hit never takes more than a share of the body: a landing after a push
        // cannot finish a body the blast only dented.
        private float AssemblyImpactDamage(float impulse) =>
            ImpactDamage.FromSpeedChange(body.mass > 0f ? impulse / body.mass : 0f, settings.AssemblyImpactSpeedThreshold,
                settings.AssemblyImpactDamagePerSpeed, settings.AssemblyImpactMaxShare * integrity.Max);

        private Vector3 BreakCenter => transform.TransformPoint(new Vector3(0f, size.Y * cellSize * 0.5f, 0f));

        private void SpawnDebris()
        {
            if (debrisPool == null) return;
            if (HasFragments)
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
            var variant = brokenVariant >= 0 ? brokenVariant : 0;
            var count = fracture.CountOf(variant);
            var velocity = body.isKinematic ? Vector3.zero : body.linearVelocity;
            var angular = body.isKinematic ? Vector3.zero : body.angularVelocity;
            var center = BreakCenter;
            var scatter = settings.DebrisScatter;

            for (var i = 0; i < count; i++)
            {
                var index = fracture.FragmentIndex(variant, i);
                if ((uint)index >= (uint)fragments.Count) continue; // Validate Catalog reports bad indices
                var fragment = fragments[index];
                var position = transform.TransformPoint(fragment.localPosition);
                var outward = position - center;
                outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : UnityEngine.Random.onUnitSphere;
                var push = (outward + UnityEngine.Random.insideUnitSphere * 0.3f) * (scatter * 0.5f);
                debrisPool.SpawnFragment(fragment, transform, velocity + push, angular + UnityEngine.Random.insideUnitSphere * 2f,
                    kind.physics, kind.density, kind.LifetimeOr(settings.DebrisLifetime), kind.kind != MaterialKind.Glass);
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
