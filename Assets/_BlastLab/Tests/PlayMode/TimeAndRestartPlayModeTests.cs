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
    /// <summary>Restarting a launch in the real Sandbox scene, and slow motion that never leaks out of it.</summary>
    public class TimeAndRestartPlayModeTests
    {
        private const float Tolerance = 1e-6f;

        [UnityTest, Timeout(30000)]
        public IEnumerator Restart_PutsEverythingBack_AndStaysInLaunch()
        {
            // Additive: Single would unload the Test Runner's own scene.
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);

            // Test code only: runtime code never searches for objects.
            var bootstrapper = Object.FindAnyObjectByType<SandboxBootstrapper>();
            var builder = bootstrapper.Builder;
            var view = Object.FindAnyObjectByType<SandboxView>();
            var blasts = Object.FindAnyObjectByType<BlastController>();
            var pool = Object.FindAnyObjectByType<DebrisPool>();
            var effects = Object.FindAnyObjectByType<BlastEffectsView>();

            builder.Place(new ObjectId("charge_gas_canister"), new GridVector(0, 0, 0), GridRotation.Deg0);
            var orbId = builder.Layout.Objects[0].InstanceId;
            builder.Place(new ObjectId("block_cube"), new GridVector(1, 0, 0), GridRotation.Deg0);
            var cubeId = builder.Layout.Objects[1].InstanceId;

            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            view.TryGetCharge(orbId, out var orb);
            view.TryGetBlock(cubeId, out var cube);
            var cubeStart = cube.transform.position;

            blasts.Detonate(orb);
            yield return null;
            Assert.IsTrue(cube.IsBroken);

            Assert.IsTrue(builder.RestartLaunch());
            Assert.AreEqual(SandboxMode.Launch, builder.Mode);
            Assert.IsFalse(orb.IsDetonated, "The orb is back.");
            Assert.IsTrue(orb.gameObject.activeSelf);
            Assert.IsFalse(cube.IsBroken, "The block is whole again.");
            Assert.AreEqual(cubeStart, cube.transform.position);
            Assert.AreEqual(0, pool.ActiveCount, "Debris cleared.");
            Assert.AreEqual(0, effects.ActiveEffectCount, "Effects cleared.");

            // The same launch can be played again right away.
            yield return new WaitForFixedUpdate();
            blasts.Detonate(orb);
            yield return null;
            Assert.IsTrue(cube.IsBroken, "Blocks are armed again after a restart.");
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator SlowMotion_IsUndoneByBuildMode_AndByLeavingTheScene()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            var bootstrapper = Object.FindAnyObjectByType<SandboxBootstrapper>();
            var builder = bootstrapper.Builder;
            var time = bootstrapper.TimeControl;
            var baseStep = Time.fixedDeltaTime;

            builder.SetMode(SandboxMode.Launch);
            time.SetSlow(true);
            Assert.AreEqual(0.25f, Time.timeScale, Tolerance);
            Assert.AreEqual(baseStep * 0.25f, Time.fixedDeltaTime, Tolerance);

            builder.SetMode(SandboxMode.Build);
            Assert.AreEqual(1f, Time.timeScale, Tolerance, "Build mode returns to normal speed.");
            Assert.AreEqual(baseStep, Time.fixedDeltaTime, Tolerance);

            builder.SetMode(SandboxMode.Launch);
            time.SetPaused(true);
            Assert.AreEqual(0f, Time.timeScale);

            yield return SceneManager.UnloadSceneAsync("Sandbox");
            Assert.AreEqual(1f, Time.timeScale, Tolerance, "Leaving the sandbox never leaves the game paused.");
            Assert.AreEqual(baseStep, Time.fixedDeltaTime, Tolerance);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
            Time.timeScale = 1f; // never leak a paused clock into other tests
        }
    }
}
