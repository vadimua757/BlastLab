using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>
    /// QA additions for challenge mode (TASK 012): level list locks, launch gating, HUD text, back button on every
    /// screen, a damaged progress file, locked start objects under the pointer, and the restrictions that must not
    /// leak into the free sandbox. The player's challenges.json is moved aside for each test and put back afterwards.
    /// </summary>
    public class ChallengeUiPlayModeTests
    {
        private const float TimeoutSeconds = 15f;
        private const float LongPress = 0.4f;
        private const string FirstLevel = "challenge_01_tower";
        private static readonly ObjectId GasCanister = new ObjectId("charge_gas_canister");
        private static readonly ObjectId Dynamite = new ObjectId("charge_dynamite");

        private string progressFile;
        private string[] backups;
        private GameFlow flow;
        private GameBootstrapper shell;

        [SetUp]
        public void SetUp()
        {
            progressFile = SavePaths.ChallengeProgressFile;
            var files = new[] { progressFile, progressFile + ".bak" };
            backups = new string[files.Length];
            for (var i = 0; i < files.Length; i++)
            {
                if (!File.Exists(files[i])) continue;
                backups[i] = files[i] + ".testbackup";
                File.Copy(files[i], backups[i], true);
                File.Delete(files[i]);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            foreach (var name in new[] { "Sandbox", "MainMenu" })
                if (SceneManager.GetSceneByName(name).isLoaded)
                    yield return SceneManager.UnloadSceneAsync(name);

            var files = new[] { progressFile, progressFile + ".bak" };
            for (var i = 0; i < files.Length; i++)
            {
                if (File.Exists(files[i])) File.Delete(files[i]);
                if (backups[i] == null) continue;
                File.Copy(backups[i], files[i], true);
                File.Delete(backups[i]);
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator FreshProgress_OnlyFirstLevelOpen_CardsShowLocks()
        {
            yield return LoadMenu();
            Assert.IsTrue(flow.TryOpenChallengeSelect());
            var select = Object.FindAnyObjectByType<ChallengeSelectView>(FindObjectsInactive.Include);
            Assert.IsTrue(select.gameObject.activeInHierarchy);
            Assert.AreEqual(4, select.CardCount);
            Assert.IsTrue(select.Card(0).IsUnlocked);
            Assert.IsTrue(select.Card(0).Button.interactable);
            for (var i = 0; i < 4; i++) Assert.AreEqual(0, select.Card(i).Stars, $"card {i} has no stars yet");
            for (var i = 1; i < 4; i++)
            {
                Assert.IsFalse(select.Card(i).IsUnlocked, $"card {i} locked");
                Assert.IsFalse(select.Card(i).Button.interactable, $"card {i} not clickable");
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator DamagedProgressFile_GameStarts_WithEmptyProgress()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(progressFile));
            File.WriteAllText(progressFile, "{ this is not json ]]]");
            yield return LoadMenu();
            Assert.IsNotNull(shell.ChallengeProgress, "no crash, empty progress");
            Assert.AreEqual(0, shell.ChallengeProgress.BestStars(FirstLevel));
            Assert.IsTrue(shell.ChallengeProgress.IsUnlocked(0));
            Assert.IsFalse(shell.ChallengeProgress.IsUnlocked(1));
            Assert.IsTrue(flow.TryOpenChallengeSelect());
            var select = Object.FindAnyObjectByType<ChallengeSelectView>(FindObjectsInactive.Include);
            Assert.IsTrue(select.Card(0).IsUnlocked);
            Assert.IsFalse(select.Card(1).IsUnlocked);
            Assert.IsTrue(flow.TryEnterChallenge(FirstLevel));
            yield return WaitFor(() => flow.States.Current == GameState.Challenge, TimeoutSeconds);
            yield return null;
            Assert.AreEqual(3, Sandbox().Builder.Layout.Count, "the level still plays");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Launch_NeedsCharge_HudTextFollows_ExhaustedAfterLastCharge()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            var builder = Sandbox().Builder;
            var hud = Object.FindAnyObjectByType<ChallengeHudView>();
            var mode = Field<Button>(Object.FindAnyObjectByType<BuildPanelView>(), "modeButton");

            Assert.IsFalse(builder.CanLaunch);
            Assert.IsFalse(mode.interactable, "Launch button disabled with 0 charges");
            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(SandboxMode.Build, builder.Mode);
            Assert.AreEqual("3 charges left", hud.ChargesLabel);
            Assert.AreEqual("Targets 0/1", hud.TargetsLabel);

            Assert.AreEqual(PlacementResult.Ok, builder.Place(GasCanister, new GridVector(-10, 0, 6), GridRotation.Deg0));
            Assert.AreEqual("2 charges left", hud.ChargesLabel);
            Assert.IsTrue(mode.interactable, "Launch enabled with a charge");
            Assert.AreEqual(PlacementResult.Ok, builder.Place(GasCanister, new GridVector(-8, 0, 6), GridRotation.Deg0));
            Assert.AreEqual("1 charge left", hud.ChargesLabel);
            Assert.AreEqual(PlacementResult.Ok, builder.Place(GasCanister, new GridVector(-6, 0, 6), GridRotation.Deg0));
            Assert.AreEqual("0 charges left", hud.ChargesLabel);
            Assert.AreEqual(PlacementResult.TooManyCharges, builder.Place(GasCanister, new GridVector(-4, 0, 6), GridRotation.Deg0));
            Assert.AreEqual("0 charges left", hud.ChargesLabel);

            // Removing a charge gives it back; Undo does too.
            var last = builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
            Assert.AreEqual(PlacementResult.Ok, builder.Delete(last));
            Assert.AreEqual("1 charge left", hud.ChargesLabel);
            Assert.IsTrue(builder.Undo());
            Assert.AreEqual("0 charges left", hud.ChargesLabel);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator AfterFailedAttempt_NoSecondLaunch_UntilRetry()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            var sandbox = Sandbox();
            var builder = sandbox.Builder;
            var result = Object.FindAnyObjectByType<ChallengeResultView>(FindObjectsInactive.Include);
            var hud = Object.FindAnyObjectByType<ChallengeHudView>();

            for (var i = 0; i < 3; i++)
                Assert.AreEqual(PlacementResult.Ok, builder.Place(Dynamite, new GridVector(6 + i * 2, 0, 6), GridRotation.Deg0));
            var ids = new List<int>();
            foreach (var placed in builder.Layout.Objects)
                if (!builder.IsLocked(placed.InstanceId)) ids.Add(placed.InstanceId);
            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(SandboxMode.Launch, builder.Mode);
            Assert.AreEqual("0 charges left", hud.ChargesLabel);
            var sceneView = Object.FindAnyObjectByType<SandboxView>();
            foreach (var id in ids)
            {
                Assert.IsTrue(sceneView.TryGetCharge(id, out var charge));
                Object.FindAnyObjectByType<BlastController>().Detonate(charge);
            }
            yield return WaitFor(() => result.IsVisible, 30f);
            Assert.AreEqual(ChallengePhase.Failed, sandbox.Challenge.Session.Phase);
            Assert.AreEqual(0, result.ShownStars);
            Assert.IsFalse(result.ShowsNext, "Next hidden on a failed level");

            // Build after the attempt: whole structure again, the same 3 charges; a new Launch is a fresh attempt that
            // is not charged twice (6 would break the star rules).
            builder.SetMode(SandboxMode.Build);
            Assert.AreEqual(ChallengePhase.Planning, sandbox.Challenge.Session.Phase);
            Assert.AreEqual("0 charges left", hud.ChargesLabel);
            Assert.AreEqual(PlacementResult.TooManyCharges, builder.Place(Dynamite, new GridVector(14, 0, 6), GridRotation.Deg0));
            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(3, sandbox.Challenge.Session.ChargesUsed, "not charged twice");
            Assert.IsTrue(sandbox.Challenge.Retry());
            yield return null;
            Assert.AreEqual(0, builder.CountCharges());
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Back_WithResultOpen_GoesToLevelList()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            var sandbox = Sandbox();
            var result = Object.FindAnyObjectByType<ChallengeResultView>(FindObjectsInactive.Include);
            var id = PlaceCharge(sandbox.Builder);
            sandbox.Builder.SetMode(SandboxMode.Launch);
            Detonate(id);
            yield return WaitFor(() => result.IsVisible, TimeoutSeconds);

            var menuLabel = result.MenuButton.GetComponentInChildren<Text>(true);
            Assert.IsNotNull(menuLabel);
            Assert.AreEqual("Levels", menuLabel.text, "the result's menu button leads to the level list");

            Assert.IsTrue(flow.HandleBack());
            yield return WaitFor(() => flow.States.Current == GameState.ChallengeSelect, TimeoutSeconds);
            Assert.IsFalse(SceneManager.GetSceneByName("Sandbox").isLoaded);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ResultLevelsButton_ReturnsToLevelList()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            var sandbox = Sandbox();
            var result = Object.FindAnyObjectByType<ChallengeResultView>(FindObjectsInactive.Include);
            var id = PlaceCharge(sandbox.Builder);
            sandbox.Builder.SetMode(SandboxMode.Launch);
            Detonate(id);
            yield return WaitFor(() => result.IsVisible, TimeoutSeconds);
            result.MenuButton.onClick.Invoke();
            yield return WaitFor(() => flow.States.Current == GameState.ChallengeSelect, TimeoutSeconds);
            var select = Object.FindAnyObjectByType<ChallengeSelectView>(FindObjectsInactive.Include);
            Assert.IsTrue(select.gameObject.activeInHierarchy);
            yield return null;
            Assert.AreEqual(3, select.Card(0).Stars, "the list shows the new result");
            Assert.IsTrue(select.Card(1).IsUnlocked, "second level opened");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Back_FromLevelList_GoesToMainMenu()
        {
            yield return LoadMenu();
            Assert.IsTrue(flow.TryOpenChallengeSelect());
            Assert.AreEqual(GameState.ChallengeSelect, flow.States.Current);
            Assert.IsTrue(flow.HandleBack());
            Assert.AreEqual(GameState.MainMenu, flow.States.Current);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Challenge_DisablesBenchSavesDebugBreak_FreeSandboxRestoresThem()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            var overlay = Object.FindAnyObjectByType<PerformanceOverlayView>(FindObjectsInactive.Include);
            var bench = overlay != null ? Field<Button>(overlay, "benchButton") : null;
            if (bench != null) Assert.IsFalse(bench.gameObject.activeSelf, "no Bench in a challenge");
            Assert.IsFalse(Object.FindAnyObjectByType<SaveLoadPanelView>().IsAvailable);
            Assert.IsFalse(Object.FindAnyObjectByType<LaunchTapController>().IsDebugBreakAllowed);

            Assert.IsTrue(flow.TryReturnToChallengeSelect());
            yield return WaitFor(() => flow.States.Current == GameState.ChallengeSelect, TimeoutSeconds);
            Assert.IsTrue(flow.TryCloseChallengeSelect());
            Assert.IsTrue(flow.TryEnterSandbox());
            yield return WaitFor(() => flow.States.Current == GameState.Sandbox, TimeoutSeconds);
            yield return null;

            var sandbox = Sandbox();
            Assert.IsNull(sandbox.Challenge);
            Assert.IsFalse(sandbox.Builder.Restrictions.IsActive, "no leftover restrictions");
            Assert.AreEqual(0, sandbox.Builder.Layout.Count, "no leftover level objects");
            var panel = Object.FindAnyObjectByType<BuildPanelView>();
            Assert.AreEqual(panel.CatalogButtonCount, panel.VisibleCatalogButtonCount);
            Assert.IsTrue(Object.FindAnyObjectByType<SaveLoadPanelView>().IsAvailable);
            Assert.IsTrue(Object.FindAnyObjectByType<LaunchTapController>().IsDebugBreakAllowed);
            overlay = Object.FindAnyObjectByType<PerformanceOverlayView>(FindObjectsInactive.Include);
            bench = overlay != null ? Field<Button>(overlay, "benchButton") : null;
            if (bench != null && overlay.gameObject.activeInHierarchy)
                Assert.IsTrue(bench.gameObject.activeSelf, "Bench is back in the free sandbox");
            Assert.IsFalse(Object.FindAnyObjectByType<ChallengeHudView>(FindObjectsInactive.Include).gameObject.activeSelf);
            Assert.AreEqual(PlacementResult.Ok, sandbox.Builder.Place(new ObjectId("block_cube"), new GridVector(0, 0, 0), GridRotation.Deg0));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator PointerOnLockedBlock_NoDrag_NoTrash_DuplicateRefused()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            yield return null;
            var sandbox = Sandbox();
            var builder = sandbox.Builder;
            var placement = Object.FindAnyObjectByType<PlacementController>();
            var panel = Object.FindAnyObjectByType<BuildPanelView>();
            var camera = Object.FindAnyObjectByType<CameraRigController>().GetComponent<Camera>();
            var view = Object.FindAnyObjectByType<SandboxView>();
            var trash = panel.TrashZone as TrashZoneView;

            var blockId = builder.Layout.Objects[0].InstanceId;
            Assert.IsTrue(builder.IsLocked(blockId));
            Assert.IsTrue(view.TryGetView(blockId, out var blockView));
            var point = (Vector2)camera.WorldToScreenPoint(blockView.transform.position);
            Assert.IsTrue(Physics.Raycast(camera.ScreenPointToRay(point), out var hit, 500f), "precondition: block under the pointer");
            Assert.IsNotNull(hit.collider.GetComponentInParent<PlacedObjectView>(), "precondition: a placed object is hit");

            var before = Snapshot(builder);
            var failures = new List<PlacementResult>();
            placement.ActionFailed += failures.Add;
            try
            {
                // Long press + move: no drag, no trash zone.
                placement.Process(PointerSample.Press(point));
                placement.Process(PointerSample.Hold(point, LongPress));
                Assert.AreNotEqual(DragState.Dragging, placement.DragState, "locked block cannot be picked up");
                placement.Process(PointerSample.Hold(point + new Vector2(120f, 0f)));
                Assert.AreNotEqual(DragState.Dragging, placement.DragState);
                if (trash != null) Assert.IsFalse(trash.IsVisible, "no trash zone without a drag");
                placement.Process(PointerSample.Release(point + new Vector2(120f, 0f)));
                Assert.AreEqual(before, Snapshot(builder), "nothing moved");

                // A tap may select it, but Delete / Duplicate / Rotate are refused with a hint.
                placement.Process(PointerSample.Press(point));
                placement.Process(PointerSample.Release(point));
                placement.DuplicateSelected();
                placement.DeleteSelected();
                placement.RotateAction();
                Assert.AreEqual(before, Snapshot(builder), "layout unchanged by Duplicate/Delete/Rotate");
                if (placement.SelectedInstance != 0)
                    Assert.IsTrue(failures.Contains(PlacementResult.ObjectLocked), "the hint says the block is part of the level");
                Assert.IsFalse(builder.CanUndo, "refused actions are not recorded");
            }
            finally
            {
                placement.ActionFailed -= failures.Add;
            }
        }

        // ------------------------------------------------------------------ Helpers

        private static string Snapshot(SandboxBuilder builder)
        {
            var parts = new List<string>();
            foreach (var o in builder.Layout.Objects) parts.Add($"{o.InstanceId}:{o.ObjectId}:{o.Position}:{o.Rotation}");
            return string.Join("|", parts);
        }

        private static T Field<T>(object owner, string name) where T : class
        {
            var info = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(info, $"field {name}");
            return (T)info.GetValue(owner);
        }

        private IEnumerator LoadMenu()
        {
            yield return SceneManager.LoadSceneAsync("MainMenu", LoadSceneMode.Additive);
            shell = Object.FindAnyObjectByType<GameBootstrapper>();
            Assert.IsNotNull(shell, "GameBootstrapper not found in MainMenu.");
            flow = shell.Flow;
            Assert.AreEqual(GameState.MainMenu, flow.States.Current);
        }

        private IEnumerator EnterLevel(string id)
        {
            Assert.IsTrue(flow.TryOpenChallengeSelect());
            Assert.IsTrue(flow.TryEnterChallenge(id));
            yield return WaitFor(() => flow.States.Current == GameState.Challenge, TimeoutSeconds);
            yield return null;
        }

        private static SandboxBootstrapper Sandbox()
        {
            var sandbox = Object.FindAnyObjectByType<SandboxBootstrapper>();
            Assert.IsNotNull(sandbox);
            return sandbox;
        }

        private static int PlaceCharge(SandboxBuilder builder)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(GasCanister, new GridVector(2, 2, 0), GridRotation.Deg0));
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        private static void Detonate(int chargeId)
        {
            Assert.IsTrue(Object.FindAnyObjectByType<SandboxView>().TryGetCharge(chargeId, out var charge));
            Object.FindAnyObjectByType<BlastController>().Detonate(charge);
        }

        private static IEnumerator WaitFor(Func<bool> condition, float seconds)
        {
            var deadline = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Condition not met within {seconds} s.");
                yield return null;
            }
        }
    }
}
