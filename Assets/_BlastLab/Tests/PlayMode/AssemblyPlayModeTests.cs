using System;
using System.Collections;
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
    /// TASK 014b acceptance of the real multi-part catalog objects (sedan) in the real Sandbox scene: Broken fires once and
    /// only for the body, Reset is fast and complete, budgets and object counts stay flat over cycles, the damage path
    /// does not allocate, and ordinary objects (prop_barrel) behave as before.
    /// </summary>
    public class AssemblyPlayModeTests
    {
        private static readonly ObjectId Sedan = new ObjectId("prop_car_sedan");
        private static readonly ObjectId Shed = new ObjectId("block_shed_wood");
        private static readonly ObjectId Fence = new ObjectId("prop_fence_wood");
        private static readonly ObjectId Barrel = new ObjectId("prop_barrel");
        private static readonly ObjectId Lv1 = new ObjectId("charge_dynamite");
        private static readonly ObjectId Lv3 = new ObjectId("charge_gas_canister");
        private static readonly ObjectId Lv5 = new ObjectId("charge_barrel");

        private SandboxBuilder builder;
        private SandboxView view;
        private BlastController blasts;
        private DebrisPool pool;

        private IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            // Test code only: runtime code never searches for objects.
            builder = Object.FindAnyObjectByType<SandboxBootstrapper>().Builder;
            view = Object.FindAnyObjectByType<SandboxView>();
            blasts = Object.FindAnyObjectByType<BlastController>();
            pool = Object.FindAnyObjectByType<DebrisPool>();
            Assert.IsNotNull(builder);
            Assert.IsNotNull(view);
            Assert.IsNotNull(blasts);
            Assert.IsNotNull(pool);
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

        private static int GoneParts(AssemblyDamageModel model, bool glass)
        {
            var n = 0;
            for (var i = 0; i < model.PartCount; i++)
                if (model.IsGone(i) && (model.GetPart(i).Kind == AssemblyPartKind.Glass) == glass) n++;
            return n;
        }

        // A challenge session that has the sedan as its only target, fed the way SandboxBootstrapper feeds the real one.
        private ChallengeSession StartSession(int carId, int charges, Action<int> alsoOnBroken)
        {
            var spec = new ChallengeSpec("sedan_test", new[]
            {
                new PlacedObject(carId, Sedan, GridVector.Zero, GridRotation.Deg0, isTarget: true),
            }, maxCharges: 3, requiredTargetShare: 1f);
            var session = new ChallengeSession(spec, new SettleDetector(0.5f, 1f, 10f));
            session.BeginPlanning();
            session.SetPlacedCharges(charges);
            Assert.IsTrue(session.StartRun(charges));
            view.BlockBroken += id =>
            {
                session.OnTargetBroken(id);
                alsoOnBroken?.Invoke(id);
            };
            return session;
        }

        // ------------------------------------------------------------ Broken / challenge target

        [UnityTest, Timeout(120000)]
        public IEnumerator Broken_FiresOnce_ChallengeCountsCarOnlyWhenBodyBreaks_NotForGlassOrWheels()
        {
            yield return Load();
            var car = Place(Sedan, 0, 0, 0);
            var weak = Place(Lv1, 4, 0, 4);   // beside the middle of the side: dents, breaks glass
            var strong = Place(Lv5, 4, 0, -3); // on the other side
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(car, out var block));
            Assert.IsTrue(view.TryGetCharge(weak, out var weakCharge));
            Assert.IsTrue(view.TryGetCharge(strong, out var strongCharge));
            var model = block.Assembly.Model;

            var brokenEvents = 0;
            block.Broken += _ => brokenEvents++;
            var session = StartSession(car, 2, null);

            blasts.Detonate(weakCharge);
            session.OnChargeDetonated(weak);
            yield return null;
            yield return new WaitForSeconds(1.5f);
            Assert.IsFalse(block.IsBroken, "Lv1 only dents");
            Assert.Greater(GoneParts(model, glass: true), 0, "glass is gone");
            Assert.AreEqual(0, brokenEvents, "Broken did not fire for glass/dent damage");
            Assert.AreEqual(0, session.TargetsDestroyed, "glass loss does not count as a destroyed target");
            Assert.AreEqual(0, session.Result.HasValue ? 1 : 0);

            blasts.Detonate(strongCharge);
            session.OnChargeDetonated(strong);
            yield return null;
            yield return new WaitForFixedUpdate();
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(block.IsBroken, "Lv5 after Lv1 breaks the body");
            Assert.AreEqual(1, brokenEvents, "Broken exactly once");
            Assert.AreEqual(1, session.TargetsDestroyed, "the car counts once its body is broken");
            Assert.AreEqual(ChallengePhase.Completed, session.Phase);

            yield return new WaitForSeconds(1f);
            Assert.AreEqual(1, brokenEvents, "no second Broken later (late hits, debris)");
            Assert.AreEqual(1, session.TargetsDestroyed);
            Assert.LessOrEqual(pool.ActiveCount, pool.Capacity);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Lv3_KnocksPartsOff_ButDoesNotCountAsDestroyedTarget()
        {
            yield return Load();
            var car = Place(Sedan, 0, 0, 0);
            var charge = Place(Lv3, 4, 0, 4);
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(car, out var block));
            Assert.IsTrue(view.TryGetCharge(charge, out var c));
            var brokenEvents = 0;
            block.Broken += _ => brokenEvents++;
            var session = StartSession(car, 1, null);

            blasts.Detonate(c);
            session.OnChargeDetonated(charge);
            yield return null;
            yield return new WaitForSeconds(2f);

            var model = block.Assembly.Model;
            Debug.Log($"Lv3 side: broken={block.IsBroken} stage={model.BodyStage} detached={GoneParts(model, false)} glass={GoneParts(model, true)}");
            Assert.IsFalse(block.IsBroken, "body stands");
            Assert.Greater(GoneParts(model, glass: false), 0, "wheels/doors etc. came off");
            Assert.AreEqual(0, brokenEvents);
            Assert.AreEqual(0, session.TargetsDestroyed, "lost wheels do not count as a destroyed target");
        }

        // ------------------------------------------------------------ Detached pieces vs the root collider

        // Samples every active pool piece each physics step for ~1 s after the blast: lowest y and highest speed seen.
        private IEnumerator SampleDebris(float seconds, float[] minYMaxSpeedCount)
        {
            minYMaxSpeedCount[0] = float.MaxValue;
            minYMaxSpeedCount[1] = 0f;
            minYMaxSpeedCount[2] = 0f;
            var steps = Mathf.CeilToInt(seconds / Time.fixedDeltaTime);
            for (var s = 0; s < steps; s++)
            {
                yield return new WaitForFixedUpdate();
                var count = 0;
                for (var i = 0; i < pool.transform.childCount; i++)
                {
                    var piece = pool.transform.GetChild(i);
                    if (!piece.gameObject.activeSelf) continue;
                    count++;
                    minYMaxSpeedCount[0] = Mathf.Min(minYMaxSpeedCount[0], piece.position.y);
                    if (piece.TryGetComponent<Rigidbody>(out var rb))
                        minYMaxSpeedCount[1] = Mathf.Max(minYMaxSpeedCount[1], rb.linearVelocity.magnitude);
                }
                minYMaxSpeedCount[2] = Mathf.Max(minYMaxSpeedCount[2], count);
            }
        }

        private IEnumerator DebrisSanity(ObjectId target, ObjectId charge, GridVector chargeCell, string label)
        {
            builder.ClearUnlocked();
            var targetId = Place(target, 0, 0, 0);
            var chargeId = Place(charge, chargeCell.X, chargeCell.Y, chargeCell.Z);
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(targetId, out var block));
            Assert.IsTrue(view.TryGetCharge(chargeId, out var c));
            blasts.Detonate(c);
            yield return null;
            var stats = new float[3];
            yield return SampleDebris(1f, stats);
            var model = block.Assembly.Model;
            Debug.Log($"{label}: pieces seen max={stats[2]}, min y={stats[0]:0.###}, max speed={stats[1]:0.#} m/s, " +
                      $"broken={block.IsBroken}, detached={GoneParts(model, false)}, glass={GoneParts(model, true)}");
            Assert.Greater(stats[2], 0f, $"{label}: some debris appeared (otherwise nothing was checked)");
            Assert.GreaterOrEqual(stats[0], -0.05f, $"{label}: debris fell through the ground");
            Assert.Less(stats[1], 25f, $"{label}: debris shot out at an absurd speed");
            builder.SetMode(SandboxMode.Build);
            yield return null;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Sedan_DetachedPieces_DoNotFallThroughGround_OrShootOut_Lv1AndLv3()
        {
            yield return Load();
            yield return DebrisSanity(Sedan, Lv1, new GridVector(4, 0, 4), "sedan+Lv1");
            yield return DebrisSanity(Sedan, Lv3, new GridVector(4, 0, 4), "sedan+Lv3");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Bicycle_DetachedPieces_DoNotFallThroughGround_OrShootOut_Lv1()
        {
            yield return Load();
            yield return DebrisSanity(new ObjectId("prop_bicycle"), Lv1, new GridVector(2, 0, 1), "bicycle+Lv1");
        }

        // ------------------------------------------------------------ Reset

        [UnityTest, Timeout(90000)]
        public IEnumerator Reset_AfterBreak_IsUnder2Seconds_AndCarIsWholeAgain()
        {
            yield return Load();
            var car = Place(Sedan, 0, 0, 0);
            var charge = Place(Lv5, 4, 0, 4);
            Assert.IsTrue(view.TryGetBlock(car, out var block));
            var filter = block.Assembly.BodyFilter;
            var intactMesh = filter.sharedMesh;
            var startPosition = block.transform.position;
            var startRotation = block.transform.rotation;

            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetCharge(charge, out var c));
            blasts.Detonate(c);
            yield return null;
            yield return new WaitForFixedUpdate();
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(block.IsBroken, "precondition: car broken");
            Assert.Greater(pool.ActiveCount, 0);

            var start = Time.realtimeSinceStartup;
            builder.SetMode(SandboxMode.Build);
            yield return null;
            var seconds = Time.realtimeSinceStartup - start;
            Assert.Less(seconds, 2f, $"Reset took {seconds:0.00} s");

            Assert.IsFalse(block.IsBroken);
            Assert.IsTrue(block.gameObject.activeSelf);
            Assert.IsFalse(block.IsAwake);
            Assert.AreEqual(0, pool.ActiveCount, "debris cleared");
            var model = block.Assembly.Model;
            Assert.AreEqual(0, model.BodyStage, "stage 0");
            Assert.IsFalse(model.IsBroken);
            for (var i = 0; i < model.PartCount; i++)
            {
                Assert.IsFalse(model.IsGone(i), $"part {i} model state");
                Assert.IsTrue(block.Assembly.GetPartRenderer(i).gameObject.activeSelf, $"part {i} ({block.Assembly.Config.Parts[i].name}) shown");
            }
            Assert.AreSame(intactMesh, filter.sharedMesh, "stage 0 body mesh");
            Assert.AreEqual(block.Integrity.Max, block.Integrity.Current, 0.001f);
            Assert.Less((block.transform.position - startPosition).sqrMagnitude, 1e-4f, "back at the placed position");
            Assert.Less(Quaternion.Angle(startRotation, block.transform.rotation), 0.1f);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator DentedCar_ResetsToStage0Mesh_AndAllParts()
        {
            yield return Load();
            var car = Place(Sedan, 0, 0, 0);
            var charge = Place(Lv1, 4, 0, 4);
            Assert.IsTrue(view.TryGetBlock(car, out var block));
            var intactMesh = block.Assembly.BodyFilter.sharedMesh;
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetCharge(charge, out var c));
            blasts.Detonate(c);
            yield return null;
            yield return new WaitForSeconds(1.5f);
            Assert.IsFalse(block.IsBroken);
            Assert.GreaterOrEqual(block.Assembly.Model.BodyStage, 1);
            Assert.AreNotSame(intactMesh, block.Assembly.BodyFilter.sharedMesh, "a dent mesh is shown");

            builder.SetMode(SandboxMode.Build);
            yield return null;
            Assert.AreSame(intactMesh, block.Assembly.BodyFilter.sharedMesh);
            Assert.AreEqual(0, block.Assembly.Model.BodyStage);
            for (var i = 0; i < block.Assembly.PartCount; i++) Assert.IsTrue(block.Assembly.GetPartRenderer(i).gameObject.activeSelf);
            Assert.AreEqual(0, pool.ActiveCount);
        }

        // ------------------------------------------------------------ Budgets

        [UnityTest, Timeout(180000)]
        public IEnumerator TwoSedansShedAndFence_Lv5_StayInsidePool_AndLeakNothing()
        {
            yield return Load();
            var carA = Place(Sedan, 0, 0, 0);
            var carB = Place(Sedan, 0, 0, 6);
            var shed = Place(Shed, 14, 0, 0);
            var fence = Place(Fence, -10, 0, 0);
            var charge = Place(Lv5, 9, 0, 4);
            var ids = new[] { carA, carB, shed, fence };
            var capacity = pool.Capacity;
            var poolChildren = pool.transform.childCount;
            var baseline = -1;

            for (var cycle = 0; cycle < 3; cycle++)
            {
                builder.SetMode(SandboxMode.Launch);
                yield return new WaitForFixedUpdate();
                Assert.IsTrue(view.TryGetCharge(charge, out var c));
                blasts.Detonate(c);
                var peak = 0;
                for (var t = 0; t < 40; t++) // ~0.8 s
                {
                    yield return new WaitForFixedUpdate();
                    peak = Math.Max(peak, pool.ActiveCount);
                    Assert.LessOrEqual(pool.ActiveCount, pool.Capacity, "pool never overflows");
                }
                Assert.AreEqual(capacity, pool.Capacity, "pool did not grow");
                Assert.AreEqual(poolChildren, pool.transform.childCount, "pool did not create objects");
                var brokenNow = 0;
                foreach (var id in ids)
                    if (view.TryGetBlock(id, out var b) && b.IsBroken) brokenNow++;
                Debug.Log($"Cycle {cycle}: peak debris {peak}/{capacity}, broken {brokenNow}/4, transforms {CountTransforms()}");

                builder.SetMode(SandboxMode.Build);
                yield return null;
                Assert.AreEqual(0, pool.ActiveCount, "debris cleared");
                foreach (var id in ids)
                {
                    Assert.IsTrue(view.TryGetBlock(id, out var b));
                    Assert.IsFalse(b.IsBroken);
                    Assert.IsTrue(b.gameObject.activeSelf, $"#{id} shown again");
                    if (b.Assembly == null) continue;
                    for (var i = 0; i < b.Assembly.PartCount; i++)
                        Assert.IsTrue(b.Assembly.GetPartRenderer(i).gameObject.activeSelf, $"#{id} part {i}");
                }

                if (cycle == 0) baseline = CountTransforms();
                else Assert.AreEqual(baseline, CountTransforms(), $"no new GameObjects after cycle {cycle}");
            }
            Assert.AreEqual(5, view.SpawnedCount);
        }

        // ------------------------------------------------------------ GC

        [UnityTest, Timeout(90000)]
        public IEnumerator SedanDamageBreakResetCycles_DoNotAllocate_AfterWarmUp()
        {
            yield return Load();
            var car = Place(Sedan, 0, 0, 0);
            Place(Lv1, 12, 0, 12); // a charge so that Launch is possible
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(car, out var block));
            var collider = block.GetComponent<Collider>();
            Assert.IsNotNull(collider);
            var center = collider.bounds.center;
            var closest = collider.ClosestPoint(center);
            var damage = new BlastProfile(2.5f, 30f, 0f, 0f, new[] { 1f, 0.5f, 0f });

            var parts = block.Assembly.PartCount;
            var firstCycle = true;
            void Cycle()
            {
                for (var i = 0; i < 6; i++) block.ApplyBlast(damage, center, closest);
                block.ApplyDamage(20f);
                if (firstCycle)
                {
                    Assert.Greater(pool.ActiveCount, 0, "damage knocked parts off");
                    Assert.Greater(block.Assembly.Model.BodyStage, 0, "damage dented the body");
                }
                block.Break();
                if (firstCycle) Assert.IsTrue(block.IsBroken);
                firstCycle = false;
                pool.ReleaseAll();
                block.ResetState();
                block.EnterLaunch();
            }

            Cycle(); // warm-up
            Cycle();
            long allocated = 0;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var n = 0; n < 10; n++) Cycle();
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (allocated == 0) break;
                yield return null; // Editor noise: measure once more
            }
            Assert.AreEqual(0, allocated, $"bytes allocated by 10 damage/break/reset cycles of a {parts}-part sedan");
        }

        // ------------------------------------------------------------ Regression: ordinary objects

        [UnityTest, Timeout(90000)]
        public IEnumerator Barrel_StaysAnOrdinaryBlock_BlastDamageUnchanged_AndFarLv1LeavesItIntact()
        {
            yield return Load();
            var barrelId = Place(Barrel, 0, 0, 0);
            var charge = Place(Lv1, 12, 0, 0); // 6 m away
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(barrelId, out var block));
            Assert.IsNull(block.Assembly, "no assembly on an ordinary object");
            Assert.IsFalse(block.GetComponent<PartAssembly>() != null && block.GetComponent<PartAssembly>().IsInitialized);
            var max = block.Integrity.Max;
            var collider = block.GetComponent<Collider>();

            // Same numbers as before the assembly work: damage = BlastResolver at the closest point, straight off the integrity.
            var profile = new BlastProfile(3f, max * 0.3f, 0f, 0f, new[] { 1f, 0.5f, 0f });
            var center = collider.bounds.center + Vector3.right * (collider.bounds.extents.x + 1f);
            var closest = collider.ClosestPoint(center);
            Assert.IsTrue(BlastResolver.Evaluate(profile, center, closest, out var expected, out _));
            block.ApplyBlast(profile, center, closest);
            Assert.AreEqual(max - expected, block.Integrity.Current, 0.001f, "ApplyBlast = Evaluate + ApplyDamage");
            Assert.IsFalse(block.IsBroken);

            var far = new Vector3(0f, 0f, 500f);
            var before = block.Integrity.Current;
            block.ApplyBlast(profile, far, collider.ClosestPoint(far));
            Assert.AreEqual(before, block.Integrity.Current, 0.0001f, "out of reach: no damage");

            builder.SetMode(SandboxMode.Build);
            yield return null;
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(max, block.Integrity.Current, 0.001f, "full again after Reset");

            // The real Lv1 six metres away must not break a metal drum.
            Assert.IsTrue(view.TryGetCharge(charge, out var c));
            blasts.Detonate(c);
            yield return null;
            yield return new WaitForSeconds(2f);
            Assert.IsFalse(block.IsBroken, "Lv1 at 6 m leaves the barrel intact");

            // A huge blast breaks it into its pieces from the pool.
            var pieces = block.PieceCount;
            builder.SetMode(SandboxMode.Build);
            yield return null;
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            var strong = new BlastProfile(3f, max * 10f, 0f, 0f, new[] { 1f, 1f, 1f });
            block.ApplyBlast(strong, collider.bounds.center, collider.bounds.center);
            Assert.IsTrue(block.IsBroken);
            Assert.AreEqual(pieces + block.ChipsSpawned, pool.ActiveCount, "pieces come from the pool as before");
        }
    }
}
