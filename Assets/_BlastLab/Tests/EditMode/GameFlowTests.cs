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
        public void HandleBack_InSandboxWithOpenWindow_ClosesWindowFirst()
        {
            flow.TryEnterSandbox();
            loader.Complete();
            var window = new FakeWindow { Open = true };
            flow.Back.Add(window);

            Assert.IsTrue(flow.HandleBack());
            Assert.IsFalse(window.Open, "the window closes");
            Assert.IsNull(loader.LastUnloaded, "the Sandbox stays");
            Assert.AreEqual(GameState.Sandbox, flow.States.Current);

            Assert.IsTrue(flow.HandleBack(), "next press leaves the Sandbox");
            Assert.AreEqual("Sandbox", loader.LastUnloaded);
        }

        private sealed class FakeWindow : IBackHandler
        {
            public bool Open;

            public bool TryHandleBack()
            {
                if (!Open) return false;
                Open = false;
                return true;
            }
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

        // --- Challenges ---

        private void EnterChallenge(string id)
        {
            Assert.IsTrue(flow.TryOpenChallengeSelect());
            Assert.IsTrue(flow.TryEnterChallenge(id));
            loader.Complete();
        }

        [Test]
        public void ChallengeSelect_OpensAndCloses_WithoutSceneLoads()
        {
            Assert.IsTrue(flow.TryOpenChallengeSelect());
            Assert.AreEqual(GameState.ChallengeSelect, flow.States.Current);
            Assert.IsNull(loader.LastLoaded);
            Assert.IsFalse(flow.TryOpenChallengeSelect());
            Assert.IsFalse(flow.TryEnterSandbox(), "the free sandbox starts from the menu only");

            Assert.IsTrue(flow.TryCloseChallengeSelect());
            Assert.AreEqual(GameState.MainMenu, flow.States.Current);
            Assert.IsFalse(flow.TryCloseChallengeSelect());
        }

        [Test]
        public void EnterChallenge_LoadsSandbox_ThenChangesState_AndRemembersId()
        {
            flow.TryOpenChallengeSelect();
            Assert.IsFalse(flow.TryEnterChallenge(""));
            Assert.IsTrue(flow.TryEnterChallenge("challenge_01"));
            Assert.AreEqual("Sandbox", loader.LastLoaded);
            Assert.AreEqual(GameState.ChallengeSelect, flow.States.Current, "state waits for the load");
            Assert.AreEqual("challenge_01", flow.ActiveChallengeId);
            Assert.IsFalse(flow.TryEnterChallenge("challenge_02"), "busy");

            loader.Complete();
            Assert.AreEqual(GameState.Challenge, flow.States.Current);
            Assert.AreEqual("challenge_01", flow.ActiveChallengeId);
        }

        [Test]
        public void EnterChallenge_FromMainMenu_IsIgnored()
        {
            Assert.IsFalse(flow.TryEnterChallenge("challenge_01"));
            Assert.IsNull(flow.ActiveChallengeId);
        }

        [Test]
        public void ReturnToChallengeSelect_UnloadsSandbox_AndClearsId()
        {
            EnterChallenge("challenge_01");
            Assert.IsFalse(flow.TryReturnToMainMenu(), "a level returns to the list, not the menu");

            Assert.IsTrue(flow.TryReturnToChallengeSelect());
            Assert.AreEqual("Sandbox", loader.LastUnloaded);
            loader.Complete();
            Assert.AreEqual(GameState.ChallengeSelect, flow.States.Current);
            Assert.IsNull(flow.ActiveChallengeId);
        }

        [Test]
        public void SetActiveChallenge_OnlyInsideALoadedLevel()
        {
            Assert.IsFalse(flow.SetActiveChallenge("challenge_02"), "main menu");
            flow.TryOpenChallengeSelect();
            Assert.IsFalse(flow.SetActiveChallenge("challenge_02"), "level list");
            Assert.IsTrue(flow.TryEnterChallenge("challenge_01"));
            Assert.IsFalse(flow.SetActiveChallenge("challenge_02"), "still loading");
            loader.Complete();

            Assert.IsFalse(flow.SetActiveChallenge(""));
            Assert.IsFalse(flow.SetActiveChallenge(null));
            Assert.AreEqual("challenge_01", flow.ActiveChallengeId);
            Assert.IsTrue(flow.SetActiveChallenge("challenge_02"));
            Assert.AreEqual("challenge_02", flow.ActiveChallengeId);

            flow.TryReturnToChallengeSelect();
            loader.Complete();
            Assert.IsNull(flow.ActiveChallengeId);
            Assert.IsFalse(flow.SetActiveChallenge("challenge_03"));
        }

        [Test]
        public void HandleBack_InChallenge_WindowFirst_ThenLevelList_ThenMenu()
        {
            EnterChallenge("challenge_01");
            var window = new FakeWindow { Open = true };
            flow.Back.Add(window);

            Assert.IsTrue(flow.HandleBack());
            Assert.IsFalse(window.Open);
            Assert.AreEqual(GameState.Challenge, flow.States.Current);

            Assert.IsTrue(flow.HandleBack());
            Assert.IsTrue(flow.HandleBack(), "ignored while unloading");
            loader.Complete();
            Assert.AreEqual(GameState.ChallengeSelect, flow.States.Current);

            Assert.IsTrue(flow.HandleBack());
            Assert.AreEqual(GameState.MainMenu, flow.States.Current);
            Assert.IsFalse(flow.HandleBack(), "main menu: the caller quits");
        }

        [Test]
        public void Constructor_RejectsEmptySceneName() =>
            Assert.Throws<ArgumentException>(() => new GameFlow(new GameStateMachine(), loader, ""));
    }
}
