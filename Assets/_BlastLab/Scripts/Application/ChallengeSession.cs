using System;
using System.Collections.Generic;
using BlastLab.Domain;

namespace BlastLab.Application
{
    /// <summary>
    /// One challenge level being played: Planning (placing charges) → Running (launched, charges going off) →
    /// Settling (all charges went off, waiting for rest) → Completed or Failed. One launch is one attempt and uses
    /// every charge placed at that moment. Completed as soon as enough targets break (also while settling, so falling
    /// debris still counts); Failed when the scene settles without enough targets — after the last charge, or after
    /// any charge if the player leaves the others unexploded past the grace time (see <see cref="Tick"/>). Repeated and late events are
    /// ignored; <see cref="Finished"/> is raised once per attempt. Plain C#; <see cref="Tick"/> does not allocate.
    /// </summary>
    public sealed class ChallengeSession
    {
        private readonly ChallengeProgress progress;
        private readonly SettleDetector settle;
        private readonly HashSet<int> detonated = new HashSet<int>();
        private ChallengeResult result;
        private bool hasResult;
        private float sinceLastDetonation;

        public ChallengeSession(ChallengeSpec spec, SettleDetector settleDetector)
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            settle = settleDetector ?? throw new ArgumentNullException(nameof(settleDetector));
            progress = new ChallengeProgress(spec);
        }

        /// <summary>Raised when anything shown in the HUD changes (phase, charges, targets).</summary>
        public event Action Changed;

        /// <summary>Raised once when an attempt ends, after <see cref="Phase"/> became Completed or Failed.</summary>
        public event Action<ChallengeResult> Finished;

        public ChallengeSpec Spec { get; }
        public ChallengePhase Phase { get; private set; } = ChallengePhase.Idle;

        /// <summary>Charges in the layout (while planning) or committed by the launch (during an attempt).</summary>
        public int ChargesPlaced { get; private set; }

        /// <summary>Charges that may still be placed.</summary>
        public int ChargesLeft => Math.Max(0, Spec.MaxCharges - ChargesPlaced);

        /// <summary>Charges spent by the current attempt (0 while planning).</summary>
        public int ChargesUsed => progress.ChargesUsed;

        public int ChargesDetonated => detonated.Count;
        public int TargetsDestroyed => progress.TargetsDestroyed;
        public int RequiredTargets => Spec.RequiredTargets;
        public int TargetCount => Spec.TargetCount;

        /// <summary>True while launched and not finished yet.</summary>
        public bool IsAttemptActive => Phase == ChallengePhase.Running || Phase == ChallengePhase.Settling;

        /// <summary>Result of the last finished attempt; null while planning or playing.</summary>
        public ChallengeResult? Result => hasResult ? result : (ChallengeResult?)null;

        /// <summary>Back to placing charges (level loaded, or build mode entered mid-attempt or after a result).</summary>
        public void BeginPlanning()
        {
            if (Phase == ChallengePhase.Planning) return;
            ResetAttempt();
            Phase = ChallengePhase.Planning;
            Changed?.Invoke();
        }

        /// <summary>Updates the number of placed charges while planning. Ignored in other phases.</summary>
        public void SetPlacedCharges(int count)
        {
            if (Phase != ChallengePhase.Planning) return;
            if (count < 0) count = 0;
            if (count == ChargesPlaced) return;
            ChargesPlaced = count;
            Changed?.Invoke();
        }

        /// <summary>
        /// The launch: <paramref name="committedCharges"/> (every placed charge) are spent and the attempt starts.
        /// Only while planning, with 1..MaxCharges charges; returns false otherwise.
        /// </summary>
        public bool StartRun(int committedCharges)
        {
            if (Phase != ChallengePhase.Planning) return false;
            if (committedCharges < 1 || committedCharges > Spec.MaxCharges) return false;
            Run(committedCharges);
            return true;
        }

