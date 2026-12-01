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
    /// <summary>Sets off Blast Orbs in the real Sandbox scene: damage, chain reaction, and reset in build mode.</summary>
    public class BlastPlayModeTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");
        private static readonly ObjectId Orb = new ObjectId("charge_gas_canister");

        private SandboxBuilder builder;

        private int Place(ObjectId id, int x)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(id, new GridVector(x, 0, 0), GridRotation.Deg0), $"{id} at x={x}");
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator Orb_BreaksNearbyBlock_ChainsToNearOrb_NotToFarOrb()
        {
            // Additive: Single would unload the Test Runner's own scene.
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);

            // Test code only: runtime code never searches for objects.
            builder = Object.FindAnyObjectByType<SandboxBootstrapper>().Builder;
            var view = Object.FindAnyObjectByType<SandboxView>();
            var blasts = Object.FindAnyObjectByType<BlastController>();
            var pool = Object.FindAnyObjectByType<DebrisPool>();

            var first = Place(Orb, 0);      // centre at 0.25 m
            var cube = Place(Cube, 1);      // spans 0.5..1.5 m, right next to the first orb
            var near = Place(Orb, 4);       // 2 m from the first orb: inside its reach
            var far = Place(Orb, 30);       // 15 m away: outside every reach

            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();

            view.TryGetCharge(first, out var firstCharge);
            view.TryGetCharge(near, out var nearCharge);
            view.TryGetCharge(far, out var farCharge);
            view.TryGetBlock(cube, out var block);

            var detonated = 0;
            blasts.ChargeDetonated += (id, center, level, profile) => detonated++;
            blasts.Detonate(firstCharge);
            yield return null;

            Assert.IsTrue(firstCharge.IsDetonated);
            Assert.IsTrue(block.IsBroken, "A Light block right next to the orb breaks.");
            Assert.Greater(pool.ActiveCount, 0, "Debris appeared.");

            yield return new WaitForSeconds(0.6f); // chain delay is 0.25 s
            Assert.IsTrue(nearCharge.IsDetonated, "The orb in reach went off by chain reaction.");
            Assert.IsFalse(farCharge.IsDetonated, "The far orb stayed.");
            Assert.AreEqual(2, detonated);

            builder.SetMode(SandboxMode.Build);
            Assert.IsFalse(firstCharge.IsDetonated);
            Assert.IsTrue(firstCharge.gameObject.activeSelf, "Orbs come back in build mode.");
            Assert.IsFalse(block.IsBroken);
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator Detonate_IsIgnoredInBuildMode()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            builder = Object.FindAnyObjectByType<SandboxBootstrapper>().Builder;
            var view = Object.FindAnyObjectByType<SandboxView>();
            var blasts = Object.FindAnyObjectByType<BlastController>();

            var orb = Place(Orb, 0);
            view.TryGetCharge(orb, out var charge);
            blasts.Detonate(charge);
            yield return null;
            Assert.IsFalse(charge.IsDetonated);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }
    }
}
