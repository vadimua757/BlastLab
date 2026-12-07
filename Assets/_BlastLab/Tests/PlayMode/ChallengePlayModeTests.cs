using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Infrastructure;
using BlastLab.Presentation;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>
    /// Challenge mode in the real scenes: menu → level list → level, restrictions, result, retry, progress file and
    /// the back button. The player's challenges.json is moved aside for the test and put back afterwards.
    /// </summary>
    public class ChallengePlayModeTests
    {
        private const float TimeoutSeconds = 15f;
        private const string FirstLevel = "challenge_01_tower";
        private static readonly ObjectId GasCanister = new ObjectId("charge_gas_canister");
        private static readonly ObjectId Cube = new ObjectId("block_cube");
        private static readonly ObjectId Dynamite = new ObjectId("charge_dynamite");

        // Level 1: three stacked barrels; the top barrel (cells 0..1, 4..5, 0..1) is the target.
        // A gas canister beside the middle barrel brings the target down with one charge.
        private static readonly GridVector FarFromTower = new GridVector(6, 0, 0); // a dynamite stick there fails
        private static readonly GridVector BesideTarget = new GridVector(2, 2, 0);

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
        public IEnumerator MenuToLevel_PlaceCharge_Launch_ShowsResult_RetryRestores()
        {
            yield return LoadMenu();
            Assert.IsNotNull(shell.ChallengeProgress, "a valid catalog ships with the game");
            yield return EnterLevel(FirstLevel);

            var sandbox = Sandbox();
            var builder = sandbox.Builder;
            var runner = sandbox.Challenge;
            var hud = Object.FindAnyObjectByType<ChallengeHudView>();
            var result = Object.FindAnyObjectByType<ChallengeResultView>(FindObjectsInactive.Include);
            Assert.IsNotNull(runner, "the shell turned the scene into a challenge");
            Assert.IsTrue(hud.gameObject.activeInHierarchy, "level HUD shown");
            Assert.AreEqual(FirstLevel, runner.CurrentSpec.Id);
            Assert.AreEqual(3, builder.Layout.Count, "start structure loaded");
            Assert.AreEqual(1, Object.FindAnyObjectByType<SandboxView>().TargetMarkerCount, "the target is marked");
            Assert.AreEqual("3 charges left", hud.ChargesLabel);

            var chargeId = PlaceCharge(builder);
            Assert.AreEqual("2 charges left", hud.ChargesLabel);
            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(ChallengePhase.Running, runner.Session.Phase);
            Detonate(chargeId);

            yield return WaitFor(() => result.IsVisible, TimeoutSeconds);
            Assert.AreEqual(ChallengePhase.Completed, runner.Session.Phase);
            Assert.AreEqual(3, result.ShownStars, "1 charge = 3 stars");
            Assert.IsTrue(result.ShowsNewBest);
            Assert.IsTrue(result.ShowsNext, "level 2 is now open");
            Assert.AreEqual("Targets 1/1", hud.TargetsLabel);

            // Acceptance: Retry restores the level in under 2 s (click → start structure whole, charges gone).
            var view = Object.FindAnyObjectByType<SandboxView>();
            var retryStart = Time.realtimeSinceStartup;
            result.RetryButton.onClick.Invoke();
            yield return WaitFor(() => IsRestored(builder, runner, view), TimeoutSeconds);
            var retrySeconds = Time.realtimeSinceStartup - retryStart;
            Assert.Less(retrySeconds, 2f, $"Retry restored the level in {retrySeconds:0.00} s");
            yield return null; // destroyed charge views go at the end of the frame
            Assert.AreEqual(SandboxMode.Build, builder.Mode);
            Assert.AreEqual(ChallengePhase.Planning, runner.Session.Phase);
            Assert.AreEqual(3, builder.Layout.Count, "only the start structure is left");
            Assert.AreEqual(0, builder.CountCharges());
            foreach (var placed in builder.Layout.Objects)
            {
                Assert.IsTrue(view.TryGetBlock(placed.InstanceId, out var block));
                Assert.IsFalse(block.IsBroken, $"#{placed.InstanceId} whole again");
                Assert.IsTrue(block.gameObject.activeSelf);
            }
            Assert.AreEqual("3 charges left", hud.ChargesLabel);
            Assert.AreEqual("Targets 0/1", hud.TargetsLabel);
            Assert.IsFalse(result.IsShown);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Next_LoadsTheNextLevel_InTheSameScene()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            var sandbox = Sandbox();
            var result = Object.FindAnyObjectByType<ChallengeResultView>(FindObjectsInactive.Include);
            var chargeId = PlaceCharge(sandbox.Builder);
            sandbox.Builder.SetMode(SandboxMode.Launch);
            Detonate(chargeId);
            yield return WaitFor(() => result.IsVisible, TimeoutSeconds);

            result.NextButton.onClick.Invoke();
            yield return null;
            Assert.AreEqual("challenge_02_wall", sandbox.Challenge.CurrentSpec.Id);
            Assert.AreEqual("challenge_02_wall", flow.ActiveChallengeId, "the flow knows the level changed");
            Assert.AreEqual(GameState.Challenge, flow.States.Current);
            Assert.AreEqual(SandboxMode.Build, sandbox.Builder.Mode);
            Assert.AreEqual(sandbox.Challenge.CurrentSpec.StartObjects.Count, sandbox.Builder.Layout.Count);
            Assert.AreEqual(4, Object.FindAnyObjectByType<SandboxView>().TargetMarkerCount);
            Assert.IsFalse(result.IsShown);
            Assert.AreEqual("Targets 0/3", Object.FindAnyObjectByType<ChallengeHudView>().TargetsLabel);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator StartObjects_AreLocked_OnlyAllowedChargesShown()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            var sandbox = Sandbox();
            var builder = sandbox.Builder;

            foreach (var placed in builder.Layout.Objects)
            {
                Assert.IsTrue(builder.IsLocked(placed.InstanceId));
                Assert.AreEqual(PlacementResult.ObjectLocked, builder.Delete(placed.InstanceId));
                Assert.AreEqual(PlacementResult.ObjectLocked, builder.Rotate(placed.InstanceId));
                Assert.AreEqual(PlacementResult.ObjectLocked, builder.Duplicate(placed.InstanceId, out _));
            }
            Assert.AreEqual(PlacementResult.NotAllowed, builder.Place(Cube, new GridVector(10, 0, 10), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.NotAllowed, builder.Place(new ObjectId("charge_tnt_crate"), new GridVector(10, 0, 10), GridRotation.Deg0),
                "level 1 does not allow the TNT crate");

            var panel = Object.FindAnyObjectByType<BuildPanelView>();
            Assert.AreEqual(3, panel.VisibleCatalogButtonCount, "dynamite, bundle, gas canister");
            Assert.IsTrue(panel.IsCatalogItemShown(GasCanister));
            Assert.IsFalse(panel.IsCatalogItemShown(Cube));

            Assert.IsFalse(Object.FindAnyObjectByType<SaveLoadPanelView>().IsAvailable, "no saves in a challenge");
            Assert.IsFalse(Object.FindAnyObjectByType<LaunchTapController>().IsDebugBreakAllowed);

            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(SandboxMode.Build, builder.Mode, "no launch without a charge");

            for (var i = 0; i < 3; i++)
                Assert.AreEqual(PlacementResult.Ok, builder.Place(GasCanister, new GridVector(-10 + i * 2, 0, 6), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.TooManyCharges, builder.Place(GasCanister, new GridVector(6, 0, 6), GridRotation.Deg0));
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Progress_PersistsAcrossReload()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            var sandbox = Sandbox();
            var chargeId = PlaceCharge(sandbox.Builder);
            sandbox.Builder.SetMode(SandboxMode.Launch);
            Detonate(chargeId);
            yield return WaitFor(() => sandbox.Challenge.Session.Phase == ChallengePhase.Completed, TimeoutSeconds);

            Assert.IsTrue(File.Exists(progressFile), "saved on improvement");
            var saved = new JsonChallengeProgressRepository(progressFile).Load();
            Assert.AreEqual(3, saved.BestStars(FirstLevel));
            Assert.IsTrue(saved.TryGet(FirstLevel, out var record));
            Assert.AreEqual(1, record.FewestCharges);

            Assert.IsTrue(flow.TryReturnToChallengeSelect());
            yield return WaitFor(() => flow.States.Current == GameState.ChallengeSelect, TimeoutSeconds);
            yield return SceneManager.UnloadSceneAsync("MainMenu");

            yield return LoadMenu();
            var progress = shell.ChallengeProgress;
            Assert.AreEqual(3, progress.BestStars(FirstLevel), "loaded from the file");
            Assert.IsTrue(progress.IsUnlocked(1), "level 2 open after a star on level 1");
            Assert.IsFalse(progress.IsUnlocked(2));

            Assert.IsTrue(flow.TryOpenChallengeSelect());
            var select = Object.FindAnyObjectByType<ChallengeSelectView>(FindObjectsInactive.Include);
            Assert.IsTrue(select.gameObject.activeInHierarchy, "level list shown");
            Assert.AreEqual(3, select.Card(0).Stars);
            Assert.IsTrue(select.Card(1).IsUnlocked);
            Assert.IsFalse(select.Card(2).IsUnlocked);
            Assert.IsFalse(select.Card(2).Button.interactable);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator AndroidBack_FromLevel_ReturnsToSelect()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            Assert.AreEqual(FirstLevel, flow.ActiveChallengeId);

            Assert.IsTrue(flow.HandleBack(), "Escape / Android back");
            yield return WaitFor(() => flow.States.Current == GameState.ChallengeSelect, TimeoutSeconds);
            Assert.IsFalse(SceneManager.GetSceneByName("Sandbox").isLoaded);
            Assert.IsNull(flow.ActiveChallengeId);
            var select = Object.FindAnyObjectByType<ChallengeSelectView>(FindObjectsInactive.Include);
            Assert.IsTrue(select.gameObject.activeInHierarchy, "back on the level list");

            Assert.IsTrue(flow.HandleBack());
            Assert.AreEqual(GameState.MainMenu, flow.States.Current);
            Assert.IsFalse(flow.HandleBack(), "main menu: the app quits");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator FreeSandbox_Unchanged()
        {
            yield return LoadMenu();
            Assert.IsTrue(flow.TryEnterSandbox());
            yield return WaitFor(() => flow.States.Current == GameState.Sandbox, TimeoutSeconds);

            var sandbox = Sandbox();
            var builder = sandbox.Builder;
            Assert.IsNull(sandbox.Challenge);
            Assert.IsFalse(builder.Restrictions.IsActive);
            var panel = Object.FindAnyObjectByType<BuildPanelView>();
            Assert.AreEqual(panel.CatalogButtonCount, panel.VisibleCatalogButtonCount, "the whole catalog");
            Assert.IsTrue(Object.FindAnyObjectByType<SaveLoadPanelView>().IsAvailable);
            Assert.IsTrue(Object.FindAnyObjectByType<LaunchTapController>().IsDebugBreakAllowed);
            Assert.IsFalse(Object.FindAnyObjectByType<ChallengeHudView>(FindObjectsInactive.Include).gameObject.activeSelf);
            var rig = Object.FindAnyObjectByType<CameraRigController>();
            Assert.AreEqual(0f, rig.Orbit.TargetX, "the free sandbox keeps its start view (no level framing)");
            Assert.AreEqual(0f, rig.Orbit.TargetZ);

            Assert.AreEqual(PlacementResult.Ok, builder.Place(Cube, new GridVector(0, 0, 0), GridRotation.Deg0));
            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(SandboxMode.Launch, builder.Mode, "launch without charges is fine in the free sandbox");
            Assert.IsTrue(builder.RestartLaunch());
            builder.SetMode(SandboxMode.Build);
            Assert.AreEqual(PlacementResult.Ok, builder.Delete(builder.Layout.Objects[0].InstanceId));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Retry_10x_SteadyFrames_DoNotAllocate()
        {
            // In the Editor, idle time inside a throttled frame (targetFrameRate) is counted with editor allocations
            // that scale with the frame's wall time, so frames run unthrottled while measuring. What is left is the
            // test runner's own per-frame cost, measured first on an empty frame loop: the floor.
            var frameRate = UnityEngine.Application.targetFrameRate;
            UnityEngine.Application.targetFrameRate = -1;
            try
            {
                // Per phase (planning at 0, attempt at 3): frames measured, frames above the floor, most bytes in one frame.
                var floor = new long[3];
                var stats = new long[6];
                using (var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
                {
                    yield return null;
                    if (!gc.Valid) Assert.Ignore("The 'GC Allocated In Frame' counter is not available here.");
                    yield return MeasureIdle(gc, 120, floor);

                    yield return LoadMenu();
                    yield return EnterLevel(FirstLevel);
                    UnityEngine.Application.targetFrameRate = -1; // the shell set the game's frame rate on load
                    var sandbox = Sandbox();
                    for (var cycle = 0; cycle < 12; cycle++)
                        yield return PlayFailedAttempt(sandbox, gc, measure: cycle >= 2, floor[2], stats); // 2 warm-up cycles

                    Assert.AreEqual(3, sandbox.Builder.Layout.Count, "nothing piles up in the layout");
                }

                var report = $"planning {stats[1]}/{stats[0]} frames above the floor (most {stats[2]} B), " +
                             $"attempt {stats[4]}/{stats[3]} (most {stats[5]} B); floor {floor[2]} B over {floor[0]} empty frames";
                Debug.Log("[GC] " + report);
                Assert.Greater(stats[0], 100, "enough planning frames were measured");
                Assert.Greater(stats[3], 100, "enough attempt frames were measured");
                // A per-frame allocation (HUD, session, sampling) would show up in every frame; the per-sample path is
                // checked exactly in PlayFailedAttempt. The Editor itself allocates now and then (0.1–0.3 % of
                // frames, in planning and attempt alike, a few hundred bytes): allow under 1 %, nothing systematic.
                Assert.Less(stats[1] * 100, stats[0], "planning frames allocated: " + report);
                Assert.Less(stats[4] * 100, stats[3], "attempt frames allocated: " + report);
                Assert.Less(Math.Max(stats[2], stats[5]), 16384, "no steady frame allocates a lot (Editor noise reaches ~5 KB): " + report);
            }
            finally
            {
                UnityEngine.Application.targetFrameRate = frameRate;
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Level_FramesTheCamera_OnTheStartStructure()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            yield return null;
            var rig = Object.FindAnyObjectByType<CameraRigController>();
            var view = Object.FindAnyObjectByType<SandboxView>();
            Assert.IsTrue(view.TryGetLayoutBounds(out var bounds));
            Assert.Less(rig.Orbit.Distance, 18f, "closer than the free-sandbox start view");
            var free = FreeViewport();
            Assert.Less(free.yMax, 1f, "the level HUD takes the top of the screen");
            Assert.Greater(free.yMin, 0f, "the catalog takes the bottom");
            AssertInView(rig.GetComponent<Camera>(), bounds, free);
            AssertSunBehindCamera(rig);

            // The next level is framed again.
            var sandbox = Sandbox();
            var chargeId = PlaceCharge(sandbox.Builder);
            sandbox.Builder.SetMode(SandboxMode.Launch);
            Detonate(chargeId);
            var result = Object.FindAnyObjectByType<ChallengeResultView>(FindObjectsInactive.Include);
            yield return WaitFor(() => result.IsVisible, TimeoutSeconds);
            result.NextButton.onClick.Invoke();
            yield return null;
            Assert.IsTrue(view.TryGetLayoutBounds(out bounds));
            AssertInView(rig.GetComponent<Camera>(), bounds, FreeViewport());
            AssertSunBehindCamera(rig);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TargetMarker_StaysUpright_WhenTheTargetTilts()
        {
            yield return LoadMenu();
            yield return EnterLevel(FirstLevel);
            var builder = Sandbox().Builder;
            var view = Object.FindAnyObjectByType<SandboxView>();
            var targetId = 0;
            foreach (var placed in builder.Layout.Objects)
                if (placed.IsTarget) targetId = placed.InstanceId;
            Assert.IsTrue(view.TryGetView(targetId, out var target));
            var marker = target.transform.Find("TargetMarker");
            Assert.IsNotNull(marker);

            target.transform.rotation = Quaternion.Euler(0f, 30f, 70f); // knocked over (test only)
            yield return null;
            Assert.Less(Quaternion.Angle(Quaternion.identity, marker.rotation), 0.1f, "the ring stays flat");
            var targetCenter = target.transform.position + target.transform.rotation * (Vector3.up * 0.5f);
            Assert.Greater(marker.position.y, targetCenter.y, "above the target, not inside it");
        }

        // ------------------------------------------------------------------ Helpers

        // The test runner's own cost per frame, with the same nesting as PlayFailedAttempt.
        private static IEnumerator MeasureIdle(ProfilerRecorder gc, int frames, long[] stats)
        {
            yield return null;
            for (var i = 0; i < frames; i++)
            {
                yield return null;
                Count(gc, long.MaxValue, stats, 0);
            }
        }

        // One failed attempt (a dynamite stick far from the tower) and Retry. Steady frames — planning after the
        // retry's work, and the attempt after the blast's first frames until it ends — are measured when asked.
        private static IEnumerator PlayFailedAttempt(SandboxBootstrapper sandbox, ProfilerRecorder gc, bool measure,
            long floor, long[] stats)
        {
            var settle = Time.realtimeSinceStartup + 0.5f; // the retry's own work and the result window closing
            while (Time.realtimeSinceStartup < settle) yield return null;
            for (var i = 0; i < 1000; i++)
            {
                yield return null;
                if (measure) Count(gc, floor, stats, 0);
            }

            var builder = sandbox.Builder;
            Assert.AreEqual(PlacementResult.Ok, builder.Place(Dynamite, FarFromTower, GridRotation.Deg0));
            var chargeId = builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
            builder.SetMode(SandboxMode.Launch);
            Detonate(chargeId);
            var blast = Time.realtimeSinceStartup + 0.5f; // the blast itself: effects, sound, debris from pools
            while (Time.realtimeSinceStartup < blast) yield return null;

            var session = sandbox.Challenge.Session;
            if (measure && session.IsAttemptActive)
            {
                // Exact check of what runs every sample: the scene look-up and the session tick (moving: no finish).
                var view = Object.FindAnyObjectByType<SandboxView>();
                var debris = Object.FindAnyObjectByType<DebrisPool>();
                var blasts = Object.FindAnyObjectByType<BlastController>();
                var runner = sandbox.Challenge;
                Assert.That(() =>
                {
                    var speedSqr = Mathf.Max(view.MaxAwakeBlockSpeedSqr(), debris.MaxActiveSpeedSqr());
                    runner.Tick(0.001f, Mathf.Sqrt(speedSqr) + 10f, blasts.HasPendingDetonations);
                }, Is.Not.AllocatingGCMemory(), "sampling + session tick");
            }

            var deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (true)
            {
                yield return null;
                // The previous frame was steady only if the attempt is still on now (it did not end in that frame).
                if (!session.IsAttemptActive) break;
                if (measure) Count(gc, floor, stats, 3);
                if (Time.realtimeSinceStartup > deadline) Assert.Fail("The far attempt did not end.");
            }
            Assert.AreEqual(ChallengePhase.Failed, session.Phase, "a stick far from the tower fails");
            Assert.IsTrue(sandbox.Challenge.Retry());
        }

        // Allocation-free bookkeeping: frames, frames above the floor, the most bytes in one frame.
        private static void Count(ProfilerRecorder gc, long floor, long[] stats, int at)
        {
            var bytes = gc.LastValue;
            stats[at]++;
            if (bytes > floor) stats[at + 1]++;
            if (bytes > stats[at + 2]) stats[at + 2] = bytes;
        }

        private static bool IsRestored(SandboxBuilder builder, ChallengeRunner runner, SandboxView view)
        {
            if (builder.Mode != SandboxMode.Build || runner.Session.Phase != ChallengePhase.Planning || builder.CountCharges() != 0)
                return false;
            foreach (var placed in builder.Layout.Objects)
                if (!view.TryGetBlock(placed.InstanceId, out var block) || block.IsBroken || !block.gameObject.activeSelf) return false;
            return true;
        }

        /// <summary>Part of the screen not covered by the level HUD, catalog, tools and dev overlay.</summary>
        private static Rect FreeViewport()
        {
            var panel = Object.FindAnyObjectByType<BuildPanelView>();
            var hud = Object.FindAnyObjectByType<ChallengeHudView>();
            var overlay = Object.FindAnyObjectByType<PerformanceOverlayView>();
            Assert.IsNotNull(hud, "the level HUD is shown");
            var free = UiViewport.Free(panel.CatalogRect, panel.ToolsRect, (RectTransform)hud.transform,
                overlay != null ? (RectTransform)overlay.transform : null);
            // Independent check of the HUD: the free part lies below it.
            Assert.IsTrue(UiViewport.TryGetViewportRect((RectTransform)hud.transform, out var hudRect));
            Assert.LessOrEqual(free.yMax, hudRect.yMin + 1e-4f, "free part is below the HUD");
            return free;
        }

        private static void AssertInView(Camera camera, Bounds bounds, Rect viewport)
        {
            for (var i = 0; i < 8; i++)
            {
                var corner = bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                var p = camera.WorldToViewportPoint(corner);
                Assert.Greater(p.z, 0f, $"corner {corner} in front of the camera");
                Assert.That(p.x, Is.InRange(viewport.xMin, viewport.xMax), $"corner {corner} inside the free part horizontally ({p}, {viewport})");
                Assert.That(p.y, Is.InRange(viewport.yMin, viewport.yMax), $"corner {corner} inside the free part vertically ({p}, {viewport})");
            }
        }

        /// <summary>The camera looks roughly the way the sun shines, so the faces it sees are lit.</summary>
        private static void AssertSunBehindCamera(CameraRigController rig)
        {
            Light sun = null;
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional) sun = light;
            Assert.IsNotNull(sun, "the Sandbox has a sun");
            var view = rig.transform.forward;
            var shine = sun.transform.forward;
            var flatView = new Vector2(view.x, view.z).normalized;
            var flatShine = new Vector2(shine.x, shine.z).normalized;
            Assert.Greater(Vector2.Dot(flatView, flatShine), 0.5f, "sun behind or beside the camera, not in front of it");
        }

        private IEnumerator LoadMenu()
        {
            yield return SceneManager.LoadSceneAsync("MainMenu", LoadSceneMode.Additive);
            // Test code only: runtime code never searches for objects.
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
            Assert.AreEqual(PlacementResult.Ok, builder.Place(GasCanister, BesideTarget, GridRotation.Deg0));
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
