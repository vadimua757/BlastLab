using System;
using BlastLab.Domain;

namespace BlastLab.Application
{
    /// <summary>
    /// Plays challenge levels in the sandbox: loads a level's start structure into <see cref="SandboxBuilder"/> with
    /// the challenge restrictions, keeps a <see cref="ChallengeSession"/> in step with the builder (charges placed,
    /// launch, restart, back to build) and submits finished attempts to <see cref="ChallengeProgressService"/>.
    /// The scene reports detonations and broken blocks and ticks it; plain C#, <see cref="Tick"/> does not allocate.
    /// </summary>
    public sealed class ChallengeRunner : IDisposable
    {
        private readonly SandboxBuilder builder;
        private readonly ChallengeCatalog catalog;
        private readonly ChallengeProgressService progress;
        private readonly Func<SettleDetector> settleFactory;
        private bool disposed;

        public ChallengeRunner(SandboxBuilder builder, ChallengeCatalog catalog, ChallengeProgressService progress,
            Func<SettleDetector> settleFactory)
        {
            this.builder = builder ?? throw new ArgumentNullException(nameof(builder));
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.progress = progress ?? throw new ArgumentNullException(nameof(progress));
            this.settleFactory = settleFactory ?? throw new ArgumentNullException(nameof(settleFactory));

            builder.ModeChanged += OnModeChanged;
            builder.LaunchRestarted += OnLaunchRestarted;
            builder.ObjectAdded += OnObjectAdded;
            builder.ObjectRemoved += OnObjectRemoved;
        }

        /// <summary>Raised after a level was loaded and its session is in planning.</summary>
        public event Action<ChallengeSpec> LevelLoaded;

        /// <summary>Raised when an attempt ends, after the result was submitted: (result, record improved).</summary>
        public event Action<ChallengeResult, bool> Finished;

        /// <summary>The level being played, or null before the first <see cref="TryLoad"/>.</summary>
        public ChallengeSession Session { get; private set; }

        /// <summary>Catalog index of the level being played, or -1.</summary>
        public int CurrentIndex { get; private set; } = -1;

        public ChallengeSpec CurrentSpec => Session?.Spec;

        /// <summary>Save error of the last submitted result, or null.</summary>
        public string LastSaveError { get; private set; }

        /// <summary>True if there is a level after the current one and it is unlocked.</summary>
        public bool HasNext => CurrentIndex >= 0 && progress.IsUnlocked(CurrentIndex + 1);

        /// <summary>
        /// Loads the level: back to build mode, the start structure replaces the layout, the challenge restrictions
        /// apply and a new session starts planning. Fails for unknown or locked levels and for a structure that does
        /// not fit the current catalog/rules; every check runs before anything changes, so on failure the level
        /// being played (session, restrictions, layout, mode) is left exactly as it was.
        /// </summary>
        public bool TryLoad(string challengeId, out string error)
        {
            if (disposed) throw new ObjectDisposedException(nameof(ChallengeRunner));
            var index = catalog.IndexOf(challengeId);
            if (index < 0)
            {
                error = $"Unknown challenge '{challengeId}'.";
                return false;
            }
            if (!progress.IsUnlocked(index))
            {
                error = $"Challenge '{challengeId}' is locked.";
                return false;
            }

            var spec = catalog[index];
            var rejected = builder.CountRejected(spec.StartObjects);
            if (rejected > 0)
            {
                error = $"Challenge '{challengeId}': {rejected} start object(s) do not fit the current catalog or rules.";
                return false;
            }

            DetachSession();
            CurrentIndex = -1;
            builder.SetMode(SandboxMode.Build);
            var skipped = builder.ReplaceLayout(spec.StartObjects);
            if (skipped > 0) // not expected after the dry run; no session, so the caller must leave the level
            {
                error = $"Challenge '{challengeId}': {skipped} start object(s) were left out.";
                return false;
            }
            builder.SetRestrictions(BuildRestrictions.ForChallenge(spec));

            var session = new ChallengeSession(spec, settleFactory() ?? throw new InvalidOperationException("Settle factory returned null."));
            session.Finished += OnSessionFinished;
            Session = session;
            CurrentIndex = index;
            LastSaveError = null;
            session.BeginPlanning();
            session.SetPlacedCharges(builder.CountCharges());

            error = null;
            LevelLoaded?.Invoke(spec);
            return true;
        }

        /// <summary>Loads the next level if <see cref="HasNext"/>.</summary>
        public bool TryLoadNext(out string error)
        {
            if (!HasNext)
            {
                error = "There is no unlocked next challenge.";
                return false;
            }
            return TryLoad(catalog[CurrentIndex + 1].Id, out error);
        }

        /// <summary>Retry: back to build mode with the start structure only (placed charges are removed).</summary>
        public bool Retry()
        {
            if (Session == null) return false;
            builder.SetMode(SandboxMode.Build);
            builder.ClearUnlocked();
            Session.Retry();
            return true;
        }

        public void NotifyChargeDetonated(int instanceId) => Session?.OnChargeDetonated(instanceId);

        public void NotifyBlockBroken(int instanceId) => Session?.OnTargetBroken(instanceId);

        /// <summary>Scaled frame time, fastest body speed and whether detonations are still queued.</summary>
        public void Tick(float deltaTime, float maxBodySpeed, bool detonationsPending) =>
            Session?.Tick(deltaTime, maxBodySpeed, detonationsPending);

        /// <summary>Stops listening to the builder.</summary>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            builder.ModeChanged -= OnModeChanged;
            builder.LaunchRestarted -= OnLaunchRestarted;
            builder.ObjectAdded -= OnObjectAdded;
            builder.ObjectRemoved -= OnObjectRemoved;
            DetachSession();
        }

        private void DetachSession()
        {
            if (Session != null) Session.Finished -= OnSessionFinished;
            Session = null;
        }

        private void OnModeChanged(SandboxMode mode)
        {
            if (Session == null) return;
            if (mode == SandboxMode.Launch)
            {
                Session.StartRun(builder.CountCharges());
            }
            else
            {
                Session.BeginPlanning(); // build mode mid-attempt or after a result: the attempt is over
                Session.SetPlacedCharges(builder.CountCharges());
            }
        }

        // The builder refuses RestartLaunch under challenge restrictions; ignore it defensively should one get through.
        private void OnLaunchRestarted()
        {
            if (Session == null || builder.Restrictions.IsActive) return;
            Session.RestartRun();
        }

        private void OnObjectAdded(PlacedObject placed) => UpdatePlacedCharges();

        private void OnObjectRemoved(int instanceId) => UpdatePlacedCharges();

        private void UpdatePlacedCharges()
        {
            if (Session != null && Session.Phase == ChallengePhase.Planning) Session.SetPlacedCharges(builder.CountCharges());
        }

        private void OnSessionFinished(ChallengeResult result)
        {
            var improved = progress.Submit(Session.Spec.Id, result, out var saveError);
            LastSaveError = saveError;
            Finished?.Invoke(result, improved);
        }
    }
}
