using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Fixed set of debris chunks (small cubes with physics), created once at scene start.
    /// Chunks are handed out in a ring: when all are busy, the oldest one is reused, so breaking blocks never
    /// creates objects or garbage. Each chunk lives for a while, shrinks away, and goes back to the pool.
    /// </summary>
    public sealed class DebrisPool : MonoBehaviour
    {
        private DestructionSettings settings;
        private GameObject[] objects;
        private Transform[] transforms;
        private Rigidbody[] bodies;
        private MeshRenderer[] renderers;
        private float[] spawnTimes;
        private float[] sizes;
        private int next;

        /// <summary>Number of chunks created. Fixed after <see cref="Initialize"/>.</summary>
        public int Capacity => objects?.Length ?? 0;

        /// <summary>Chunks currently visible.</summary>
        public int ActiveCount { get; private set; }

        public void Initialize(DestructionSettings destructionSettings)
        {
            settings = destructionSettings;
            var capacity = settings.DebrisCapacity;

            objects = new GameObject[capacity];
            transforms = new Transform[capacity];
            bodies = new Rigidbody[capacity];
            renderers = new MeshRenderer[capacity];
            spawnTimes = new float[capacity];
            sizes = new float[capacity];

            for (var i = 0; i < capacity; i++)
            {
                var chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "Debris";
                chunk.transform.SetParent(transform, false);
                var body = chunk.AddComponent<Rigidbody>();
                body.mass = 0.3f;

                objects[i] = chunk;
                transforms[i] = chunk.transform;
                bodies[i] = body;
                renderers[i] = chunk.GetComponent<MeshRenderer>();
                chunk.SetActive(false);
            }
        }

        /// <summary>Shows one chunk. If every chunk is in use, the oldest one is taken over.</summary>
        public void Spawn(Vector3 position, Quaternion rotation, float size, Material material, Vector3 velocity)
        {
            if (objects == null) return;

            var i = next;
            next = (next + 1) % objects.Length;

            if (!objects[i].activeSelf) ActiveCount++;
            else bodies[i].linearVelocity = Vector3.zero;

            transforms[i].SetPositionAndRotation(position, rotation);
            transforms[i].localScale = Vector3.one * size;
            renderers[i].sharedMaterial = material;
            sizes[i] = size;
            spawnTimes[i] = Time.time;
            objects[i].SetActive(true);

            bodies[i].linearVelocity = velocity;
            bodies[i].angularVelocity = Random.insideUnitSphere * 4f;
        }

        /// <summary>Hides all chunks (used when returning to build mode).</summary>
        public void ReleaseAll()
        {
            if (objects == null) return;
            for (var i = 0; i < objects.Length; i++) objects[i].SetActive(false);
            ActiveCount = 0;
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
                    transforms[i].localScale = Vector3.one * (sizes[i] * (1f - (age - lifetime) / fade));
                }
            }
        }
    }
}
