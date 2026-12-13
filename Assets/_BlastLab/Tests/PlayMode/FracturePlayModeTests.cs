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
    /// <summary>Every breakable catalog object breaks into its own pre-made pieces, with dust, from the pools.</summary>
    public class FracturePlayModeTests
    {
        [UnityTest, Timeout(60000)]
        public IEnumerator EveryObject_BreaksIntoItsPieces_WithEffects()
        {
            // Additive: Single would unload the Test Runner's own scene.
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);

            // Test code only: runtime code never searches for objects.
            var builder = Object.FindAnyObjectByType<SandboxBootstrapper>().Builder;
            var view = Object.FindAnyObjectByType<SandboxView>();
            var pool = Object.FindAnyObjectByType<DebrisPool>();
            var breakEffects = Object.FindAnyObjectByType<BreakEffectsView>();
            Assert.IsNotNull(breakEffects, "BreakEffectsView not found.");

            // One of each breakable object, spread out along X.
            var x = -38;
            foreach (var spec in builder.Catalog.All)
            {
                if (spec.Category == ObjectCategory.Charge) continue;
                Assert.AreEqual(PlacementResult.Ok, builder.Place(spec.Id, new GridVector(x, 0, 10), GridRotation.Deg0), spec.Id.ToString());
                x += spec.Size.X + 2;
            }

            var capacity = pool.Capacity;
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();

            foreach (var placed in builder.Layout.Objects)
            {
                Assert.IsTrue(view.TryGetBlock(placed.InstanceId, out var block), placed.ObjectId.ToString());
                pool.ReleaseAll();

                // Counted before breaking: multi-part objects (car, bicycle) lose their parts when they break.
                var pieces = block.PieceCount;
                block.Break();
                Assert.GreaterOrEqual(pieces, 1, $"{placed.ObjectId} has pieces (metal drums stay in one piece).");
                Assert.AreEqual(pieces + block.ChipsSpawned, pool.ActiveCount, $"{placed.ObjectId}: all its pieces (and chips) come from the pool.");
                yield return null;
            }

            Assert.Greater(breakEffects.ActiveEffectCount, 0, "Dust/chips effects played.");
            Assert.LessOrEqual(breakEffects.ActiveEffectCount, breakEffects.EffectBudget);
            Assert.AreEqual(capacity, pool.Capacity, "The pool did not grow.");

            builder.SetMode(SandboxMode.Build);
            Assert.AreEqual(0, breakEffects.ActiveEffectCount);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }
    }
}
