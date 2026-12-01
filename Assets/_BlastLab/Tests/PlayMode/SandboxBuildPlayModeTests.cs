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
    /// <summary>Loads the Sandbox scene on its own and checks that the builder, views and UI are wired together.</summary>
    public class SandboxBuildPlayModeTests
    {
        [UnityTest, Timeout(30000)]
        public IEnumerator PlaceUndoRedo_SpawnsAndRemovesSceneObjects()
        {
            // Additive: Single would unload the Test Runner's own scene.
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);

            // Test code only: runtime code never searches for objects.
            var bootstrapper = Object.FindAnyObjectByType<SandboxBootstrapper>();
            var view = Object.FindAnyObjectByType<SandboxView>();
            var panel = Object.FindAnyObjectByType<BuildPanelView>();
            Assert.IsNotNull(bootstrapper, "SandboxBootstrapper not found.");
            Assert.IsNotNull(view);
            Assert.IsNotNull(panel);

            var builder = bootstrapper.Builder;
            Assert.AreEqual(builder.Catalog.Count, panel.CatalogButtonCount, "One catalog button per object.");

            var result = builder.Place(new ObjectId("block_cube"), new GridVector(0, 0, 0), GridRotation.Deg0);
            Assert.AreEqual(PlacementResult.Ok, result);
            Assert.AreEqual(1, view.SpawnedCount);

            builder.Undo();
            yield return null; // Destroy happens at the end of the frame
            Assert.AreEqual(0, view.SpawnedCount);

            builder.Redo();
            Assert.AreEqual(1, view.SpawnedCount);

            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(PlacementResult.EditingLocked,
                builder.Place(new ObjectId("block_cube"), new GridVector(4, 0, 0), GridRotation.Deg0));
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }
    }
}
