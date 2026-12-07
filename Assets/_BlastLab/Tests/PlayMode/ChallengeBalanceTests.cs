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
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>
    /// Balance of the shipped challenge levels, played the way the game plays them: the level is entered from the
    /// menu, the reference charges are placed through <see cref="SandboxBuilder"/> (so the level's allowed charges
    /// and charge limit apply), Launch, every charge is set off through <see cref="BlastController"/> (a tap) and the
    /// <see cref="ChallengeSession"/> decides. Each level's 3-star reference solution must win 3 stars on
    /// <see cref="Runs"/> repeats out of <see cref="Runs"/>, and a clearly bad attempt must fail.
    /// Cells are grid cells (1 cell = 0.5 units). If a level layout changes, update the solutions here.
    /// Set BLASTLAB_CAPTURE_DIR to also save a PNG of each level before launch (needs a graphics device).
    /// </summary>
    public class ChallengeBalanceTests
    {
        private const int Runs = 10;
        private const float AttemptTimeoutSeconds = 20f;

        private const string Dynamite = "charge_dynamite";
        private const string Bundle = "charge_dynamite_bundle";
        private const string GasCanister = "charge_gas_canister";
        private const string TntCrate = "charge_tnt_crate";

        public readonly struct Charge
        {
            public Charge(string id, int x, int y, int z)
            {
                Id = id;
                Cell = new GridVector(x, y, z);
            }

            public string Id { get; }
            public GridVector Cell { get; }
            public override string ToString() => $"{Id}@({Cell.X},{Cell.Y},{Cell.Z})";
        }

        public sealed class Case
        {
            public Case(string level, string note, params Charge[] charges)
            {
                Level = level;
                Note = note;
                Charges = charges;
            }

            public string Level { get; }
            public string Note { get; }
            public Charge[] Charges { get; }
            public override string ToString() => $"{Level}: {Note}";
        }

        /// <summary>Reference 3-star solutions (one per level).</summary>
        public static IEnumerable<Case> ThreeStarSolutions()
        {
            // Three barrels, the top one is the target: a gas canister on the floor next to the bottom barrel.
            yield return new Case("challenge_01_tower", "gas canister beside the base",
                new Charge(GasCanister, 2, 0, 0));
            // Crate wall 6x3, the 4 middle crates of the top row are targets: a gas canister on top, in the middle.
            yield return new Case("challenge_02_wall", "gas canister on top of the wall, centre",
                new Charge(GasCanister, -1, 3, 0));
            // Barrel stack (left) and concrete watchtower (right): one gas canister per tower.
            yield return new Case("challenge_03_two_towers", "gas canister beside the barrels + gas canister on the platform",
                new Charge(GasCanister, -6, 0, 0), new Charge(GasCanister, 5, 5, 0));
            // Card house pyramid: a dynamite bundle on each of the two middle-floor pallets.
            yield return new Case("challenge_04_card_house", "dynamite bundle on each middle-floor pallet",
                new Charge(Bundle, -4, 4, 1), new Charge(Bundle, 3, 4, 0));
        }

        /// <summary>Clearly bad attempts: each must fail.</summary>
        public static IEnumerable<Case> BadAttempts()
        {
            yield return new Case("challenge_01_tower", "dynamite far from the tower",
                new Charge(Dynamite, 6, 0, 0));
            yield return new Case("challenge_02_wall", "weak bundle on top of the wall (2 of 3 targets)",
                new Charge(Bundle, -1, 3, 0));
            yield return new Case("challenge_03_two_towers", "one TNT crate between the towers",
                new Charge(TntCrate, -2, 0, 0));
            yield return new Case("challenge_04_card_house", "bundle on the top pallet only",
                new Charge(Bundle, -1, 6, 0));
        }

        private string progressFile;
        private string[] backups;
        private GameFlow flow;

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

            // Every level unlocked: 1 star on each, so any level can be entered directly.
            var data = new ChallengeProgressData();
            foreach (var level in new[] { "challenge_01_tower", "challenge_02_wall", "challenge_03_two_towers", "challenge_04_card_house" })
                data.Set(level, new ChallengeRecord(1, 5));
            Assert.IsTrue(new JsonChallengeProgressRepository(progressFile).TrySave(data, out var error), error);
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

        [UnityTest, Timeout(240000)]
        public IEnumerator ThreeStarSolution_WinsThreeStars_EveryRun([ValueSource(nameof(ThreeStarSolutions))] Case solution)
        {
            yield return EnterLevel(solution.Level);
            var sandbox = Object.FindAnyObjectByType<SandboxBootstrapper>();
            Assert.LessOrEqual(solution.Charges.Length, sandbox.Challenge.CurrentSpec.ThreeStarCharges, "a 3-star solution");

            var wins = 0;
            var log = new List<string>();
            for (var run = 0; run < Runs; run++)
            {
                if (run == 0) CaptureIfRequested(solution.Level);
                var result = new ChallengeResult[1];
                yield return Play(sandbox, solution, result);
                log.Add(result[0].ToString());
                if (result[0].IsCompleted && result[0].Stars == 3) wins++;
                Assert.IsTrue(sandbox.Challenge.Retry());
                yield return null;
                yield return null;
            }

            Debug.Log($"[Balance] {solution} ({string.Join(", ", solution.Charges)}): {wins}/{Runs} three-star wins; {string.Join(" | ", log)}");
            Assert.AreEqual(Runs, wins, $"{solution}: {string.Join(" | ", log)}");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator BadAttempt_Fails([ValueSource(nameof(BadAttempts))] Case attempt)
        {
            yield return EnterLevel(attempt.Level);
            var sandbox = Object.FindAnyObjectByType<SandboxBootstrapper>();
            var result = new ChallengeResult[1];
            yield return Play(sandbox, attempt, result);
            Debug.Log($"[Balance] bad attempt {attempt} ({string.Join(", ", attempt.Charges)}): {result[0]}, targets {sandbox.Challenge.Session.TargetsDestroyed}/{sandbox.Challenge.Session.TargetCount}");
            Assert.IsFalse(result[0].IsCompleted, $"{attempt}: {result[0]}");
        }

        // ------------------------------------------------------------------ Helpers

        private static IEnumerator Play(SandboxBootstrapper sandbox, Case attempt, ChallengeResult[] result)
        {
            var builder = sandbox.Builder;
            var ids = new List<int>();
            foreach (var charge in attempt.Charges)
            {
                Assert.AreEqual(PlacementResult.Ok, builder.Place(new ObjectId(charge.Id), charge.Cell, GridRotation.Deg0),
                    $"{attempt}: place {charge}");
                ids.Add(builder.Layout.Objects[builder.Layout.Count - 1].InstanceId);
            }

            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(ChallengePhase.Running, sandbox.Challenge.Session.Phase);
            var view = Object.FindAnyObjectByType<SandboxView>();
            var blast = Object.FindAnyObjectByType<BlastController>();
            foreach (var id in ids)
            {
                Assert.IsTrue(view.TryGetCharge(id, out var charge));
                blast.Detonate(charge); // all charges tapped in the same frame
            }

            var session = sandbox.Challenge.Session;
            var deadline = Time.realtimeSinceStartup + AttemptTimeoutSeconds;
            while (session.Phase != ChallengePhase.Completed && session.Phase != ChallengePhase.Failed)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"{attempt}: no result within {AttemptTimeoutSeconds} s.");
                yield return null;
            }
            result[0] = session.Result.Value;
        }

        private IEnumerator EnterLevel(string id)
        {
            yield return SceneManager.LoadSceneAsync("MainMenu", LoadSceneMode.Additive);
            var shell = Object.FindAnyObjectByType<GameBootstrapper>();
            Assert.IsNotNull(shell);
            flow = shell.Flow;
            Assert.IsTrue(shell.ChallengeProgress.IsUnlocked(id), id);
            Assert.IsTrue(flow.TryOpenChallengeSelect());
            Assert.IsTrue(flow.TryEnterChallenge(id), id);
            var deadline = Time.realtimeSinceStartup + 15f;
            while (flow.States.Current != GameState.Challenge)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Level {id} did not load.");
                yield return null;
            }
            yield return null;
            Assert.AreEqual(id, Object.FindAnyObjectByType<SandboxBootstrapper>().Challenge.CurrentSpec.Id);
        }

        private static void CaptureIfRequested(string level)
        {
            var dir = Environment.GetEnvironmentVariable("BLASTLAB_CAPTURE_DIR");
            var camera = Camera.main;
            if (string.IsNullOrEmpty(dir) || camera == null ||
                SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;

            const int width = 1280, height = 720;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var previousTarget = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = previousTarget;
            var previousActive = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, level + ".png"), texture.EncodeToPNG());
            Object.Destroy(texture);
        }
    }
}
