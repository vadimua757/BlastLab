using System.Collections;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>TASK 014a: the yard props (shed, fence, mailbox) in the real Sandbox scene: breaking, pool budget, reset, placement.</summary>
    public class YardPropsPlayModeTests
    {
        private const int DebrisPerObjectLimit = 24;
        private const int ShedDebrisLimit = 24; // TASK 015.2: 21–22 pieces per side variant + chips, within the per-object limit

        private static readonly ObjectId Shed = new ObjectId("block_shed_wood");
        private static readonly ObjectId Fence = new ObjectId("prop_fence_wood");
        private static readonly ObjectId Mailbox = new ObjectId("prop_mailbox");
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

        private int Place(ObjectId id, int x, int z = 0)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(id, new GridVector(x, 0, z), GridRotation.Deg0), $"{id} at {x},{z}");
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        private static int CountTransforms() =>
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

        private IEnumerator BreakWith(ObjectId target, ObjectId charge, int targetX, int chargeX, int expectedLimit)
        {
            var capacity = pool.Capacity;
            var targetId = Place(target, targetX);
            var chargeId = Place(charge, chargeX);
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(targetId, out var block), "target spawned");
            Assert.IsTrue(view.TryGetCharge(chargeId, out var c));
            Assert.AreEqual(0, pool.ActiveCount);

            blasts.Detonate(c);
            yield return null;
            yield return new WaitForFixedUpdate();

            Assert.IsTrue(block.IsBroken, $"{target} broken by {charge}");
            Assert.IsFalse(block.gameObject.activeSelf, "the whole model is hidden");
            Assert.Greater(pool.ActiveCount, 1, "debris appeared");
            Assert.LessOrEqual(pool.ActiveCount, expectedLimit, "debris budget per object");
            Assert.LessOrEqual(pool.ActiveCount, pool.Capacity);
            Assert.AreEqual(capacity, pool.Capacity, "pool did not grow");

            builder.SetMode(SandboxMode.Build);
            Assert.AreEqual(0, pool.ActiveCount, "debris cleared");
            Assert.IsTrue(block.gameObject.activeSelf, "intact again");
            Assert.IsFalse(block.IsBroken);
            Assert.IsFalse(block.IsAwake);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Shed_BreaksIntoPlanksWithinBudget_Lv3()
        {
            yield return Load();
            yield return BreakWith(Shed, Lv3, 0, 8, ShedDebrisLimit);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Shed_BreaksUnderLv5()
        {
            yield return Load();
            yield return BreakWith(Shed, Lv5, 0, 8, ShedDebrisLimit);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Fence_BreaksWithinBudget_Lv3_AndLv5()
        {
            yield return Load();
            yield return BreakWith(Fence, Lv3, -20, -14, DebrisPerObjectLimit);
            // fresh scene state for the second charge level
            builder.ClearUnlocked();
            yield return BreakWith(Fence, Lv5, -20, -14, DebrisPerObjectLimit);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Mailbox_BreaksWithinBudget_Lv1_AndLv3()
        {
            yield return Load();
            yield return BreakWith(Mailbox, Lv3, 0, 2, DebrisPerObjectLimit);
            builder.ClearUnlocked();
            yield return BreakWith(Mailbox, Lv1, 0, 1, DebrisPerObjectLimit);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ShedAndFenceTogether_Lv5_StayInsidePoolCapacity_AndLeakNothing()
        {
            yield return Load();
            var shed = Place(Shed, 0);
            var fence = Place(Fence, -10);
            var charge = Place(Lv5, -4);
            var capacity = pool.Capacity;
            var poolChildren = pool.transform.childCount;
            var baseline = -1;

            for (var cycle = 0; cycle < 4; cycle++)
            {
                builder.SetMode(SandboxMode.Launch);
                yield return new WaitForFixedUpdate();
                Assert.IsTrue(view.TryGetBlock(shed, out var shedBlock));
                Assert.IsTrue(view.TryGetBlock(fence, out var fenceBlock));
                Assert.IsTrue(view.TryGetCharge(charge, out var c));

                blasts.Detonate(c);
                yield return new WaitForSeconds(0.5f);

                Assert.IsTrue(shedBlock.IsBroken, $"shed broken, cycle {cycle}");
                Assert.IsTrue(fenceBlock.IsBroken, $"fence broken, cycle {cycle}");
                Assert.LessOrEqual(pool.ActiveCount, pool.Capacity);
                Assert.LessOrEqual(pool.ActiveCount, ShedDebrisLimit + DebrisPerObjectLimit + 8, "two objects: no runaway debris");
                Assert.AreEqual(capacity, pool.Capacity);
                Assert.AreEqual(poolChildren, pool.transform.childCount, "pool did not grow");

                builder.SetMode(SandboxMode.Build);
                yield return null;
                Assert.AreEqual(0, pool.ActiveCount);
                Assert.IsFalse(shedBlock.IsBroken);
                Assert.IsFalse(fenceBlock.IsBroken);
                Assert.IsTrue(shedBlock.gameObject.activeSelf && fenceBlock.gameObject.activeSelf, "both intact after Reset");

                if (cycle == 0) baseline = CountTransforms();
                else Assert.AreEqual(baseline, CountTransforms(), $"no new GameObjects after cycle {cycle}");
            }

            Assert.AreEqual(3, view.SpawnedCount);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Shed_Placement_DuplicateNextToIt_AndNoFreeSpaceDoesNotThrow()
        {
            yield return Load();
            var shed = Place(Shed, 0);

            Assert.AreEqual(PlacementResult.Ok, builder.Duplicate(shed, out var copy));
            Assert.AreNotEqual(shed, copy);
            Assert.AreEqual(2, builder.Layout.Count);
            Assert.IsTrue(builder.Undo());
            Assert.AreEqual(1, builder.Layout.Count);

            // Overlap and out-of-area are refused, not thrown.
            Assert.AreEqual(PlacementResult.Overlaps, builder.CanPlace(Shed, new GridVector(4, 0, 4), GridRotation.Deg0));
            Assert.AreNotEqual(PlacementResult.Ok, builder.CanPlace(Shed, new GridVector(39, 0, 0), GridRotation.Deg0), "sticks out of the grid");
            Assert.AreNotEqual(PlacementResult.Ok, builder.CanPlace(Shed, new GridVector(0, 35, 0), GridRotation.Deg0), "too high");

            // Fill the area with sheds so no free spot remains for the copy.
            var guard = 0;
            while (builder.Duplicate(shed, out _) == PlacementResult.Ok && guard++ < 100) { }
            var result = PlacementResult.Ok;
            Assert.DoesNotThrow(() => result = builder.Duplicate(shed, out _));
            Assert.AreNotEqual(PlacementResult.Ok, result);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }
    }
}
