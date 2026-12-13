using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>
    /// TASK 015.1: a test-made wooden block with a chip set, splinters and two side variants: strong hits knock 2–4 physical
    /// chips off (none when the pool is at its reserve), a break uses the variant of the side that was hit, splinter bursts
    /// play and clear, and the damage path allocates nothing after warm-up. The real wood assets are checked once they exist.
    /// </summary>
    public class WoodDestructionPlayModeTests
    {
        private const float CellSize = 0.5f;
        private const float Integrity = 100f;

        private readonly List<Object> created = new List<Object>();
        private DestructionSettings settings;
        private VfxSettings vfx;
        private MaterialKindSettings kinds;
        private DebrisPool pool;
        private SplinterBurstView splinters;
        private GameObject root;
        private BoxCollider box;
        private DestructibleBlock block;
        private FractureSet.Fragment filler;
        private int chippedEvents;
        private MaterialKind chippedKind;
        private float chippedStrength;

        [SetUp]
        public void SetUp()
        {
            settings = Track(ScriptableObject.CreateInstance<DestructionSettings>());
            vfx = Track(ScriptableObject.CreateInstance<VfxSettings>());

            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var cubeMesh = cube.GetComponent<MeshFilter>().sharedMesh;
            var material = cube.GetComponent<MeshRenderer>().sharedMaterial;
            Object.Destroy(cube);

            filler = new FractureSet.Fragment
            {
                mesh = cubeMesh, materials = new[] { material }, localRotation = Quaternion.identity,
                localScale = Vector3.one * 0.2f, colliderSize = Vector3.one, volume = 0.008f,
            };

            // Chips: three small cubes.
            var chips = new FractureSet.Fragment[3];
            for (var i = 0; i < chips.Length; i++)
                chips[i] = new FractureSet.Fragment
                {
                    mesh = cubeMesh, materials = new[] { material }, localRotation = Quaternion.identity,
                    localScale = new Vector3(0.12f, 0.04f, 0.05f), colliderSize = Vector3.one, volume = 0.0003f,
                };
            var chipSet = Track(ScriptableObject.CreateInstance<FractureSet>());
            chipSet.SetFragments(chips);

            var wood = new MaterialKindSettings.Kind
            {
                kind = MaterialKind.Wood,
                density = 1f,
                chipSet = chipSet,
                splinters = new SplinterLook
                {
                    meshes = new[] { cubeMesh },
                    material = material,
                    breakBase = 20, breakPerCubicMetre = 30f, breakMax = 120,
                    hitMin = 6, hitMax = 30,
                    size = new Vector2(0.03f, 0.08f), lifetime = 1.5f, speed = 3f, maxLive = 150,
                },
            };
            kinds = Track(ScriptableObject.CreateInstance<MaterialKindSettings>());
            typeof(MaterialKindSettings).GetField("kinds", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(kinds, new[] { wood });

            pool = Track(new GameObject("TestDebrisPool")).AddComponent<DebrisPool>();
            pool.Initialize(settings);

            var template = Track(new GameObject("TestSplinterEmitter"));
            template.AddComponent<ParticleSystem>();
            template.SetActive(false);
            splinters = Track(new GameObject("TestSplinters")).AddComponent<SplinterBurstView>();
            splinters.Initialize(null, null, kinds, vfx, template);
            Assert.IsTrue(splinters.HasEmitter(MaterialKind.Wood), "wood has an emitter");
            Assert.AreEqual(1, splinters.EmitterCount);

            // Six pieces: +X variant = 0–3 (four boards), -X variant = 4–5 (two panels).
            var fracture = Track(ScriptableObject.CreateInstance<FractureSet>());
            var pieces = new FractureSet.Fragment[6];
            for (var i = 0; i < pieces.Length; i++)
            {
                pieces[i] = filler;
                pieces[i].localPosition = new Vector3(0f, 0.5f, 0f);
                pieces[i].localScale = Vector3.one * PieceScale(i); // tells the spawned pieces apart
            }
            fracture.SetFragments(pieces);
            fracture.SetVariants(new[]
            {
                new FractureSet.Variant { name = "+X", facing = Vector3.right, fragments = new[] { 0, 1, 2, 3 } },
                new FractureSet.Variant { name = "-X", facing = Vector3.left, fragments = new[] { 4, 5 } },
            });

            // 1 m wooden crate far from everything else in the test scene.
            root = Track(new GameObject("TestCrate"));
            root.transform.position = new Vector3(-600f, 0f, 600f);
            box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.5f, 0f);
            var rigidbody = root.AddComponent<Rigidbody>();
            rigidbody.isKinematic = true;
            rigidbody.useGravity = false;
            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            visual.AddComponent<MeshFilter>().sharedMesh = cubeMesh;
            visual.AddComponent<MeshRenderer>().sharedMaterial = material;

            block = root.AddComponent<DestructibleBlock>();
            block.Initialize(1, new BlockIntegrity(Integrity), new GridVector(2, 2, 2), CellSize, pool, settings, fracture, kinds.Get(MaterialKind.Wood));
            block.Chipped += splinters.PlayHit;
            block.Chipped += OnChipped;
            block.Shattered += splinters.PlayBreak;
            chippedEvents = 0;
            block.EnterLaunch();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var item in created)
                if (item != null) Object.Destroy(item);
            created.Clear();
        }

        [UnityTearDown]
        public IEnumerator UnloadScene()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }

        private T Track<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }

        // Only records (asserting here would allocate inside the GC test).
        private void OnChipped(Vector3 point, Vector3 normal, float strength, MaterialKind kind)
        {
            chippedKind = kind;
            chippedStrength = strength;
            chippedEvents++;
        }

        private static float PieceScale(int fragment) => 0.2f + 0.01f * fragment;

        // Fragment indices of the visible pool pieces that are break pieces (chips have their own, flat scale).
        private List<int> SpawnedFragments()
        {
            var found = new List<int>();
            for (var i = 0; i < pool.Capacity; i++)
            {
                var piece = pool.transform.GetChild(i);
                if (!piece.gameObject.activeSelf) continue;
                var scale = piece.localScale;
                if (Mathf.Abs(scale.x - scale.y) > 1e-4f) continue; // a chip
                found.Add(Mathf.RoundToInt((scale.x - 0.2f) / 0.01f));
            }
            found.Sort();
            return found;
        }

        private GameObject Ground(Vector3 top)
        {
            var ground = Track(new GameObject("TestGround"));
            ground.transform.position = top + Vector3.down * 0.5f;
            ground.AddComponent<BoxCollider>().size = new Vector3(20f, 1f, 20f);
            return ground;
        }

        private static BlastProfile Profile(float damage) => new BlastProfile(5f, damage, 0f, 0f, new[] { 1f, 1f, 1f });

        // A blast 2 m off the crate's side (+1 = +X, -1 = -X).
        private void BlastFromSide(float side, float damage)
        {
            var center = root.transform.TransformPoint(new Vector3(2f * side, 0.5f, 0f));
            block.ApplyBlast(Profile(damage), center, box.ClosestPoint(center));
        }

        private void ResetBlock()
        {
            splinters.Clear();
            pool.ReleaseAll();
            block.ResetState();
            block.EnterLaunch();
        }

        [UnityTest]
        public IEnumerator StrongHitWithoutBreak_KnocksTwoToFourChips_AndPlaysABurst()
        {
            yield return null;
            var capacity = pool.Capacity;
            BlastFromSide(1f, 30f);

            Assert.IsFalse(block.IsBroken, "30 of 100: not broken");
            Assert.That(block.ChipsSpawned, Is.InRange(2, 4), "2–4 physical chips");
            Assert.AreEqual(block.ChipsSpawned, pool.ActiveCount, "chips come from the pool");
            Assert.AreEqual(capacity, pool.Capacity, "the pool did not grow");
            Assert.AreEqual(1, chippedEvents);
            Assert.AreEqual(MaterialKind.Wood, chippedKind);
            Assert.AreEqual(SplinterCount.Strength01(30f, settings.ChipHitDamage), chippedStrength, 1e-5f);
            Assert.Greater(splinters.EmittedThisFrame, 0, "a hit burst was emitted");
            Assert.LessOrEqual(splinters.EmittedThisFrame, vfx.MaxSplinterPerBurst);

            BlastFromSide(1f, 30f); // same frame: cooldown
            Assert.AreEqual(1, chippedEvents, "cooldown: one chip burst per hit window");
            Assert.That(block.ChipsSpawned, Is.InRange(2, 4));

            BlastFromSide(1f, 4f); // weaker than the chip damage
            Assert.AreEqual(1, chippedEvents);

            yield return null;
            Assert.Greater(splinters.LiveParticles, 0, "splinters are flying");
            Assert.LessOrEqual(splinters.LiveParticles, 150, "kind's live cap");
        }

        [UnityTest]
        public IEnumerator PoolAtItsReserve_GivesNoChips_ButStillSplinters()
        {
            yield return null;
            for (var i = 0; i < pool.Capacity - settings.ChipPoolReserve; i++)
                pool.SpawnFragment(filler, pool.transform, Vector3.zero, Vector3.zero, null, 1f);
            Assert.AreEqual(settings.ChipPoolReserve, pool.FreeCount);
            var active = pool.ActiveCount;

            BlastFromSide(1f, 30f);
            Assert.AreEqual(0, block.ChipsSpawned, "no chips: the reserve is kept for break pieces");
            Assert.AreEqual(active, pool.ActiveCount, "no piece was replaced");
            Assert.AreEqual(1, chippedEvents, "the hit is still reported");
            Assert.Greater(splinters.EmittedThisFrame, 0, "particles only");
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator Break_UsesTheVariantOfTheSideThatWasHit()
        {
            yield return null;
            BlastFromSide(1f, 1000f);
            Assert.IsTrue(block.IsBroken);
            Assert.AreEqual(0, block.CurrentVariant, "+X hit");
            Assert.AreEqual(4, block.PieceCount);
            Assert.That(block.ChipsSpawned, Is.InRange(2, 4), "a break knocks chips off too");
            Assert.AreEqual(4 + block.ChipsSpawned, pool.ActiveCount);
            Assert.LessOrEqual(pool.ActiveCount, settings.MaxPiecesPerObject);
            Assert.Greater(splinters.EmittedThisFrame, 0, "break burst");

            yield return null;
            ResetBlock();
            Assert.AreEqual(0, block.ChipsSpawned, "chips are counted again after a reset");
            BlastFromSide(-1f, 1000f);
            Assert.AreEqual(1, block.CurrentVariant, "-X hit");
            Assert.AreEqual(2, block.PieceCount);
            Assert.AreEqual(2 + block.ChipsSpawned, pool.ActiveCount);

            ResetBlock();
            block.Break(); // never hit: the first variant
            Assert.AreEqual(0, block.CurrentVariant);
            Assert.AreEqual(4 + block.ChipsSpawned, pool.ActiveCount);
        }

        [UnityTest]
        public IEnumerator Reset_ClearsSplintersAndThePool()
        {
            yield return null;
            BlastFromSide(1f, 30f);
            yield return null;
            BlastFromSide(1f, 1000f);
            yield return null;
            Assert.Greater(splinters.LiveParticles, 0);
            Assert.Greater(pool.ActiveCount, 0);

            ResetBlock();
            Assert.AreEqual(0, splinters.LiveParticles, "splinters cleared at once");
            Assert.AreEqual(0, pool.ActiveCount, "pieces and chips back in the pool");
            Assert.IsFalse(block.IsBroken);
            Assert.IsTrue(block.gameObject.activeSelf);
            yield return null;
            Assert.AreEqual(0, splinters.LiveParticles);
        }

        [UnityTest]
        public IEnumerator HitBreakReset_DoNotAllocate_AfterWarmUp()
        {
            yield return null;

            void Cycle()
            {
                BlastFromSide(1f, 30f);    // chips + hit burst
                BlastFromSide(-1f, 1000f); // break: variant, chips, break burst
                ResetBlock();
            }

            Cycle(); // warm-up
            yield return null;
            Cycle();
            long allocated = 0;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                allocated = 0;
                for (var n = 0; n < 10; n++)
                {
                    yield return null; // one cycle per frame, so the per-frame caps do not cut the bursts
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    Cycle();
                    allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                }
                if (allocated == 0) break;
            }
            Assert.AreEqual(0, allocated, "bytes allocated by 10 hit/break/reset cycles");
        }

        [UnityTest]
        public IEnumerator Break_SpawnsExactlyTheVariantsFragments_AndPieceCountMatches()
        {
            yield return null;
            BlastFromSide(-1f, 30f); // a hit from -X without a break
            Assert.IsFalse(block.IsBroken);
            Assert.AreEqual(1, block.CurrentVariant, "the next break is the -X variant");
            Assert.AreEqual(2, block.PieceCount);
            pool.ReleaseAll(); // chips of the hit
            var hitChips = block.ChipsSpawned;

            BlastFromSide(-1f, 1000f);
            Assert.IsTrue(block.IsBroken);
            Assert.AreEqual(1, block.CurrentVariant, "same variant after the break");
            Assert.AreEqual(2, block.PieceCount);
            CollectionAssert.AreEqual(new[] { 4, 5 }, SpawnedFragments(), "exactly the -X fragments");
            Assert.AreEqual(2 + block.ChipsSpawned - hitChips, pool.ActiveCount, "pieces + chips of the break");

            yield return null;
            ResetBlock();
            BlastFromSide(1f, 1000f);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, SpawnedFragments(), "exactly the +X fragments");
            Assert.AreEqual(block.PieceCount, SpawnedFragments().Count);
        }

        [UnityTest]
        public IEnumerator Landing_DoesNotChangeTheBlastVariant()
        {
            yield return null;
            Ground(root.transform.position);
            root.transform.position += Vector3.up * 0.25f; // low drop: the landing chips but does not break it
            Physics.SyncTransforms();
            BlastFromSide(-1f, 20f); // -X blast, no break
            Assert.IsFalse(block.IsBroken);
            Assert.AreEqual(1, block.CurrentVariant);

            yield return new WaitForSeconds(settings.ChipHitCooldown + 0.05f); // so the landing may chip again
            root.GetComponent<Rigidbody>().useGravity = true;
            block.Wake();
            var hits = chippedEvents;
            yield return new WaitForSeconds(1f);
            Assert.Greater(chippedEvents, hits, "the landing was a strong hit");
            Assert.AreEqual(1, block.CurrentVariant, "a landing does not pick the variant");
            block.Break();
            Assert.AreEqual(1, block.CurrentVariant);
            CollectionAssert.AreEqual(new[] { 4, 5 }, SpawnedFragments());
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator RealCrateLanding_ChipsStayAboveGround_AndSplintersAreNotAimedDown()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            // Test code only: runtime code never searches for objects.
            var bootstrapper = Object.FindAnyObjectByType<SandboxBootstrapper>();
            T Field<T>(string name) where T : class =>
                typeof(SandboxBootstrapper).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(bootstrapper) as T;
            var catalog = Field<ObjectCatalogConfig>("catalog");
            var realSettings = Field<DestructionSettings>("destructionSettings");
            var realKinds = Field<MaterialKindSettings>("materialKinds");
            var scenePool = Field<DebrisPool>("debrisPool");
            var sceneSplinters = Field<SplinterBurstView>("splinters");
            Assert.IsTrue(catalog.TryGetConfig(new ObjectId("block_brick"), out var config), "wooden crate");
            Assert.AreEqual(MaterialKind.Wood, config.MaterialKind);
            Assert.IsTrue(realKinds.Get(MaterialKind.Wood).HasChips, "wood has chips (tech-art assets)");

            // High above the quarry, on its own ground (top at y = 50).
            const float groundY = 50f;
            Ground(new Vector3(300f, groundY, 300f));
            var crate = Track(Object.Instantiate(config.Prefab));
            crate.transform.position = new Vector3(300f, groundY + 1.5f, 300f);
            if (!crate.TryGetComponent<Rigidbody>(out _)) crate.AddComponent<Rigidbody>();
            var crateBlock = crate.AddComponent<DestructibleBlock>();
            var cells = config.SizeInCells;
            crateBlock.Initialize(999, new BlockIntegrity(1e6f), new GridVector(cells.x, cells.y, cells.z), CellSize, scenePool,
                realSettings, config.Fracture, realKinds.Get(MaterialKind.Wood));
            var lowestNormal = float.PositiveInfinity;
            var lowestPoint = float.PositiveInfinity;
            var hits = 0;
            crateBlock.Chipped += (point, normal, strength, kind) =>
            {
                hits++;
                lowestNormal = Mathf.Min(lowestNormal, normal.y);
                lowestPoint = Mathf.Min(lowestPoint, point.y);
            };
            crateBlock.Chipped += sceneSplinters.PlayHit;
            scenePool.ReleaseAll();
            Physics.SyncTransforms();
            crateBlock.EnterLaunch();
            crateBlock.Wake();

            yield return new WaitForSeconds(0.6f); // lands after about 0.55 s
            Assert.IsFalse(crateBlock.IsBroken, "no break");
            Assert.Greater(hits, 0, "the landing was a strong hit");
            Assert.Greater(crateBlock.ChipsSpawned, 0, "chips knocked off");
            Assert.GreaterOrEqual(lowestNormal, 0f, "splinters are not aimed into the ground");
            Assert.GreaterOrEqual(lowestPoint, groundY - 0.05f);

            yield return new WaitForSeconds(1f);
            var chips = 0;
            for (var i = 0; i < scenePool.Capacity; i++)
            {
                var piece = scenePool.transform.GetChild(i);
                if (!piece.gameObject.activeSelf) continue;
                chips++;
                Assert.GreaterOrEqual(piece.position.y, groundY - 0.05f, $"chip {i} is above the ground");
            }
            Assert.AreEqual(crateBlock.ChipsSpawned, chips);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator SandboxScene_HasTheSplinterView_Wired()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            // Test code only: runtime code never searches for objects.
            var bootstrapper = Object.FindAnyObjectByType<SandboxBootstrapper>();
            Assert.IsNotNull(bootstrapper);
            var view = typeof(SandboxBootstrapper).GetField("splinters", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(bootstrapper) as SplinterBurstView;
            Assert.IsNotNull(view, "SandboxBootstrapper.splinters is assigned (BlastLab ▸ Set Up Splinter Bursts)");
            Assert.IsNotNull(typeof(SandboxBootstrapper).GetField("vfxSettings", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(bootstrapper), "VFX settings assigned");
            Assert.AreEqual(0, view.LiveParticles);
            bootstrapper.Builder.SetMode(SandboxMode.Launch);
            yield return null;
            bootstrapper.Builder.SetMode(SandboxMode.Build);
            Assert.AreEqual(0, view.LiveParticles, "cleared in build mode");
            LogAssert.NoUnexpectedReceived();
        }
    }
}
