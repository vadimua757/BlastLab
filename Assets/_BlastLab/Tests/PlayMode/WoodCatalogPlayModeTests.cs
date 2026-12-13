using System;
using System.Collections;
using System.Collections.Generic;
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
    /// TASK 015.1 acceptance with the REAL wood catalog objects in the real Sandbox scene (the other wood tests use a
    /// test-made block): break budgets and splinters, plank-like pieces, no sinking, strong hits without a break, the stress
    /// scene, the damage path allocation, and regressions (metal stays plain, challenge counts a target once).
    /// </summary>
    public class WoodCatalogPlayModeTests
    {
        private const int PieceLimit = 24;

        private static readonly ObjectId Crate = new ObjectId("block_brick");
        private static readonly ObjectId Pallets = new ObjectId("block_plank");
        private static readonly ObjectId WoodenBarrel = new ObjectId("block_cube");
        private static readonly ObjectId Beam = new ObjectId("block_beam");
        private static readonly ObjectId Fence = new ObjectId("prop_fence_wood");
        private static readonly ObjectId Shed = new ObjectId("block_shed_wood");
        private static readonly ObjectId Safe = new ObjectId("block_heavy");
        private static readonly ObjectId MetalDrum = new ObjectId("prop_barrel");
        private static readonly ObjectId Lv3 = new ObjectId("charge_gas_canister");
        private static readonly ObjectId Lv5 = new ObjectId("charge_barrel");

        private SandboxBuilder builder;
        private SandboxView view;
        private BlastController blasts;
        private DebrisPool pool;
        private SplinterBurstView splinters;
        private DestructionSettings settings;
        private VfxSettings vfx;

        private IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            // Test code only: runtime code never searches for objects.
            var bootstrapper = Object.FindAnyObjectByType<SandboxBootstrapper>();
            builder = bootstrapper.Builder;
            view = Object.FindAnyObjectByType<SandboxView>();
            blasts = Object.FindAnyObjectByType<BlastController>();
            pool = Object.FindAnyObjectByType<DebrisPool>();
            splinters = Object.FindAnyObjectByType<SplinterBurstView>();
            Assert.IsNotNull(builder);
            Assert.IsNotNull(view);
            Assert.IsNotNull(blasts);
            Assert.IsNotNull(pool);
            Assert.IsNotNull(splinters, "SplinterBurstView is in the Sandbox scene");
            settings = (DestructionSettings)typeof(SandboxBootstrapper)
                .GetField("destructionSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                ?.GetValue(bootstrapper);
            vfx = (VfxSettings)typeof(SandboxBootstrapper)
                .GetField("vfxSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                ?.GetValue(bootstrapper);
            Assert.IsNotNull(settings, "destruction settings reachable");
            Assert.IsNotNull(vfx, "vfx settings reachable");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }

        private int Place(ObjectId id, int x, int y, int z)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(id, new GridVector(x, y, z), GridRotation.Deg0), $"{id} at {x},{y},{z}");
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        private static int CountTransforms() =>
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

        // Nearest free spot to (nearX, nearZ) on the ground for an object; fails the test when the area is full.
        private int PlaceNear(ObjectId id, int nearX, int nearZ)
        {
            var best = new GridVector(int.MinValue, 0, 0);
            var bestDist = int.MaxValue;
            for (var x = -34; x <= 34; x += 1)
            for (var z = -34; z <= 34; z += 1)
            {
                var d = (x - nearX) * (x - nearX) + (z - nearZ) * (z - nearZ);
                if (d >= bestDist) continue;
                if (builder.CanPlace(id, new GridVector(x, 0, z), GridRotation.Deg0) != PlacementResult.Ok) continue;
                best = new GridVector(x, 0, z);
                bestDist = d;
            }
            Assert.AreNotEqual(int.MinValue, best.X, $"free spot for {id}");
            return Place(id, best.X, 0, best.Z);
        }

        // ------------------------------------------------------------ Piece measurements

        // Smallest side (world metres) of a visible pool piece: mesh bounds times scale.
        private static float ThinSide(Transform piece)
        {
            if (!piece.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) return float.MaxValue;
            var size = filter.sharedMesh.bounds.size;
            var s = piece.lossyScale;
            return Mathf.Min(size.x * Mathf.Abs(s.x), Mathf.Min(size.y * Mathf.Abs(s.y), size.z * Mathf.Abs(s.z)));
        }

        private void ActivePieces(List<Transform> into)
        {
            into.Clear();
            for (var i = 0; i < pool.transform.childCount; i++)
            {
                var piece = pool.transform.GetChild(i);
                if (piece.gameObject.activeSelf) into.Add(piece);
            }
        }

        // Lowest piece y seen per physics step for `seconds`; also the highest live particle count.
        private IEnumerator Sample(float seconds, float[] minY, int[] peakLive, int[] peakActive)
        {
            minY[0] = float.MaxValue;
            lowestBound = float.MaxValue;
            peakLive[0] = 0;
            peakActive[0] = 0;
            var steps = Mathf.CeilToInt(seconds / Time.fixedDeltaTime);
            for (var s = 0; s < steps; s++)
            {
                yield return new WaitForFixedUpdate();
                peakLive[0] = Mathf.Max(peakLive[0], splinters.LiveParticles);
                peakActive[0] = Mathf.Max(peakActive[0], pool.ActiveCount);
                for (var i = 0; i < pool.transform.childCount; i++)
                {
                    var piece = pool.transform.GetChild(i);
                    if (!piece.gameObject.activeSelf) continue;
                    minY[0] = Mathf.Min(minY[0], piece.position.y);
                    if (piece.TryGetComponent<Renderer>(out var r)) lowestBound = Mathf.Min(lowestBound, r.bounds.min.y);
                }
            }
        }

        private float lowestBound;

        // ------------------------------------------------------------ 1. Real breaks, plank-like pieces, no sinking

        private IEnumerator BreakReal(ObjectId target, int wide, bool expectPlankLike, string label)
        {
            builder.ClearUnlocked();
            var targetId = Place(target, 0, 0, 0);
            var chargeId = Place(Lv3, wide + 1, 0, 0); // right next to the object
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(targetId, out var block), $"{label}: spawned");
            Assert.IsTrue(view.TryGetCharge(chargeId, out var charge));
            var capacity = pool.Capacity;
            Assert.AreEqual(0, pool.ActiveCount, $"{label}: clean pool at start");

            blasts.Detonate(charge);
            yield return null;
            yield return new WaitForFixedUpdate();

            Assert.IsTrue(block.IsBroken, $"{label}: broken by Lv3");
            Assert.Greater(block.PieceCount, 1, $"{label}: pieces");
            Assert.LessOrEqual(pool.ActiveCount, PieceLimit, $"{label}: pieces + chips from the pool within the per-object limit");
            Assert.LessOrEqual(block.PieceCount + block.ChipsSpawned, PieceLimit, $"{label}: PieceCount + ChipsSpawned");
            Assert.AreEqual(block.PieceCount + block.ChipsSpawned, pool.ActiveCount, $"{label}: pool holds exactly pieces + chips");
            Assert.AreEqual(capacity, pool.Capacity, $"{label}: pool did not grow");

            var pieces = new List<Transform>();
            ActivePieces(pieces);
            var thin = 0;
            var thinnest = float.MaxValue;
            foreach (var p in pieces)
            {
                var side = ThinSide(p);
                thinnest = Mathf.Min(thinnest, side);
                if (side <= 0.05f) thin++;
            }

            // Splinters live one frame after the emit (the particle count updates when the system simulates).
            var minY = new float[1];
            var live = new int[1];
            var active = new int[1];
            yield return Sample(3f, minY, live, active);
            Debug.Log($"{label}: pieces={block.PieceCount} chips={block.ChipsSpawned} pool={pieces.Count} thin(<=0.05)={thin} thinnest={thinnest:0.000} " +
                      $"peakLive={live[0]} minY(3s)={minY[0]:0.###} lowestRendererBound={lowestBound:0.###}");
            Assert.GreaterOrEqual(lowestBound, -0.1f, $"{label}: a piece's mesh sank below the ground");

            Assert.Greater(live[0], 0, $"{label}: splinter particles appeared");
            Assert.LessOrEqual(live[0], 150, $"{label}: wood live cap 150");
            Assert.GreaterOrEqual(minY[0], -0.05f, $"{label}: a piece sank through the ground");
            if (expectPlankLike)
                Assert.GreaterOrEqual(thin * 2, pieces.Count, $"{label}: most pieces are plank-like ({thin}/{pieces.Count} are <= 0.05 m thin)");

            builder.SetMode(SandboxMode.Build);
            yield return null;
            Assert.AreEqual(0, pool.ActiveCount, $"{label}: cleared");
            Assert.AreEqual(0, splinters.LiveParticles, $"{label}: splinters cleared");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator RealWoodObjects_BreakIntoBudgetedPlankLikePieces_WithSplinters_AndDoNotSink()
        {
            yield return Load();
            yield return BreakReal(Crate, 2, true, "crate");
            yield return BreakReal(Pallets, 4, true, "pallets");
            yield return BreakReal(WoodenBarrel, 2, false, "wooden barrel");
            yield return BreakReal(Beam, 6, false, "beam");
            yield return BreakReal(Fence, 6, true, "fence");
        }

        // The pallet frame has a full-box collider: it must rest on the ground like the boards, from every side.
        [UnityTest, Timeout(180000)]
        public IEnumerator PalletFrame_RestsOnTheGround_FromBothSides_AndTopHits()
        {
            yield return Load();
            var offsets = new[] { new GridVector(5, 0, 0), new GridVector(-2, 0, 0), new GridVector(1, 0, 3), new GridVector(1, 0, -2) };
            foreach (var chargeAt in offsets)
            {
                builder.ClearUnlocked();
                var targetId = Place(Pallets, 0, 0, 0);
                Place(Lv3, chargeAt.X, 0, chargeAt.Z);
                builder.SetMode(SandboxMode.Launch);
                yield return new WaitForFixedUpdate();
                Assert.IsTrue(view.TryGetBlock(targetId, out var block));
                var chargeId = builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
                Assert.IsTrue(view.TryGetCharge(chargeId, out var charge));
                blasts.Detonate(charge);
                yield return null;
                var minY = new float[1];
                var live = new int[1];
                var active = new int[1];
                yield return Sample(3f, minY, live, active);
                Debug.Log($"pallets charge@{chargeAt.X},{chargeAt.Z}: broken={block.IsBroken} variant={block.CurrentVariant} pieces={block.PieceCount} minY={minY[0]:0.###} peakActive={active[0]}");
                Assert.IsTrue(block.IsBroken, $"pallets broken by Lv3 at {chargeAt.X},{chargeAt.Z}");
                Assert.GreaterOrEqual(minY[0], -0.05f, $"pallet piece (or the frame) sank, charge at {chargeAt.X},{chargeAt.Z}");
                Assert.LessOrEqual(active[0], PieceLimit);
                builder.SetMode(SandboxMode.Build);
                yield return null;
            }
        }

        // ------------------------------------------------------------ 2. Strong hit without a break

        private static readonly BlastProfile Hit = new BlastProfile(5f, 30f, 0f, 0f, new[] { 1f, 1f, 1f });
        private static readonly BlastProfile Light = new BlastProfile(5f, 9f, 0f, 0f, new[] { 1f, 1f, 1f });
        private static readonly BlastProfile Weak = new BlastProfile(5f, 5f, 0f, 0f, new[] { 1f, 1f, 1f });

        private static void Blast(DestructibleBlock block, BlastProfile profile)
        {
            var collider = block.GetComponent<Collider>();
            var center = collider.bounds.center + new Vector3(2f, 0f, 0f);
            block.ApplyBlast(profile, center, collider.ClosestPoint(center));
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator StrongHitOnARealCrate_GivesTwoToFourChips_RespectsCooldown_AndChipsDoNotSink()
        {
            yield return Load();
            var crate = Place(Crate, 0, 0, 0);
            Place(Lv3, 12, 0, 12); // far: only to be able to launch
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(crate, out var block));
            var events = 0;
            block.Chipped += (p, n, s, k) => events++;

            Blast(block, Weak);
            Assert.AreEqual(0, events, "5 damage is below the 8-damage chip threshold");
            Assert.AreEqual(0, block.ChipsSpawned);

            Blast(block, Hit);
            Assert.IsFalse(block.IsBroken, "30 of 70: stands");
            Assert.AreEqual(1, events);
            Assert.That(block.ChipsSpawned, Is.InRange(2, 4), "2–4 physical chips");
            Assert.AreEqual(block.ChipsSpawned, pool.ActiveCount);

            var before = block.ChipsSpawned;
            for (var i = 0; i < 2; i++) Blast(block, Light); // same frame: cooldown 0.3 s (30 + 9 + 9 = 48 of 70)
            Assert.IsFalse(block.IsBroken, "48 of 70");
            Assert.AreEqual(1, events, "cooldown: one chip burst per window");
            Assert.AreEqual(before, block.ChipsSpawned, "cooldown: no more chips in the same frame");

            yield return null;
            Assert.Greater(splinters.LiveParticles, 0, "hit splinters");
            Assert.LessOrEqual(splinters.LiveParticles, 150);

            yield return new WaitForSeconds(settings.ChipHitCooldown + 0.1f);
            if (!block.IsBroken)
            {
                Blast(block, Light);
                Assert.IsTrue(events == 2 || block.IsBroken, "after the cooldown the next hit chips again");
            }
            Assert.LessOrEqual(block.PieceCount + block.ChipsSpawned, PieceLimit, "chips stay inside the per-object limit");
            Assert.LessOrEqual(pool.ActiveCount, PieceLimit);

            var minY = new float[1];
            var live = new int[1];
            var active = new int[1];
            yield return Sample(2f, minY, live, active);
            Assert.GreaterOrEqual(minY[0], -0.05f, "chips sank through the ground");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator ManyStrongHits_OverTime_NeverExceedPerObjectLimit_OrFramesCap()
        {
            yield return Load();
            var crate = Place(Crate, 0, 0, 0);
            Place(Lv3, 12, 0, 12);
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(crate, out var block));
            var tiny = new BlastProfile(5f, 8.5f, 0f, 0f, new[] { 1f, 1f, 1f });
            // Crate 70 integrity: 8 hits of 8.5 stay under it (68); one hit every cooldown.
            var maxPerFrame = 0;
            for (var i = 0; i < 8; i++)
            {
                Blast(block, tiny);
                maxPerFrame = Mathf.Max(maxPerFrame, pool.ChipsThisFrame);
                Assert.LessOrEqual(block.PieceCount + block.ChipsSpawned, PieceLimit, $"hit {i}");
                yield return new WaitForSeconds(settings.ChipHitCooldown + 0.02f);
            }
            Assert.LessOrEqual(maxPerFrame, settings.MaxChipsPerFrame);
            Assert.IsFalse(block.IsBroken, "68 of 70");
            Assert.LessOrEqual(block.ChipsSpawned, 8 * settings.ChipsPerHitMax);
            Debug.Log($"8 hits: chips={block.ChipsSpawned}, pool active={pool.ActiveCount}");
        }

        // ------------------------------------------------------------ 3. Stress scene

        [UnityTest, Timeout(300000)]
        public IEnumerator StressYard_10Crates_Pallets_2Fences_Shed_Lv5_StayInsideCaps_AndLeakNothing()
        {
            yield return Load();
            var shed = Place(Shed, 0, 0, 0);
            var charge = Place(Lv5, -5, 0, 0);
            var ids = new List<int> { shed };
            // Everything close to the charge so that the blast really reaches it (Lv5 radius 4 m = 8 cells).
            ids.Add(PlaceNear(Pallets, -8, 3));
            ids.Add(PlaceNear(Fence, -8, -3));
            ids.Add(PlaceNear(Fence, -8, 6));
            for (var i = 0; i < 10; i++) ids.Add(PlaceNear(Crate, -7 - (i % 2) * 3, -6 + i * 2));
            var capacity = pool.Capacity;
            var poolChildren = pool.transform.childCount;
            var baseline = -1;

            for (var cycle = 0; cycle < 3; cycle++)
            {
                builder.SetMode(SandboxMode.Launch);
                yield return new WaitForFixedUpdate();
                Assert.IsTrue(view.TryGetCharge(charge, out var c));
                blasts.Detonate(c);

                var peakActive = 0;
                var peakLive = 0;
                for (var t = 0; t < 75; t++) // ~1.5 s
                {
                    yield return new WaitForFixedUpdate();
                    peakActive = Mathf.Max(peakActive, pool.ActiveCount);
                    peakLive = Mathf.Max(peakLive, splinters.LiveParticles);
                    Assert.LessOrEqual(pool.ActiveCount, pool.Capacity, "pool never overflows");
                    Assert.LessOrEqual(splinters.LiveParticles, vfx.MaxSplinterParticles, "total live particle cap");
                }
                var broken = 0;
                foreach (var id in ids)
                    if (view.TryGetBlock(id, out var b) && b.IsBroken) broken++;
                Debug.Log($"Stress cycle {cycle}: broken {broken}/{ids.Count}, peak pool {peakActive}/{capacity}, peak live splinters {peakLive}, transforms {CountTransforms()}");
                Assert.Greater(broken, 0, "the blast broke something");
                Assert.Greater(peakLive, 0, "splinters played");
                Assert.AreEqual(capacity, pool.Capacity, "pool did not grow");
                Assert.AreEqual(poolChildren, pool.transform.childCount, "pool did not create objects");

                var start = Time.realtimeSinceStartup;
                builder.SetMode(SandboxMode.Build);
                yield return null;
                var seconds = Time.realtimeSinceStartup - start;
                Assert.Less(seconds, 2f, $"Reset/Build took {seconds:0.00} s");
                Assert.AreEqual(0, pool.ActiveCount, "pool cleared");
                Assert.AreEqual(0, splinters.LiveParticles, "particles cleared");
                foreach (var id in ids)
                {
                    Assert.IsTrue(view.TryGetBlock(id, out var b));
                    Assert.IsFalse(b.IsBroken, $"#{id} whole again");
                    Assert.IsTrue(b.gameObject.activeSelf);
                    Assert.AreEqual(0, b.ChipsSpawned, $"#{id} chip counter reset");
                }

                if (cycle == 0) baseline = CountTransforms();
                else Assert.AreEqual(baseline, CountTransforms(), $"Transform count stable after cycle {cycle}");
            }
            Assert.AreEqual(ids.Count + 1, view.SpawnedCount);
        }

        // ------------------------------------------------------------ 4. GC

        [UnityTest, Timeout(120000)]
        public IEnumerator RealCrate_HitBreakResetCycles_DoNotAllocate_AfterWarmUp()
        {
            yield return Load();
            var crate = Place(Crate, 0, 0, 0);
            Place(Lv3, 12, 0, 12);
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(crate, out var block));
            var chipped = 0;
            block.Chipped += (p, n, s, k) => chipped++;
            var strong = new BlastProfile(5f, 1000f, 0f, 0f, new[] { 1f, 1f, 1f });

            void Cycle()
            {
                Blast(block, Hit);     // chips + hit burst
                Blast(block, strong);  // break: variant, chips, break burst
                splinters.Clear();
                pool.ReleaseAll();
                block.ResetState();
                block.EnterLaunch();
            }

            Cycle(); // warm-up
            yield return null;
            Cycle();
            yield return null;
            Assert.Greater(chipped, 0, "the hit path was exercised");

            long allocated = 0;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                allocated = 0;
                for (var n = 0; n < 10; n++)
                {
                    yield return null; // one cycle per frame so the per-frame caps do not cut the bursts
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    Cycle();
                    allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                }
                if (allocated == 0) break;
            }
            Assert.AreEqual(0, allocated, "bytes allocated by 10 hit/break/reset cycles of a real crate");
        }

        // ------------------------------------------------------------ 5. Regressions

        [UnityTest, Timeout(120000)]
        public IEnumerator MetalDrum_AndSteelSafe_HaveNoChipsOrSplinters()
        {
            yield return Load();
            var drum = Place(MetalDrum, 0, 0, 0);
            var safe = Place(Safe, 8, 0, 0);
            Place(Lv3, 20, 0, 20);
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(drum, out var drumBlock));
            Assert.IsTrue(view.TryGetBlock(safe, out var safeBlock));
            var chipEvents = 0;
            drumBlock.Chipped += (p, n, s, k) => chipEvents++;
            safeBlock.Chipped += (p, n, s, k) => chipEvents++;

            Blast(safeBlock, Hit); // a strong hit that does not break a steel safe
            Assert.IsFalse(safeBlock.IsBroken);
            Assert.AreEqual(0, chipEvents, "metal does not raise Chipped");
            Assert.AreEqual(0, safeBlock.ChipsSpawned);
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(0, splinters.EmittedThisFrame, "no splinters for metal");
            yield return null;
            Assert.AreEqual(0, splinters.LiveParticles);

            Blast(drumBlock, new BlastProfile(5f, 1000f, 0f, 0f, new[] { 1f, 1f, 1f }));
            Assert.IsTrue(drumBlock.IsBroken);
            Assert.AreEqual(0, drumBlock.ChipsSpawned, "no chips from a metal drum");
            Assert.AreEqual(drumBlock.PieceCount, pool.ActiveCount, "only its own pieces");
            Assert.AreEqual(0, splinters.EmittedThisFrame, "no splinters for the metal drum break");
            yield return null;
            Assert.AreEqual(0, splinters.LiveParticles);
            Assert.LessOrEqual(pool.ActiveCount, PieceLimit);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator ChallengeCountsACrateTargetOnce_EvenWithChipsAndSplinters()
        {
            yield return Load();
            var crate = Place(Crate, 0, 0, 0);
            var charge = Place(Lv3, 3, 0, 0);
            var spec = new ChallengeSpec("crate_test", new[]
            {
                new PlacedObject(crate, Crate, GridVector.Zero, GridRotation.Deg0, isTarget: true),
            }, maxCharges: 3, requiredTargetShare: 1f);
            var session = new ChallengeSession(spec, new SettleDetector(0.5f, 1f, 10f));
            session.BeginPlanning();
            session.SetPlacedCharges(1);
            Assert.IsTrue(session.StartRun(1));
            var broken = 0;
            view.BlockBroken += id =>
            {
                broken++;
                session.OnTargetBroken(id);
            };

            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(crate, out var block));
            Assert.IsTrue(view.TryGetCharge(charge, out var c));
            var chips = 0;
            block.Chipped += (p, n, s, k) => chips++;
            Blast(block, Hit); // a hit before the break: chips must not count as a destroyed target
            Assert.AreEqual(0, session.TargetsDestroyed);
            yield return new WaitForSeconds(settings.ChipHitCooldown + 0.1f);

            blasts.Detonate(c);
            session.OnChargeDetonated(charge);
            yield return null;
            yield return new WaitForFixedUpdate();
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(block.IsBroken);
            Assert.AreEqual(1, broken, "Broken once");
            Assert.AreEqual(1, session.TargetsDestroyed, "target counted once");
            Assert.AreEqual(ChallengePhase.Completed, session.Phase);
            Assert.GreaterOrEqual(chips, 1);
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(1, broken, "no second Broken from late debris or chips");
            Assert.AreEqual(1, session.TargetsDestroyed);
        }
    }
}
