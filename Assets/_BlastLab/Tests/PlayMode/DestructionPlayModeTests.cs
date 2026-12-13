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
    /// <summary>Breaks blocks in the real Sandbox scene and checks debris pooling and the build-mode reset.</summary>
    public class DestructionPlayModeTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");

        private SandboxBuilder builder;
        private SandboxView view;
        private DebrisPool pool;

        private IEnumerator LoadSandbox()
        {
            // Additive: Single would unload the Test Runner's own scene.
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);

            // Test code only: runtime code never searches for objects.
            builder = Object.FindAnyObjectByType<SandboxBootstrapper>().Builder;
            view = Object.FindAnyObjectByType<SandboxView>();
            pool = Object.FindAnyObjectByType<DebrisPool>();
            Assert.IsNotNull(builder);
            Assert.IsNotNull(view);
            Assert.IsNotNull(pool);
        }

        private int PlaceCube(int x, int y)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(Cube, new GridVector(x, y, 0), GridRotation.Deg0));
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator BreakingBlock_UsesPooledDebris_AndWakesBlockAbove()
        {
            yield return LoadSandbox();
            var bottom = PlaceCube(0, 0);
            var top = PlaceCube(0, 2); // stacked on the bottom cube
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();

            Assert.IsTrue(view.TryGetBlock(bottom, out var bottomBlock));
            Assert.IsTrue(view.TryGetBlock(top, out var topBlock));
            Assert.IsFalse(topBlock.IsAwake, "Blocks hold still at the start of launch.");

            var capacity = pool.Capacity;
            var brokenId = 0;
            view.BlockBroken += id => brokenId = id;

            bottomBlock.Break();

            Assert.IsFalse(bottomBlock.gameObject.activeSelf, "The intact block is hidden.");
            Assert.AreEqual(bottomBlock.PieceCount + bottomBlock.ChipsSpawned, pool.ActiveCount,
                "The block breaks into its pre-made pieces (plus its physical chips, TASK 015).");
            Assert.Greater(bottomBlock.PieceCount, 1);
            Assert.AreEqual(capacity, pool.Capacity, "No new debris objects are created.");
            Assert.AreEqual(bottom, brokenId);
            Assert.IsTrue(topBlock.IsAwake, "The block resting on the broken one is handed to physics.");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TenBreakCycles_ReuseObjects_AndBuildModeRestoresLayout()
        {
            yield return LoadSandbox();
            var id = PlaceCube(4, 0);
            var capacity = pool.Capacity;
            var poolChildren = pool.transform.childCount;

            for (var cycle = 0; cycle < 10; cycle++)
            {
                builder.SetMode(SandboxMode.Launch);
                yield return new WaitForFixedUpdate();
                Assert.IsTrue(view.TryGetBlock(id, out var block));
                block.Break();
                Assert.Greater(pool.ActiveCount, 0);
                yield return null;

                builder.SetMode(SandboxMode.Build);
                Assert.AreEqual(0, pool.ActiveCount, "Debris is cleared when returning to build.");
                Assert.IsTrue(block.gameObject.activeSelf, "The block is whole again in build mode.");
                Assert.IsFalse(block.IsAwake);
                Assert.IsFalse(block.IsBroken);
            }

            Assert.AreEqual(capacity, pool.Capacity);
            Assert.AreEqual(poolChildren, pool.transform.childCount, "Pool did not grow.");
            Assert.AreEqual(1, view.SpawnedCount);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }
    }
}
