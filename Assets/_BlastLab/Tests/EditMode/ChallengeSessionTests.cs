using System;
using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Domain;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace BlastLab.Tests
{
    public class ChallengeSessionTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");

        // 4 targets (ids 1-4), 75 % needed = 3; max 3 charges; 3★ with 1, 2★ with 2.
        private static ChallengeSpec Spec() => new ChallengeSpec("wall", new[]
        {
            new PlacedObject(1, Cube, new GridVector(0, 0, 0), GridRotation.Deg0, isTarget: true),
            new PlacedObject(2, Cube, new GridVector(2, 0, 0), GridRotation.Deg0, isTarget: true),
            new PlacedObject(3, Cube, new GridVector(4, 0, 0), GridRotation.Deg0, isTarget: true),
            new PlacedObject(4, Cube, new GridVector(6, 0, 0), GridRotation.Deg0, isTarget: true),
            new PlacedObject(5, Cube, new GridVector(8, 0, 0), GridRotation.Deg0),
        }, 3, 0.75f, 2, 1);

        private ChallengeSession session;
        private List<ChallengeResult> finished;
        private int changed;

        [SetUp]
        public void SetUp()
        {
            session = new ChallengeSession(Spec(), new SettleDetector(quietSpeed: 0.5f, quietSeconds: 1f, timeoutSeconds: 10f));
            finished = new List<ChallengeResult>();
            session.Finished += finished.Add;
            session.Changed += () => changed++;
        }

        private void Launch(int charges)
        {
            session.BeginPlanning();
            session.SetPlacedCharges(charges);
            Assert.IsTrue(session.StartRun(charges));
        }

        private void SettleQuietly()
        {
            for (var i = 0; i < 20; i++) session.Tick(0.1f, 0f, false);
        }

        // --- SettleDetector ---

        [Test]
        public void Settle_AfterQuietTime_ResetByMovementAndActivity()
        {
            var settle = new SettleDetector(0.5f, 1f, 10f);
            Assert.IsFalse(settle.Update(0.6f, 0.1f, false));
            Assert.IsFalse(settle.Update(0.6f, 2f, false), "fast body resets the quiet time");
            Assert.IsFalse(settle.Update(0.6f, 0.1f, false));
            settle.NotifyActivity();
            Assert.IsFalse(settle.Update(0.6f, 0.1f, false), "activity resets the quiet time");
            Assert.IsTrue(settle.Update(0.6f, 0.1f, false));
            Assert.IsTrue(settle.Update(0.1f, 5f, true), "stays settled until Reset");

            settle.Reset();
            Assert.IsFalse(settle.IsSettled);
        }

        [Test]
        public void Settle_ZeroDelta_DoesNotAdvance_AndPendingBlocks()
        {
            var settle = new SettleDetector(0.5f, 1f, 2f);
            for (var i = 0; i < 100; i++) Assert.IsFalse(settle.Update(0f, 0f, false), "paused");
            Assert.IsFalse(settle.Update(5f, 0f, true), "never settled while detonations are pending");
            Assert.IsTrue(settle.Update(0.01f, 9f, false), "timeout already passed");
        }

        [Test]
        public void Settle_Timeout_EvenIfSomethingKeepsMoving()
        {
            var settle = new SettleDetector(0.5f, 1f, 3f);
            for (var i = 0; i < 29; i++) Assert.IsFalse(settle.Update(0.1f, 9f, false));
            Assert.IsTrue(settle.Update(0.11f, 9f, false));
        }

        [Test]
        public void Settle_RejectsBadSettings()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SettleDetector(0f, 1f, 2f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SettleDetector(1f, 0f, 2f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SettleDetector(1f, 2f, 1f));
        }

        // --- ChallengeSession ---

        [Test]
        public void Planning_TracksPlacedCharges()
        {
            Assert.AreEqual(ChallengePhase.Idle, session.Phase);
            session.SetPlacedCharges(2);
            Assert.AreEqual(0, session.ChargesPlaced, "ignored before planning");

            session.BeginPlanning();
            session.SetPlacedCharges(2);
            Assert.AreEqual(2, session.ChargesPlaced);
            Assert.AreEqual(1, session.ChargesLeft);
            Assert.AreEqual(0, session.ChargesUsed);
            Assert.AreEqual(3, session.RequiredTargets);
            Assert.AreEqual(4, session.TargetCount);
        }

        [Test]
        public void StartRun_NeedsPlanningAndValidCount()
        {
            Assert.IsFalse(session.StartRun(1), "idle");
            session.BeginPlanning();
            Assert.IsFalse(session.StartRun(0));
            Assert.IsFalse(session.StartRun(4));
            Assert.IsTrue(session.StartRun(2));
            Assert.AreEqual(ChallengePhase.Running, session.Phase);
            Assert.AreEqual(2, session.ChargesUsed);
            Assert.IsFalse(session.StartRun(1), "already running");
        }

        [Test]
        public void FullRun_Completed_EarlyBeforeSettle()
        {
            Launch(1);
            session.OnTargetBroken(1);
            session.OnTargetBroken(2);
            Assert.AreEqual(ChallengePhase.Running, session.Phase);
            session.OnTargetBroken(3);

            Assert.AreEqual(ChallengePhase.Completed, session.Phase, "completed before the charge even counts as detonated");
            Assert.AreEqual(1, finished.Count);
            Assert.AreEqual(3, finished[0].Stars);
            Assert.AreEqual(1, finished[0].ChargesUsed);
            Assert.AreEqual(finished[0], session.Result.Value);
        }

        [Test]
        public void FullRun_Failed_OnlyAfterSettle()
        {
            Launch(2);
            session.OnChargeDetonated(10);
            session.OnTargetBroken(1);
            session.Tick(0.5f, 0f, false);
            Assert.AreEqual(ChallengePhase.Running, session.Phase, "one charge still waiting, not settled yet");

            session.OnChargeDetonated(11);
            Assert.AreEqual(ChallengePhase.Settling, session.Phase);
            session.Tick(0.5f, 0f, false);
            session.Tick(0.4f, 0f, false);
            Assert.AreEqual(ChallengePhase.Settling, session.Phase);
            Assert.IsNull(session.Result);

            session.Tick(0.2f, 0f, false);
            Assert.AreEqual(ChallengePhase.Failed, session.Phase);
            Assert.AreEqual(1, finished.Count);
            Assert.AreEqual(ChallengeStatus.Failed, finished[0].Status);
            Assert.AreEqual(0, finished[0].Stars);
        }

        [Test]
        public void Failed_EvenWithChargesLeft_OneLaunchIsOneAttempt()
        {
            Launch(1); // 2 of 3 charges never placed
            session.OnChargeDetonated(10);
            SettleQuietly();
            Assert.AreEqual(ChallengePhase.Failed, session.Phase);
        }

        [Test]
        public void FallingDebris_CanStillComplete_WhileSettling()
        {
            Launch(3);
            session.OnChargeDetonated(10);
            session.OnChargeDetonated(11);
            session.OnChargeDetonated(12);
            session.OnTargetBroken(1);
            session.OnTargetBroken(2);
            session.Tick(0.9f, 0f, false);
            session.OnTargetBroken(4); // knocked down late by debris
            Assert.AreEqual(ChallengePhase.Completed, session.Phase);
            Assert.AreEqual(1, finished[0].Stars, "3 charges > 2-star threshold");
        }

        [Test]
        public void TargetBreaking_ResetsSettleQuietTime()
        {
            Launch(1);
            session.OnChargeDetonated(10);
            session.Tick(0.9f, 0f, false);
            session.OnTargetBroken(1);
            session.Tick(0.9f, 0f, false);
            Assert.AreEqual(ChallengePhase.Settling, session.Phase);
            session.Tick(0.2f, 0f, false);
            Assert.AreEqual(ChallengePhase.Failed, session.Phase);
        }

        [Test]
        public void RepeatedAndLateEvents_AreIgnored()
        {
            Launch(2);
            session.OnChargeDetonated(10);
            session.OnChargeDetonated(10);
            Assert.AreEqual(ChallengePhase.Running, session.Phase, "a repeated detonation does not count twice");
            Assert.AreEqual(1, session.ChargesDetonated);

            session.OnTargetBroken(1);
            session.OnTargetBroken(1);
            session.OnTargetBroken(5); // not a target
            Assert.AreEqual(1, session.TargetsDestroyed);

            session.OnTargetBroken(2);
            session.OnTargetBroken(3);
            session.OnTargetBroken(4); // after completion
            session.OnChargeDetonated(11);
            SettleQuietly();
            Assert.AreEqual(1, finished.Count, "finished once");
            Assert.AreEqual(ChallengePhase.Completed, session.Phase);
            Assert.AreEqual(3, session.TargetsDestroyed);
        }

        [Test]
        public void EventsOutsideAnAttempt_AreIgnored()
        {
            session.BeginPlanning();
            session.OnTargetBroken(1);
            session.OnChargeDetonated(10);
            session.Tick(5f, 0f, false);
            Assert.AreEqual(0, session.TargetsDestroyed);
            Assert.AreEqual(0, session.ChargesDetonated);
            Assert.AreEqual(ChallengePhase.Planning, session.Phase);
        }

        [Test]
        public void Retry_ResetsEverything()
        {
            Launch(2);
            session.OnTargetBroken(1);
            session.OnChargeDetonated(10);
            session.OnChargeDetonated(11);
            SettleQuietly();
            Assert.AreEqual(ChallengePhase.Failed, session.Phase);

            session.Retry();
            Assert.AreEqual(ChallengePhase.Planning, session.Phase);
            Assert.AreEqual(0, session.ChargesPlaced);
            Assert.AreEqual(0, session.ChargesUsed);
            Assert.AreEqual(0, session.TargetsDestroyed);
            Assert.AreEqual(0, session.ChargesDetonated);
            Assert.IsNull(session.Result);

            Assert.IsTrue(session.StartRun(1));
            session.OnTargetBroken(1);
            session.OnTargetBroken(2);
            session.OnTargetBroken(3);
            Assert.AreEqual(2, finished.Count, "a new attempt finishes again");
            Assert.AreEqual(3, finished[1].Stars);
        }

        [Test]
        public void RestartRun_NewAttemptWithSameCharges()
        {
            Assert.IsFalse(session.RestartRun(), "idle");
            Launch(2);
            session.OnTargetBroken(1);
            session.OnChargeDetonated(10);

            Assert.IsTrue(session.RestartRun());
            Assert.AreEqual(ChallengePhase.Running, session.Phase);
            Assert.AreEqual(2, session.ChargesUsed);
            Assert.AreEqual(0, session.TargetsDestroyed);
            Assert.AreEqual(0, session.ChargesDetonated);
        }

        [Test]
        public void BeginPlanning_MidAttempt_AbandonsIt()
        {
            Launch(2);
            session.OnTargetBroken(1);
            session.BeginPlanning();
            Assert.AreEqual(ChallengePhase.Planning, session.Phase);
            Assert.AreEqual(0, session.TargetsDestroyed);
            Assert.AreEqual(0, session.ChargesUsed);
            Assert.AreEqual(2, session.ChargesPlaced, "the charges are still on the layout");
            CollectionAssert.IsEmpty(finished);
        }

        [Test]
        public void Changed_RaisedOnHudChanges_NotOnQuietTicks()
        {
            Launch(1);
            session.OnChargeDetonated(10);
            var before = changed;
            session.Tick(0.1f, 0f, false);
            session.Tick(0.1f, 0f, false);
            Assert.AreEqual(before, changed);
            session.OnTargetBroken(1);
            Assert.AreEqual(before + 1, changed);
        }

        // --- Charges left unexploded (decision: they were spent at the launch) ---

        [Test]
        public void BeforeFirstDetonation_NoSettleCheckAndNoTimeout()
        {
            Launch(2);
            for (var i = 0; i < 1000; i++) session.Tick(0.1f, 0f, false); // 100 s of quiet
            Assert.AreEqual(ChallengePhase.Running, session.Phase);
            Assert.IsEmpty(finished);
        }

        [Test]
        public void UnexplodedCharges_AfterFirstDetonation_SettledScene_Fails()
        {
            Launch(3);
            session.OnChargeDetonated(10);
            session.OnTargetBroken(1);
            session.Tick(0.5f, 0f, false);
            Assert.AreEqual(ChallengePhase.Running, session.Phase, "quiet time not reached yet");

            session.Tick(0.6f, 0f, false);
            Assert.AreEqual(ChallengePhase.Failed, session.Phase);
            Assert.AreEqual(1, finished.Count);
            Assert.AreEqual(ChallengeStatus.Failed, finished[0].Status);
            Assert.AreEqual(3, finished[0].ChargesUsed, "unexploded charges count as used");
        }

        [Test]
        public void UnexplodedCharges_NotEvaluatedWhileDetonationsPendingOrMoving()
        {
            Launch(2);
            session.OnChargeDetonated(10);
            for (var i = 0; i < 50; i++) session.Tick(0.1f, 0f, true);
            Assert.AreEqual(ChallengePhase.Running, session.Phase, "a chain detonation is still queued");
            for (var i = 0; i < 5; i++) session.Tick(0.1f, 3f, false);
            Assert.AreEqual(ChallengePhase.Running, session.Phase, "bodies still moving");
            SettleQuietly();
            Assert.AreEqual(ChallengePhase.Failed, session.Phase);
        }

        [Test]
        public void UnexplodedCharges_CompletedWhenTargetsAlreadyDown()
        {
            // 3 of 4 targets needed; the remaining charge is never set off, the targets break and the level completes.
            Launch(2);
            session.OnChargeDetonated(10);
            session.OnTargetBroken(1);
            session.OnTargetBroken(2);
            session.OnTargetBroken(3);
            Assert.AreEqual(ChallengePhase.Completed, session.Phase);
            Assert.AreEqual(2, finished[0].Stars, "2 charges committed → 2 stars");
            SettleQuietly();
            Assert.AreEqual(1, finished.Count, "finished once");
        }

        // --- Grace for the next charge (unexplodedGraceSeconds) ---

        private ChallengeSession GraceSession(List<ChallengeResult> results)
        {
            var graced = new ChallengeSession(Spec(), new SettleDetector(0.5f, 1f, 10f, unexplodedGraceSeconds: 6f));
            graced.Finished += results.Add;
            graced.BeginPlanning();
            graced.SetPlacedCharges(2);
            Assert.IsTrue(graced.StartRun(2));
            return graced;
        }

        [Test]
        public void Grace_UnexplodedCharges_EndOnlyAfterGrace()
        {
            var results = new List<ChallengeResult>();
            var graced = GraceSession(results);
            graced.OnChargeDetonated(10);
            for (var i = 0; i < 59; i++) graced.Tick(0.1f, 0f, false); // 5.9 s: settled, but grace not over
            Assert.AreEqual(ChallengePhase.Running, graced.Phase, "the player still has time for the next charge");
            graced.Tick(0.11f, 0f, false);
            Assert.AreEqual(ChallengePhase.Failed, graced.Phase);
            Assert.AreEqual(1, results.Count);
        }

        [Test]
        public void Grace_SecondDetonationWithinGrace_KeepsAttemptAlive()
        {
            var results = new List<ChallengeResult>();
            var graced = GraceSession(results);
            graced.OnChargeDetonated(10);
            for (var i = 0; i < 50; i++) graced.Tick(0.1f, 0f, false); // 5 s
            graced.OnChargeDetonated(11); // the last committed charge: normal settle rule from now on
            Assert.AreEqual(ChallengePhase.Settling, graced.Phase);
            for (var i = 0; i < 9; i++) graced.Tick(0.1f, 0f, false);
            Assert.AreEqual(ChallengePhase.Settling, graced.Phase, "quiet time starts over at the detonation");
            graced.Tick(0.2f, 0f, false);
            Assert.AreEqual(ChallengePhase.Failed, graced.Phase, "no grace once every charge went off");
        }

        [Test]
        public void Grace_StartsOverAtEachDetonation_WithChargesStillLeft()
        {
            var results = new List<ChallengeResult>();
            var graced = new ChallengeSession(Spec(), new SettleDetector(0.5f, 1f, 10f, unexplodedGraceSeconds: 6f));
            graced.Finished += results.Add;
            graced.BeginPlanning();
            graced.SetPlacedCharges(3);
            Assert.IsTrue(graced.StartRun(3));

            graced.OnChargeDetonated(10);
            for (var i = 0; i < 50; i++) graced.Tick(0.1f, 0f, false); // 5 s
            graced.OnChargeDetonated(11); // one charge still left
            for (var i = 0; i < 50; i++) graced.Tick(0.1f, 0f, false); // 5 s after the second: 10 s after the first
            Assert.AreEqual(ChallengePhase.Running, graced.Phase, "grace counts from the last detonation");
            for (var i = 0; i < 11; i++) graced.Tick(0.1f, 0f, false);
            Assert.AreEqual(ChallengePhase.Failed, graced.Phase);
        }

        [Test]
        public void Grace_NoTimeoutBeforeFirstDetonation()
        {
            var results = new List<ChallengeResult>();
            var graced = GraceSession(results);
            for (var i = 0; i < 1000; i++) graced.Tick(0.1f, 0f, false);
            Assert.AreEqual(ChallengePhase.Running, graced.Phase);
            CollectionAssert.IsEmpty(results);
        }

        [Test]
        public void Grace_StillNeedsASettledScene()
        {
            var results = new List<ChallengeResult>();
            var graced = GraceSession(results);
            graced.OnChargeDetonated(10);
            for (var i = 0; i < 80; i++) graced.Tick(0.1f, 3f, false); // 8 s of movement: grace over, not settled
            Assert.AreEqual(ChallengePhase.Running, graced.Phase);
            for (var i = 0; i < 11; i++) graced.Tick(0.1f, 0f, false);
            Assert.AreEqual(ChallengePhase.Failed, graced.Phase);
        }

        [Test]
        public void Settle_RejectsNegativeGrace() =>
            Assert.Throws<ArgumentOutOfRangeException>(() => new SettleDetector(1f, 1f, 2f, -1f));

        [Test]
        public void Tick_DoesNotAllocate()
        {
            Launch(1);
            session.OnChargeDetonated(10);
            session.Tick(0.01f, 1f, false); // warm-up
            Assert.That(() =>
            {
                for (var i = 0; i < 5; i++) session.Tick(0.01f, 1f, false);
            }, Is.Not.AllocatingGCMemory());
        }
    }
}
