using System;
using System.Collections;
using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>
    /// TASK 014b: a test-built multi-part object (primitive cubes) wired like a catalog prefab: parts come off through the
    /// debris pool, dent stages swap the body mesh, Break and Reset, no allocations in the damage path.
    /// The real car and bicycle content is checked separately once it exists.
    /// </summary>
    public class PartAssemblyPlayModeTests
    {
        private const float CellSize = 0.5f;
        private const float TierIntegrity = 50f;

        private readonly List<Object> created = new List<Object>();
        private DestructionSettings settings;
        private MaterialKindSettings kinds;
        private DebrisPool pool;
        private GameObject root;
        private DestructibleBlock block;
        private PartAssembly assembly;
        private AssemblyConfig config;
        private MeshFilter bodyFilter;
        private Renderer wheel;
        private Renderer window;
        private Mesh intactMesh;
        private Mesh dentMesh;
        private BlockIntegrity integrity;
        private int glassEffects;

        [SetUp]
        public void SetUp()
        {
            settings = Track(ScriptableObject.CreateInstance<DestructionSettings>());
            kinds = Track(ScriptableObject.CreateInstance<MaterialKindSettings>());
            // Metal: default lifetime (0); Glass: 6 s, as in MaterialKindSettings.asset.
            JsonUtility.FromJsonOverwrite(
                "{\"kinds\":[{\"kind\":2,\"density\":1,\"debrisLifetime\":0},{\"kind\":5,\"density\":0.5,\"debrisLifetime\":6}]}", kinds);
            Assert.AreEqual(6f, kinds.Get(MaterialKind.Glass).debrisLifetime, "test kinds set up");
            var poolObject = Track(new GameObject("TestDebrisPool"));
            pool = poolObject.AddComponent<DebrisPool>();
            pool.Initialize(settings);

            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            intactMesh = cube.GetComponent<MeshFilter>().sharedMesh;
            var material = cube.GetComponent<MeshRenderer>().sharedMaterial;
            Object.Destroy(cube);
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dentMesh = sphere.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(sphere);

            // 4 × 1.5 × 2 m object far away from anything else in the test scene.
            root = Track(new GameObject("TestCar"));
            root.transform.position = new Vector3(500f, 0f, 500f);
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(4f, 1.5f, 2f);
            box.center = new Vector3(0f, 0.75f, 0f);
            var rigidbody = root.AddComponent<Rigidbody>();
            rigidbody.isKinematic = true;
            rigidbody.useGravity = false; // stays put while woken, so positions stay predictable

            bodyFilter = Part("Body", new Vector3(0f, 0.6f, 0f), new Vector3(4f, 1.2f, 2f), material).GetComponent<MeshFilter>();
            wheel = Part("Wheel", new Vector3(1.5f, 0.3f, 1f), new Vector3(0.6f, 0.6f, 0.2f), material).GetComponent<Renderer>();
            window = Part("Window", new Vector3(0f, 1.4f, 0f), new Vector3(1.2f, 0.2f, 1.2f), material).GetComponent<Renderer>();

            assembly = root.AddComponent<PartAssembly>();
            assembly.Bind(new[] { wheel, window }, bodyFilter);

            config = Track(ScriptableObject.CreateInstance<AssemblyConfig>());
            config.SetContent(2f, new[] { 0.75f, 0.4f }, new[] { dentMesh, dentMesh }, new[]
            {
                ConfigPart("wheel", AssemblyPartKind.Detachable, MaterialKind.Metal, wheel.transform, 1, 0.6f, 2, material),
                ConfigPart("window", AssemblyPartKind.Glass, MaterialKind.Glass, window.transform, 3, 0.2f, 0, material),
            });

            block = root.AddComponent<DestructibleBlock>();
            integrity = new BlockIntegrity(config.BodyIntegrityFor(TierIntegrity));
            block.Initialize(1, integrity, new GridVector(8, 3, 4), CellSize, pool, settings, null, kinds.Get(MaterialKind.Metal));
            Assert.IsTrue(assembly.Initialize(config, integrity, TierIntegrity, pool, kinds, settings));
            block.AttachAssembly(assembly);
            assembly.PartShattered += (_, _, kind) =>
            {
                Assert.AreEqual(MaterialKind.Glass, kind);
                glassEffects++;
            };
            glassEffects = 0;
            block.EnterLaunch();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var item in created)
                if (item != null) Object.Destroy(item);
            created.Clear();
        }

        private T Track<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }

        private GameObject Part(string name, Vector3 center, Vector3 size, Material material)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root.transform, false);
            child.transform.localPosition = center;
            child.transform.localScale = size;
            child.AddComponent<MeshFilter>().sharedMesh = intactMesh;
            child.AddComponent<MeshRenderer>().sharedMaterial = material;
            return child;
        }

        private AssemblyConfig.Part ConfigPart(string name, AssemblyPartKind kind, MaterialKind material, Transform visual,
            int pieces, float integrityScale, int detachAtStage, Material pieceMaterial)
        {
            var part = new AssemblyConfig.Part
            {
                name = name,
                kind = kind,
                material = material,
                integrityScale = integrityScale,
                detachAtBodyStage = detachAtStage,
                localCenter = visual.localPosition,
                localExtents = visual.localScale * 0.5f,
                pieces = new FractureSet.Fragment[pieces],
            };
            for (var i = 0; i < pieces; i++)
            {
                part.pieces[i] = new FractureSet.Fragment
                {
                    mesh = intactMesh,
                    materials = new[] { pieceMaterial },
                    localPosition = visual.localPosition + Vector3.right * (0.1f * i),
                    localRotation = Quaternion.identity,
                    localScale = visual.localScale / pieces,
                    colliderSize = Vector3.one,
                    volume = 0.01f,
                };
            }
            return part;
        }

        // Linear fade: factor = 1 - distance / radius.
        private static BlastProfile Profile(float damage, float radius) =>
            new BlastProfile(radius, damage, 0f, 0f, new[] { 1f, 0.5f, 0f });

        private Vector3 World(Vector3 local) => root.transform.TransformPoint(local);

        private void Blast(BlastProfile profile, Vector3 localCenter)
        {
            var center = World(localCenter);
            var closest = root.GetComponent<BoxCollider>().ClosestPoint(center);
            block.ApplyBlast(profile, center, closest);
        }

        [UnityTest]
        public IEnumerator WeakBlastAtWindow_ShattersGlassThroughPool_AndDents()
        {
            yield return null;
            Blast(Profile(60f, 1.5f), new Vector3(0f, 1.8f, 0f));

            Assert.IsFalse(window.gameObject.activeSelf, "window hidden");
            Assert.IsTrue(wheel.gameObject.activeSelf, "wheel still on");
            Assert.AreEqual(3, pool.ActiveCount, "three glass shards from the pool");
            Assert.IsFalse(pool.CastsShadow(0), "glass shards cast no shadow");
            Assert.AreEqual(6f, pool.LifetimeOf(0), "glass shards use the glass lifetime");
            Assert.AreEqual(1, glassEffects, "one sparkle/sound for the pane");
            Assert.AreEqual(1, assembly.Model.BodyStage);
            Assert.AreSame(dentMesh, bodyFilter.sharedMesh, "dent stage mesh shown");
            Assert.IsFalse(block.IsBroken);
            Assert.IsTrue(block.gameObject.activeSelf);
            Assert.IsTrue(block.IsAwake, "a blast wakes the object");
        }

        [UnityTest]
        public IEnumerator Stages_ForceWheelOff_ThenBreakSpawnsTheRest_AndResetRestoresAll()
        {
            yield return null;
            var capacity = pool.Capacity;
            var poolChildren = pool.transform.childCount;
            var broken = 0;
            block.Broken += _ => broken++;

            block.ApplyDamage(60f); // impact on the body: 40 of 100 left, stage 2 forces the wheel off
            Assert.AreEqual(2, assembly.Model.BodyStage);
            Assert.IsFalse(wheel.gameObject.activeSelf, "wheel came off");
            Assert.IsTrue(window.gameObject.activeSelf);
            Assert.AreEqual(1, pool.ActiveCount, "the wheel is one pool piece");
            Assert.AreEqual(settings.DebrisLifetime, pool.LifetimeOf(0), "metal: default lifetime");
            Assert.IsTrue(pool.CastsShadow(0));
            Assert.AreEqual(0, broken);

            var expected = pool.ActiveCount + block.PieceCount; // window shards + body chunks
            block.Break();
            Assert.AreEqual(1, broken, "Broken once");
            Assert.IsFalse(block.gameObject.activeSelf);
            Assert.IsFalse(window.gameObject.activeSelf);
            Assert.AreEqual(expected + block.ChipsSpawned, pool.ActiveCount, "every remaining piece (and chip) came from the pool");
            Assert.AreEqual(0, glassEffects, "no separate glass effect when the whole object breaks");
            Assert.AreEqual(capacity, pool.Capacity);
            Assert.AreEqual(poolChildren, pool.transform.childCount, "no new objects");

            block.Break();
            Assert.AreEqual(1, broken, "a second Break does nothing");

            pool.ReleaseAll();
            block.ResetState();
            Assert.IsTrue(block.gameObject.activeSelf);
            Assert.IsTrue(wheel.gameObject.activeSelf && window.gameObject.activeSelf, "all parts back");
            Assert.AreSame(intactMesh, bodyFilter.sharedMesh, "intact body mesh back");
            Assert.AreEqual(integrity.Max, integrity.Current);
            Assert.IsFalse(assembly.Model.IsBroken);
            Assert.AreEqual(0, assembly.Model.BodyStage);
            Assert.IsFalse(block.IsAwake);
        }

        [UnityTest]
        public IEnumerator StrongBlast_BreaksBodyInOneGo_PartsFirst()
        {
            yield return null;
            var broken = 0;
            block.Broken += _ => broken++;
            var expected = block.PieceCount;

            Blast(Profile(500f, 6f), new Vector3(0f, 0.75f, 0f));

            Assert.AreEqual(1, broken);
            Assert.IsTrue(block.IsBroken);
            Assert.IsFalse(block.gameObject.activeSelf);
            Assert.AreEqual(expected + block.ChipsSpawned, pool.ActiveCount, "parts + body pieces (+ chips), all from the pool");
            Assert.AreEqual(0, glassEffects);
        }

        [UnityTest]
        public IEnumerator PlainBlockPieces_UseTheirMaterialLifetime_AndGlassCastsNoShadow()
        {
            yield return null;
            var fracture = Track(ScriptableObject.CreateInstance<FractureSet>());
            fracture.SetFragments(new[]
            {
                new FractureSet.Fragment
                {
                    mesh = intactMesh, materials = new Material[0], localRotation = Quaternion.identity,
                    localScale = Vector3.one * 0.3f, colliderSize = Vector3.one, volume = 0.01f,
                },
            });

            var expectations = new[] { (MaterialKind.Glass, 6f, false), (MaterialKind.Metal, settings.DebrisLifetime, true) };
            for (var k = 0; k < expectations.Length; k++)
            {
                var (kind, lifetime, shadows) = expectations[k];
                var plain = Track(new GameObject($"Plain{kind}"));
                plain.transform.position = new Vector3(-500f, 0f, 100f * k);
                plain.AddComponent<BoxCollider>();
                var plainBlock = plain.AddComponent<DestructibleBlock>();
                plainBlock.Initialize(10 + k, new BlockIntegrity(10f), new GridVector(1, 1, 1), CellSize, pool, settings, fracture, kinds.Get(kind));
                plainBlock.EnterLaunch();

                pool.ReleaseAll();
                plainBlock.Break();
                Assert.AreEqual(1, pool.ActiveCount);
                var slot = -1;
                for (var i = 0; i < pool.Capacity && slot < 0; i++)
                    if (pool.transform.GetChild(i).gameObject.activeSelf) slot = i;
                Assert.AreEqual(lifetime, pool.LifetimeOf(slot), $"{kind} piece lifetime");
                Assert.AreEqual(shadows, pool.CastsShadow(slot), $"{kind} piece shadow");
            }
        }

        [UnityTest]
        public IEnumerator WithoutInitialize_PartAssemblyIsPassive()
        {
            yield return null;
            var ghost = Track(Object.Instantiate(root));
            var passive = ghost.GetComponent<PartAssembly>();
            Assert.IsFalse(passive.IsInitialized);
            Assert.IsFalse(passive.ApplyBlast(Profile(500f, 6f), ghost.transform.position));
            passive.DetachRemaining();
            passive.ResetState();
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(0, passive.RemainingPieceCount);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DamageAndReset_DoNotAllocate()
        {
            yield return null;
            var near = Profile(30f, 2f);
            var center = World(new Vector3(0f, 1.8f, 0f));
            var closest = root.GetComponent<BoxCollider>().ClosestPoint(center);

            void Cycle()
            {
                for (var i = 0; i < 6; i++) block.ApplyBlast(near, center, closest);
                block.ApplyDamage(20f);
                block.Break();
                pool.ReleaseAll();
                block.ResetState();
                block.EnterLaunch();
            }

            Cycle(); // warm-up
            Cycle();
            long allocated = 0;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var n = 0; n < 10; n++) Cycle();
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (allocated == 0) break;
                yield return null; // Editor noise: measure once more
            }
            Assert.AreEqual(0, allocated, "bytes allocated by 10 damage/break/reset cycles");
        }
    }
}