        /// <summary>
        /// The launch was restarted from the placed layout: a new attempt with the same charges. Allowed during or
        /// after an attempt; returns false while idle or planning.
        /// </summary>
        public bool RestartRun()
        {
            if (Phase == ChallengePhase.Idle || Phase == ChallengePhase.Planning) return false;
            Run(ChargesPlaced);
            return true;
        }

        /// <summary>Retry button: back to planning with no charges placed (the caller clears them from the layout).</summary>
        public void Retry()
        {
            ResetAttempt();
            ChargesPlaced = 0;
            Phase = ChallengePhase.Planning;
            Changed?.Invoke();
        }

        /// <summary>A charge (layout instance id) went off. Repeats and events outside an attempt are ignored.</summary>
        public void OnChargeDetonated(int instanceId)
        {
            if (!IsAttemptActive || !detonated.Add(instanceId)) return;
            // Every detonation starts the settle check (quiet time and timeout) and the unexploded grace over.
            settle.Reset();
            sinceLastDetonation = 0f;
            if (Phase == ChallengePhase.Running && detonated.Count >= ChargesUsed) Phase = ChallengePhase.Settling;
            Changed?.Invoke();
        }

        /// <summary>An object (layout instance id) broke. Only targets count; repeats and late events are ignored.</summary>
        public void OnTargetBroken(int instanceId)
        {
            if (!IsAttemptActive) return;
            var before = progress.TargetsDestroyed;
            progress.RecordDestroyed(instanceId);
            if (progress.TargetsDestroyed == before) return;

            settle.NotifyActivity();
            if (progress.Evaluate(simulationSettled: false) == ChallengeStatus.Completed) Finish(ChallengeStatus.Completed);
            else Changed?.Invoke();
        }

        /// <summary>
        /// Advances the settle check (scaled time). Settling (every committed charge went off): evaluated once the
        /// scene is at rest with no detonation pending. Running with charges still unexploded, after at least one
        /// detonation: evaluated once the scene is at rest AND no charge went off for
        /// <see cref="SettleDetector.UnexplodedGraceSeconds"/> — the player has time to set off the next charge,
        /// but charges never set off do not keep the attempt open (they were spent at the launch). The evaluation
        /// gives Completed with enough targets, otherwise Failed (one launch = one attempt). Before the first
        /// detonation nothing is checked (no timeout while the player has not started).
        /// </summary>
        public void Tick(float deltaTime, float maxBodySpeed, bool detonationsPending)
        {
            if (Phase == ChallengePhase.Running)
            {
                if (detonated.Count == 0) return;
                if (deltaTime > 0f) sinceLastDetonation += deltaTime;
                var settled = settle.Update(deltaTime, maxBodySpeed, detonationsPending);
                if (!settled || sinceLastDetonation < settle.UnexplodedGraceSeconds) return;
            }
            else if (Phase != ChallengePhase.Settling || !settle.Update(deltaTime, maxBodySpeed, detonationsPending))
            {
                return;
            }
            Finish(progress.Evaluate(simulationSettled: true) == ChallengeStatus.Completed
                ? ChallengeStatus.Completed
                : ChallengeStatus.Failed);
        }

        private void Run(int committedCharges)
        {
            ResetAttempt();
            for (var i = 0; i < committedCharges; i++) progress.TryUseCharge();
            ChargesPlaced = committedCharges;
            Phase = ChallengePhase.Running;
            Changed?.Invoke();
        }

        private void Finish(ChallengeStatus status)
        {
            result = ChallengeResult.For(Spec, status, progress.ChargesUsed);
            hasResult = true;
            Phase = status == ChallengeStatus.Completed ? ChallengePhase.Completed : ChallengePhase.Failed;
            Changed?.Invoke();
            Finished?.Invoke(result);
        }

        private void ResetAttempt()
        {
            progress.Reset();
            detonated.Clear();
            settle.Reset();
            sinceLastDetonation = 0f;
            hasResult = false;
        }
    }
}
