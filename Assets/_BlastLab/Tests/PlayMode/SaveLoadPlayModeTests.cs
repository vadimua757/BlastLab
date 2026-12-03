using System;
using System.Collections;
using System.IO;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Infrastructure;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>Save, change and load in the real Sandbox scene: the scene objects follow the loaded layout.</summary>
    public class SaveLoadPlayModeTests
    {
        private string folder;

        [UnityTest, Timeout(30000)]
        public IEnumerator SaveChangeLoad_RestoresSceneObjects()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);

            var bootstrapper = Object.FindAnyObjectByType<SandboxBootstrapper>();
            var view = Object.FindAnyObjectByType<SandboxView>();
            Assert.IsNotNull(bootstrapper);
            Assert.IsNotNull(bootstrapper.Saves, "the save service is created by the bootstrapper");
            Assert.IsNotNull(Object.FindAnyObjectByType<SaveLoadPanelView>(), "the save window is in the scene");

            // A temp folder, so the test never touches the player's real saves.
            folder = Path.Combine(Path.GetTempPath(), "BlastLabPlaySaves_" + Guid.NewGuid().ToString("N"));
            var builder = bootstrapper.Builder;
            var saves = new LayoutSaveService(builder, new JsonLayoutRepository(folder));

            var cube = new ObjectId("block_cube");
            Assert.AreEqual(PlacementResult.Ok, builder.Place(cube, new GridVector(0, 0, 0), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.Ok, builder.Place(cube, new GridVector(6, 0, 0), GridRotation.Deg90));
            var movedId = builder.Layout.Objects[1].InstanceId;
            Assert.IsTrue(view.TryGetView(movedId, out var original));
            var savedPosition = original.transform.position;
            Assert.IsTrue(saves.Save(0, null, out var error), error);

            builder.Delete(builder.Layout.Objects[0].InstanceId);
            builder.Move(movedId, new GridVector(-8, 0, -8), GridRotation.Deg0);
            builder.Place(cube, new GridVector(8, 0, 8), GridRotation.Deg0);
            yield return null;
            Assert.AreEqual(2, view.SpawnedCount);

            Assert.IsTrue(saves.Load(0, out var skipped, out error), error);
            yield return null; // destroyed views go at the end of the frame
            Assert.AreEqual(0, skipped);
            Assert.AreEqual(2, view.SpawnedCount);
            Assert.IsTrue(view.TryGetView(movedId, out var restored));
            Assert.Less(Vector3.Distance(savedPosition, restored.transform.position), 0.01f);
            Assert.IsFalse(builder.CanUndo, "loading starts a fresh history");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (folder != null && Directory.Exists(folder)) Directory.Delete(folder, true);
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }
    }
}
