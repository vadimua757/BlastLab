using System;
using BlastLab.Application;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class GameFlowTests
    {
        /// <summary>Records requests; the test decides when the "scene operation" completes.</summary>
        private sealed class FakeSceneLoader : ISceneLoader
        {
            public string LastLoaded;
            public string LastUnloaded;
            public Action Pending;

            public void LoadAdditive(string sceneName, Action onLoaded) { LastLoaded = sceneName; Pending = onLoaded; }
            public void Unload(string sceneName, Action onUnloaded) { LastUnloaded = sceneName; Pending = onUnloaded; }

            public void Complete() { var p = Pending; Pending = null; p?.Invoke(); }
        }

        private FakeSceneLoader loader;
        private GameFlow flow;

        [SetUp]
        public void SetUp()
        {
            loader = new FakeSceneLoader();
            flow = new GameFlow(new GameStateMachine(), loader, "Sandbox");
            flow.Start();
        }

        [Test]
        public void Start_EntersMainMenu() => Assert.AreEqual(GameState.MainMenu, flow.States.Current);

        [Test]
        public void EnterSandbox_LoadsScene_ThenChangesState()
        {
            Assert.IsTrue(flow.TryEnterSandbox());
            Assert.AreEqual("Sandbox", loader.LastLoaded);
            Assert.AreEqual(GameState.MainMenu, flow.States.Current, "State must wait for the load to finish.");
            Assert.IsTrue(flow.IsBusy);

            loader.Complete();
            Assert.AreEqual(GameState.Sandbox, flow.States.Current);
            Assert.IsFalse(flow.IsBusy);
        }

        [Test]
        public void EnterSandbox_WhileLoading_IsIgnored()
        {
            flow.TryEnterSandbox();
            Assert.IsFalse(flow.TryEnterSandbox());
        }

        [Test]
        public void ReturnToMainMenu_UnloadsSandbox()
        {
            flow.TryEnterSandbox();
            loader.Complete();

            Assert.IsTrue(flow.TryReturnToMainMenu());
            Assert.AreEqual("Sandbox", loader.LastUnloaded);
            loader.Complete();
            Assert.AreEqual(GameState.MainMenu, flow.States.Current);
        }

        [Test]
        public void ReturnToMainMenu_FromMainMenu_IsIgnored() => Assert.IsFalse(flow.TryReturnToMainMenu());

        [Test]
        public void HandleBack_InSandbox_ReturnsToMenu()
        {
            flow.TryEnterSandbox();
            loader.Complete();

            Assert.IsTrue(flow.HandleBack());
            loader.Complete();
            Assert.AreEqual(GameState.MainMenu, flow.States.Current);
        }

        [Test]
        public void HandleBack_InMainMenu_IsNotConsumed() => Assert.IsFalse(flow.HandleBack());

        [Test]
        public void HandleBack_WhileLoading_IsConsumed()
        {
            flow.TryEnterSandbox();
            Assert.IsTrue(flow.HandleBack());
            Assert.IsNull(loader.LastUnloaded);
        }

        [Test]
        public void Constructor_RejectsEmptySceneName() =>
            Assert.Throws<ArgumentException>(() => new GameFlow(new GameStateMachine(), loader, ""));
    }
}
