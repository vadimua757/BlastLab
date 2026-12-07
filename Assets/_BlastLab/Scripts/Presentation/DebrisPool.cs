using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Fixed set of debris pieces with physics, created once at scene start. A piece is either a pre-made fracture
    /// fragment (mesh, materials, collider and mass taken from a <see cref="FractureSet"/>) or a simple chunk.
    /// Pieces are handed out in a ring: when all are busy the oldest is reused, so breaking never creates objects or
    /// garbage. A piece lies where it fell for its lifetime, then shrinks away.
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
        private Vector3[] scales;
        private int next;

        /// <summary>Number of pieces created. Fixed after <see cref="Initialize"/>.</summary>
        public int Capacity => objects?.Length ?? 0;

        /// <summary>Pieces currently visible.</summary>
        public int ActiveCount { get; private set; }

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
            scales = new Vector3[capacity];

            for (var i = 0; i < capacity; i++)
            {
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.name = "Debris";
                piece.transform.SetParent(transform, false);
                var body = piece.AddComponent<Rigidbody>();
                body.mass = 0.3f;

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
            renderers[i].sharedMaterial = material;
            colliders[i].center = Vector3.zero;
            colliders[i].size = Vector3.one;
            colliders[i].sharedMaterial = null;
            bodies[i].mass = 0.3f;
            Show(i, position, rotation, Vector3.one * size, velocity, Random.insideUnitSphere * 4f);
        }

        /// <summary>
        /// Shows one pre-made fragment placed relative to <paramref name="origin"/> (the broken object's pivot).
        /// <paramref name="density"/> turns the fragment's volume into mass.
        /// </summary>
        public void SpawnFragment(in FractureSet.Fragment fragment, Transform origin, Vector3 velocity, Vector3 angularVelocity,
            PhysicsMaterial physics, float density)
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
                fragment.localScale, velocity, angularVelocity);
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

        private void Show(int i, Vector3 position, Quaternion rotation, Vector3 scale, Vector3 velocity, Vector3 angularVelocity)
        {
            transforms[i].SetPositionAndRotation(position, rotation);
            transforms[i].localScale = scale;
            scales[i] = scale;
            spawnTimes[i] = Time.time;
            objects[i].SetActive(true);
            bodies[i].linearVelocity = velocity;
            bodies[i].angularVelocity = angularVelocity;
        }

        private void Update()
        {
            if (objects == null || ActiveCount == 0) return;

            var now = Time.time;
            var lifetime = settings.DebrisLifetime;
            var fade = settings.DebrisFadeTime;

            for (var i = 0; i < objects.Length; i++)
            {
                if (!objects[i].activeSelf) continue;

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
