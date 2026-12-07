using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Domain;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class ChallengeRunnerTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");
        private static readonly ObjectId Orb = new ObjectId("charge_orb");

        private sealed class FakeRepository : IChallengeProgressRepository
        {
            public ChallengeProgressData Stored = new ChallengeProgressData();
            public int Saves;
            public bool Fail;

            public ChallengeProgressData Load() => Stored;

            public bool TrySave(ChallengeProgressData data, out string error)
            {
                Saves++;
                error = Fail ? "disk full" : null;
                return !Fail;
            }
        }

        private SandboxBuilder builder;
        private ChallengeCatalog catalog;
        private FakeRepository repository;
        private ChallengeProgressService progress;
        private ChallengeRunner runner;
        private List<string> finished;

        private static ChallengeSpec Level(string id, int x) => new ChallengeSpec(id, new[]
        {
            new PlacedObject(1, Cube, new GridVector(x, 0, 0), GridRotation.Deg0, isTarget: true),
            new PlacedObject(2, Cube, new GridVector(x, 2, 0), GridRotation.Deg0, isTarget: true),
            new PlacedObject(3, Cube, new GridVector(x + 2, 0, 0), GridRotation.Deg0),
        }, 3, 1f, 2, 1, new[] { Orb });

        [SetUp]
        public void SetUp()
        {
            var objects = new ObjectCatalog(new[]
            {
                new ObjectSpec(Cube, ObjectCategory.Block, DurabilityTier.Light, new GridVector(2, 2, 2)),
                new ObjectSpec(Orb, ObjectCategory.Charge, DurabilityTier.Light, new GridVector(1, 1, 1)),
            });
            var rules = new PlacementRules(objects, new GridBounds(-10, 10, -10, 10, 10), new PlacementLimits(50, 5));
            builder = new SandboxBuilder(rules, new SandboxLayout());

            catalog = new ChallengeCatalog(new[] { Level("one", 0), Level("two", -4), Level("bad", 9) });
            repository = new FakeRepository();
            progress = new ChallengeProgressService(repository, catalog);
            runner = new ChallengeRunner(builder, catalog, progress, () => new SettleDetector(0.5f, 1f, 5f));
            finished = new List<string>();
            runner.Finished += (result, improved) => finished.Add($"{result.Status} {result.Stars} {improved}");
        }

        [TearDown]
        public void TearDown() => runner.Dispose();

        private void Load(string id)
        {
            Assert.IsTrue(runner.TryLoad(id, out var error), error);
        }

        private int PlaceOrb(int x)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(Orb, new GridVector(x, 0, 5), GridRotation.Deg0));
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        private void WinWith(int charges)
        {
            for (var i = 0; i < charges; i++) PlaceOrb(i * 2);
            builder.SetMode(SandboxMode.Launch);
            runner.NotifyBlockBroken(1);
            runner.NotifyBlockBroken(2);
        }

        [Test]
        public void TryLoad_BuildsStartStructure_WithRestrictions_AndPlans()
        {
            var loaded = 0;
            runner.LevelLoaded += _ => loaded++;
            Load("one");

            Assert.AreEqual(3, builder.Layout.Count);
            Assert.IsTrue(builder.Restrictions.IsActive);
            Assert.IsTrue(builder.IsLocked(1));
            Assert.AreEqual(ChallengePhase.Planning, runner.Session.Phase);
            Assert.AreEqual(0, runner.CurrentIndex);
            Assert.AreEqual("one", runner.CurrentSpec.Id);
            Assert.AreEqual(1, loaded);
        }

        [Test]
        public void TryLoad_RefusesUnknownAndLocked()
        {
            Assert.IsFalse(runner.TryLoad("nope", out var error));
            StringAssert.Contains("Unknown", error);
            Assert.IsFalse(runner.TryLoad("two", out error));
            StringAssert.Contains("locked", error);
            Assert.IsNull(runner.Session);
        }

        [Test]
        public void TryLoad_StructureThatDoesNotFit_IsAnError()
        {
            repository.Stored.Set("two", new ChallengeRecord(1, 3)); // unlock "bad"
            progress = new ChallengeProgressService(repository, catalog);
            runner.Dispose();
            runner = new ChallengeRunner(builder, catalog, progress, () => new SettleDetector(0.5f, 1f, 5f));

            Assert.IsFalse(runner.TryLoad("bad", out var error));
            StringAssert.Contains("do not fit", error);
            Assert.IsNull(runner.Session);
            Assert.IsFalse(builder.Restrictions.IsActive);
        }

        [Test]
        public void PlacingCharges_UpdatesSession()
        {
            Load("one");
            var id = PlaceOrb(0);
            PlaceOrb(2);
            Assert.AreEqual(2, runner.Session.ChargesPlaced);
            Assert.AreEqual(1, runner.Session.ChargesLeft);
            builder.Delete(id);
            Assert.AreEqual(1, runner.Session.ChargesPlaced);
        }

        [Test]
        public void Launch_CommitsAllPlacedCharges()
        {
            Load("one");
            PlaceOrb(0);
            PlaceOrb(2);
            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(ChallengePhase.Running, runner.Session.Phase);
            Assert.AreEqual(2, runner.Session.ChargesUsed);
        }

        [Test]
        public void Launch_WithoutCharges_IsIgnored()
        {
            Load("one");
            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(SandboxMode.Build, builder.Mode);
            Assert.AreEqual(ChallengePhase.Planning, runner.Session.Phase);
        }

        [Test]
        public void Win_SubmitsResult_SavesOnce_AndUnlocksNext()
        {
            Load("one");
            Assert.IsFalse(runner.HasNext);
            WinWith(1);

            CollectionAssert.AreEqual(new[] { "Completed 3 True" }, finished);
            Assert.AreEqual(1, repository.Saves);
            Assert.AreEqual(3, progress.BestStars("one"));
            Assert.IsTrue(progress.IsUnlocked("two"));
            Assert.IsTrue(runner.HasNext);
        }

        [Test]
        public void WorseResult_IsNotSaved()
        {
            Load("one");
            WinWith(1);
            runner.Retry();
            WinWith(3);

            CollectionAssert.AreEqual(new[] { "Completed 3 True", "Completed 1 False" }, finished);
            Assert.AreEqual(1, repository.Saves, "save only on improvement");
            Assert.AreEqual(3, progress.BestStars("one"));
        }

        [Test]
        public void Failed_IsNotSaved()
        {
            Load("one");
            PlaceOrb(0);
            builder.SetMode(SandboxMode.Launch);
            runner.NotifyChargeDetonated(4);
            for (var i = 0; i < 20; i++) runner.Tick(0.1f, 0f, false);

            CollectionAssert.AreEqual(new[] { "Failed 0 False" }, finished);
            Assert.AreEqual(0, repository.Saves);
            Assert.IsFalse(runner.HasNext);
        }

        [Test]
        public void SaveError_IsReported_ButProgressKept()
        {
            repository.Fail = true;
            Load("one");
            WinWith(2);
            Assert.AreEqual("disk full", runner.LastSaveError);
            Assert.AreEqual(2, progress.BestStars("one"));
        }

        [Test]
        public void Retry_RemovesChargesOnly_AndPlansAgain()
        {
            Load("one");
            WinWith(2);
            Assert.AreEqual(SandboxMode.Launch, builder.Mode);

            Assert.IsTrue(runner.Retry());
            Assert.AreEqual(SandboxMode.Build, builder.Mode);
            Assert.AreEqual(3, builder.Layout.Count, "start structure stays");
            Assert.AreEqual(0, builder.CountCharges());
            Assert.AreEqual(ChallengePhase.Planning, runner.Session.Phase);
            Assert.AreEqual(0, runner.Session.ChargesPlaced);
            Assert.IsNull(runner.Session.Result);
        }

        [Test]
        public void BuildMode_MidAttempt_BackToPlanning_ChargesKept()
        {
            Load("one");
            PlaceOrb(0);
            builder.SetMode(SandboxMode.Launch);
            runner.NotifyBlockBroken(1);
            builder.SetMode(SandboxMode.Build);

            Assert.AreEqual(ChallengePhase.Planning, runner.Session.Phase);
            Assert.AreEqual(1, runner.Session.ChargesPlaced);
            Assert.AreEqual(0, runner.Session.TargetsDestroyed);
            CollectionAssert.IsEmpty(finished);
        }

        [Test]
        public void RestartLaunch_IsRefusedInAChallenge()
        {
            Load("one");
            PlaceOrb(0);
            builder.SetMode(SandboxMode.Launch);
            runner.NotifyBlockBroken(1);
            var restarted = 0;
            builder.LaunchRestarted += () => restarted++;

            Assert.IsFalse(builder.RestartLaunch(), "one launch is one attempt; Retry starts over");
            Assert.AreEqual(0, restarted);
            Assert.AreEqual(SandboxMode.Launch, builder.Mode);
            Assert.AreEqual(ChallengePhase.Running, runner.Session.Phase);
            Assert.AreEqual(1, runner.Session.TargetsDestroyed, "the attempt goes on unchanged");
        }

        [Test]
        public void TryLoadNext_StructureThatDoesNotFit_LeavesCurrentLevelIntact()
        {
            repository.Stored.Set("one", new ChallengeRecord(3, 1));
            repository.Stored.Set("two", new ChallengeRecord(1, 3)); // "bad" (does not fit the build area) unlocked
            progress = new ChallengeProgressService(repository, catalog);
            runner.Dispose();
            runner = new ChallengeRunner(builder, catalog, progress, () => new SettleDetector(0.5f, 1f, 5f));

            Load("two");
            var session = runner.Session;
            var chargeId = PlaceOrb(0);
            builder.SetMode(SandboxMode.Launch);
            var removed = 0;
            var added = 0;
            builder.ObjectRemoved += _ => removed++;
            builder.ObjectAdded += _ => added++;

            Assert.IsFalse(runner.TryLoadNext(out var error));
            StringAssert.Contains("do not fit", error);
            Assert.AreSame(session, runner.Session, "the level being played stays");
            Assert.AreEqual(1, runner.CurrentIndex);
            Assert.IsTrue(builder.Restrictions.IsActive);
            Assert.AreEqual(SandboxMode.Launch, builder.Mode, "nothing changed, not even the mode");
            Assert.AreEqual(4, builder.Layout.Count);
            Assert.IsTrue(builder.Layout.TryGet(chargeId, out _));
            Assert.AreEqual(0, removed + added, "the layout was not touched");
            Assert.AreEqual(ChallengePhase.Running, runner.Session.Phase);
        }

        [Test]
        public void CountRejected_IsADryRun()
        {
            Load("one");
            var events = 0;
            builder.ObjectAdded += _ => events++;
            builder.ObjectRemoved += _ => events++;
            Assert.AreEqual(0, builder.CountRejected(catalog[1].StartObjects));
            Assert.Greater(builder.CountRejected(catalog[2].StartObjects), 0, "\"bad\" sticks out of the build area");
            Assert.AreEqual(0, events);
            Assert.AreEqual(3, builder.Layout.Count);
            Assert.IsTrue(builder.Restrictions.IsActive);
        }

        [Test]
        public void TryLoadNext_LoadsFollowingLevel()
        {
            Load("one");
            Assert.IsFalse(runner.TryLoadNext(out _));
            WinWith(1);

            Assert.IsTrue(runner.TryLoadNext(out var error), error);
            Assert.AreEqual(1, runner.CurrentIndex);
            Assert.AreEqual(SandboxMode.Build, builder.Mode);
            Assert.AreEqual(3, builder.Layout.Count, "the previous level and its charges are gone");
            Assert.AreEqual(0, builder.CountCharges());
            Assert.AreEqual(ChallengePhase.Planning, runner.Session.Phase);
        }

        [Test]
        public void OldSession_EventsDoNotLeakIntoNewLevel()
        {
            Load("one");
            var old = runner.Session;
            Load("one");
            Assert.AreNotSame(old, runner.Session);
            PlaceOrb(0);
            Assert.AreEqual(0, old.ChargesPlaced, "the old session no longer listens");
        }

        [Test]
        public void Dispose_StopsListening()
        {
            Load("one");
            var session = runner.Session;
            runner.Dispose();
            PlaceOrb(0);
            Assert.AreEqual(0, session.ChargesPlaced);
        }

        [Test]
        public void ProgressService_Changed_OnlyOnImprovement()
        {
            var changes = 0;
            progress.Changed += () => changes++;
            var won = new ChallengeResult(ChallengeStatus.Completed, 2, 2);
            Assert.IsTrue(progress.Submit("one", won, out var error));
            Assert.IsNull(error);
            Assert.IsFalse(progress.Submit("one", won, out _));
            Assert.IsFalse(progress.Submit("one", new ChallengeResult(ChallengeStatus.Failed, 1, 0), out _));
            Assert.AreEqual(1, changes);
            Assert.IsTrue(progress.TryGet("one", out var record));
            Assert.AreEqual(2, record.FewestCharges);
        }
    }
}
