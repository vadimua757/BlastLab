using System;
using System.Collections;
using BlastLab.Application;
using BlastLab.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BlastLab.Tests.PlayMode
{
    public class SceneFlowPlayModeTests
    {
        private const float TimeoutSeconds = 10f;

        // Additive, not Single: Single would unload the Test Runner's own scene and its controller, and the test would hang.
        [UnityTest, Timeout(30000)]
        public IEnumerator MainMenu_ToSandbox_AndBack()
        {
            yield return SceneManager.LoadSceneAsync("MainMenu", LoadSceneMode.Additive);

            // Test code only: runtime code never searches for objects.
            var bootstrapper = UnityEngine.Object.FindAnyObjectByType<GameBootstrapper>();
            Assert.IsNotNull(bootstrapper, "GameBootstrapper not found in MainMenu.");
            var flow = bootstrapper.Flow;
            Assert.AreEqual(GameState.MainMenu, flow.States.Current);

            Assert.IsTrue(flow.TryEnterSandbox());
            yield return WaitFor(() => flow.States.Current == GameState.Sandbox);
            Assert.IsTrue(SceneManager.GetSceneByName("Sandbox").isLoaded);
            Assert.AreEqual("Sandbox", SceneManager.GetActiveScene().name);

            Assert.IsTrue(flow.HandleBack());
            yield return WaitFor(() => flow.States.Current == GameState.MainMenu);
            Assert.IsFalse(SceneManager.GetSceneByName("Sandbox").isLoaded);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var name in new[] { "Sandbox", "MainMenu" })
            {
                if (SceneManager.GetSceneByName(name).isLoaded)
                    yield return SceneManager.UnloadSceneAsync(name);
            }
        }

        private static IEnumerator WaitFor(Func<bool> condition)
        {
            var deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"Condition not met within {TimeoutSeconds} s.");
                yield return null;
            }
        }
    }
}
