using BlastLab.Simulation;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Fixed set of debris pieces with physics, created once at scene start. A piece is either a pre-made fracture
    /// fragment (mesh, materials, collider and mass taken from a <see cref="FractureSet"/>) or a simple chunk.
    /// Pieces are handed out in a ring: when all are busy the oldest is reused, so breaking never creates objects or
    /// garbage. A piece lies where it fell for its lifetime (per piece: a material such as glass may vanish sooner than
    /// the default), then shrinks away.
    /// </summary>
    public sealed class DebrisPool : MonoBehaviour
    {
        [Tooltip("Irregular shapes for simple chunks (objects without a fracture set). Empty = plain cubes.")]
        [SerializeField] private Mesh[] chunkMeshes;

        private DestructionSettings settings;
        private Mesh cubeMesh;
        private GameObject[] objects;
        private Transform[] transforms;
        private Rigidbody[] bodies;
        private BoxCollider[] colliders;
        private MeshRenderer[] renderers;
        private MeshFilter[] filters;
        private float[] spawnTimes;
        private float[] lifetimes;
        private bool[] shadowsOff;
        private Vector3[] scales;
        private int next;
        // One-material array reused for simple chunks and chips, so a slot never keeps a previous piece's second material.
        private readonly Material[] singleMaterial = new Material[1];
        private int chipFrame = -1;
        private int chipsThisFrame;

        /// <summary>Number of pieces created. Fixed after <see cref="Initialize"/>.</summary>
        public int Capacity => objects?.Length ?? 0;

        /// <summary>Pieces currently visible.</summary>
        public int ActiveCount { get; private set; }

        /// <summary>Pieces not in use.</summary>
        public int FreeCount => Capacity - ActiveCount;

        /// <summary>Physical chips started in the current frame (TASK 015).</summary>
        public int ChipsThisFrame
        {
            get
            {
                SyncChipFrame();
                return chipsThisFrame;
            }
        }

        public void Initialize(DestructionSettings destructionSettings)
        {
            settings = destructionSettings;
            var capacity = settings.DebrisCapacity;

            objects = new GameObject[capacity];
            transforms = new Transform[capacity];
            bodies = new Rigidbody[capacity];
            colliders = new BoxCollider[capacity];
            renderers = new MeshRenderer[capacity];
            filters = new MeshFilter[capacity];
            spawnTimes = new float[capacity];
            lifetimes = new float[capacity];
            shadowsOff = new bool[capacity];
            scales = new Vector3[capacity];

            for (var i = 0; i < capacity; i++)
            {
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.name = "Debris";
                piece.transform.SetParent(transform, false);
                var body = piece.AddComponent<Rigidbody>();
                body.mass = 0.3f;
                // Thin boards and chips are fast after a blast: speculative contacts keep them from sinking into the ground.
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

                objects[i] = piece;
                transforms[i] = piece.transform;
                bodies[i] = body;
                colliders[i] = piece.GetComponent<BoxCollider>();
                renderers[i] = piece.GetComponent<MeshRenderer>();
                filters[i] = piece.GetComponent<MeshFilter>();
                piece.SetActive(false);
            }
            cubeMesh = filters[0].sharedMesh;
        }

        /// <summary>Shows a simple chunk (objects without a fracture set).</summary>
        public void Spawn(Vector3 position, Quaternion rotation, float size, Material material, Vector3 velocity)
        {
            var i = Take();
            if (i < 0) return;

            filters[i].sharedMesh = chunkMeshes != null && chunkMeshes.Length > 0
                ? chunkMeshes[Random.Range(0, chunkMeshes.Length)]
                : cubeMesh;
            SetSingleMaterial(i, material);
            colliders[i].center = Vector3.zero;
            colliders[i].size = Vector3.one;
            colliders[i].sharedMaterial = null;
            bodies[i].mass = 0.3f;
            Show(i, position, rotation, Vector3.one * size, velocity, Random.insideUnitSphere * 4f, 0f, true);
        }

        /// <summary>
        /// Shows one pre-made fragment placed relative to <paramref name="origin"/> (the broken object's pivot).
        /// <paramref name="density"/> turns the fragment's volume into mass. Lies for the default debris lifetime.
        /// </summary>
        public void SpawnFragment(in FractureSet.Fragment fragment, Transform origin, Vector3 velocity, Vector3 angularVelocity,
            PhysicsMaterial physics, float density) =>
            SpawnFragment(fragment, origin, velocity, angularVelocity, physics, density, 0f, true);

        /// <summary>
        /// Same as the other overload, with this piece's own <paramref name="lifetime"/> in seconds (0 or less = the default
        /// debris lifetime, see <see cref="MaterialKindSettings.Kind.LifetimeOr"/>). <paramref name="castShadows"/> false
        /// turns the piece's shadow off while it is shown (small see-through glass shards); a reused slot gets it back.
        /// </summary>
        public void SpawnFragment(in FractureSet.Fragment fragment, Transform origin, Vector3 velocity, Vector3 angularVelocity,
            PhysicsMaterial physics, float density, float lifetime, bool castShadows = true)
        {
            var i = Take();
            if (i < 0) return;

            filters[i].sharedMesh = fragment.mesh;
            renderers[i].sharedMaterials = fragment.materials;
            colliders[i].center = fragment.colliderCenter;
            colliders[i].size = fragment.colliderSize;
            colliders[i].sharedMaterial = physics;
            bodies[i].mass = Mathf.Max(0.05f, fragment.volume * density);
            Show(i, origin.TransformPoint(fragment.localPosition), origin.rotation * fragment.localRotation,
                fragment.localScale, velocity, angularVelocity, lifetime, castShadows);
        }

        /// <summary>
        /// Shows one small physical chip (TASK 015) at a world pose, only in a free slot: it never reuses a piece in use.
        /// Fails (returns false, shows nothing) when <see cref="FreeCount"/> is at or below
        /// <see cref="DestructionSettings.ChipPoolReserve"/> or <see cref="DestructionSettings.MaxChipsPerFrame"/> chips
        /// already started this frame. <paramref name="material"/> null = the fragment's own materials. Chips cast no
        /// shadow; <paramref name="lifetime"/> 0 or less = <see cref="DestructionSettings.ChipLifetime"/>. Does not allocate.
        /// </summary>
        public bool TrySpawnChip(in FractureSet.Fragment fragment, Vector3 position, Quaternion rotation, Material material,
            Vector3 velocity, PhysicsMaterial physics, float density, float lifetime)
        {
            if (objects == null || fragment.mesh == null) return false;
            SyncChipFrame();
            if (chipsThisFrame >= settings.MaxChipsPerFrame) return false;
            if (FreeCount <= settings.ChipPoolReserve) return false;

            var i = TakeFree();
            if (i < 0) return false;
            chipsThisFrame++;

            filters[i].sharedMesh = fragment.mesh;
            if (material != null) SetSingleMaterial(i, material);
            else renderers[i].sharedMaterials = fragment.materials;
            colliders[i].center = fragment.colliderCenter;
            colliders[i].size = fragment.colliderSize;
            colliders[i].sharedMaterial = physics;
            bodies[i].mass = Mathf.Max(0.02f, fragment.volume * density);

            var maxSpeed = settings.ChipMaxSpeed;
            if (velocity.sqrMagnitude > maxSpeed * maxSpeed) velocity = velocity.normalized * maxSpeed;
            Show(i, position, rotation * fragment.localRotation, fragment.localScale, velocity, Random.insideUnitSphere * 6f,
                lifetime > 0f ? lifetime : settings.ChipLifetime, false);
            return true;
        }

        /// <summary>Squared speed of the fastest visible piece (0 if none). Does not allocate.</summary>
        public float MaxActiveSpeedSqr()
        {
            if (objects == null || ActiveCount == 0) return 0f;
            var max = 0f;
            for (var i = 0; i < objects.Length; i++)
            {
                if (!objects[i].activeSelf) continue;
                var speed = bodies[i].linearVelocity.sqrMagnitude;
                if (speed > max) max = speed;
            }
            return max;
        }

        /// <summary>Hides all pieces (used when returning to build mode or restarting).</summary>
        public void ReleaseAll()
        {
            if (objects == null) return;
            for (var i = 0; i < objects.Length; i++) objects[i].SetActive(false);
            ActiveCount = 0;
        }

        // Next slot in the ring; an active slot is the oldest piece and gets reused.
        private int Take()
        {
            if (objects == null) return -1;
            var i = next;
            next = (next + 1) % objects.Length;
            if (!objects[i].activeSelf) ActiveCount++;
            return i;
        }

        // First free slot from the ring position; -1 when every slot is in use (chips never reuse a piece).
        private int TakeFree()
        {
            var count = objects.Length;
            for (var n = 0; n < count; n++)
            {
                var i = (next + n) % count;
                if (objects[i].activeSelf) continue;
                ActiveCount++; // the ring position stays: break pieces keep reusing the oldest piece first
                return i;
            }
            return -1;
        }

        private void SetSingleMaterial(int slot, Material material)
        {
            singleMaterial[0] = material;
            renderers[slot].sharedMaterials = singleMaterial;
            singleMaterial[0] = null;
        }

        private void SyncChipFrame()
        {
            var frame = Time.frameCount;
            if (frame == chipFrame) return;
            chipFrame = frame;
            chipsThisFrame = 0;
        }

        private void Show(int i, Vector3 position, Quaternion rotation, Vector3 scale, Vector3 velocity, Vector3 angularVelocity,
            float lifetime, bool castShadows)
        {
            transforms[i].SetPositionAndRotation(position, rotation);
            transforms[i].localScale = scale;
            scales[i] = scale;
            spawnTimes[i] = Time.time;
            lifetimes[i] = lifetime > 0f ? lifetime : settings.DebrisLifetime;
            if (shadowsOff[i] == castShadows)
            {
                shadowsOff[i] = !castShadows;
                renderers[i].shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            objects[i].SetActive(true);
            bodies[i].linearVelocity = velocity;
            bodies[i].angularVelocity = angularVelocity;
        }

        /// <summary>Lifetime in seconds of the piece in <paramref name="slot"/> (as resolved when it was shown).</summary>
        public float LifetimeOf(int slot) => lifetimes[slot];

        /// <summary>True if the piece in <paramref name="slot"/> casts a shadow.</summary>
        public bool CastsShadow(int slot) => !shadowsOff[slot];

        private void Update() => Tick(Time.time);

        /// <summary>
        /// Ages the visible pieces to the time <paramref name="now"/> (Time.time): shrinks and hides the ones past their
        /// lifetime. Called every frame; public so tests can step time. Does not allocate.
        /// </summary>
        public void Tick(float now)
        {
            if (objects == null || ActiveCount == 0) return;

            var fade = settings.DebrisFadeTime;

            for (var i = 0; i < objects.Length; i++)
            {
                if (!objects[i].activeSelf) continue;

                var lifetime = lifetimes[i];
                var age = now - spawnTimes[i];
                if (age < lifetime) continue;

                if (age >= lifetime + fade)
                {
                    objects[i].SetActive(false);
                    ActiveCount--;
                }
                else
                {
                    transforms[i].localScale = scales[i] * (1f - (age - lifetime) / fade);
                }
            }
        }
    }
}
