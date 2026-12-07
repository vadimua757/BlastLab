using System;
using System.IO;
using BlastLab.Domain;
using BlastLab.Infrastructure;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class ChallengeProgressRepositoryTests
    {
        private string folder;
        private string file;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "BlastLabChallengeTests_" + Guid.NewGuid().ToString("N"));
            file = Path.Combine(folder, "challenges.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private static ChallengeProgressData Data(params (string id, int stars, int charges)[] records)
        {
            var data = new ChallengeProgressData();
            foreach (var r in records) data.Set(r.id, new ChallengeRecord(r.stars, r.charges));
            return data;
        }

        private void Write(string json)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(file, json);
        }

        [Test]
        public void MissingFile_GivesEmptyProgress()
        {
            var repository = new JsonChallengeProgressRepository(file);
            Assert.AreEqual(0, repository.Load().Count);
            Assert.IsFalse(repository.IsReadOnly);
        }

        [Test]
        public void SaveThenLoad_RoundTrips()
        {
            var repository = new JsonChallengeProgressRepository(file);
            Assert.IsTrue(repository.TrySave(Data(("b", 2, 3), ("a", 3, 1)), out var error), error);
            Assert.IsFalse(File.Exists(file + ".tmp"));

            var loaded = new JsonChallengeProgressRepository(file).Load();
            Assert.AreEqual(2, loaded.Count);
            Assert.IsTrue(loaded.TryGet("a", out var a));
            Assert.AreEqual(3, a.BestStars);
            Assert.AreEqual(1, a.FewestCharges);
            Assert.AreEqual(2, loaded.BestStars("b"));
            StringAssert.Contains("\"formatVersion\": 1", File.ReadAllText(file));
        }

        [Test]
        public void BestResult_IsSaved_NotLast()
        {
            var repository = new JsonChallengeProgressRepository(file);
            var data = repository.Load();
            data.Submit("a", new ChallengeResult(ChallengeStatus.Completed, 1, 3));
            repository.TrySave(data, out _);
            if (data.Submit("a", new ChallengeResult(ChallengeStatus.Completed, 3, 1))) repository.TrySave(data, out _);

            Assert.AreEqual(3, new JsonChallengeProgressRepository(file).Load().BestStars("a"));
        }

        [Test]
        public void DamagedFile_FallsBackToBackup()
        {
            var repository = new JsonChallengeProgressRepository(file);
            repository.TrySave(Data(("a", 1, 3)), out _);
            repository.TrySave(Data(("a", 2, 2)), out _);
            File.WriteAllText(file, "{ not json");

            Assert.AreEqual(1, new JsonChallengeProgressRepository(file).Load().BestStars("a"), "the previous save comes back");
        }

        [Test]
        public void SaveAfterRecoveringFromBackup_KeepsTheGoodBackup()
        {
            var repository = new JsonChallengeProgressRepository(file);
            repository.TrySave(Data(("a", 1, 3)), out _);
            repository.TrySave(Data(("a", 2, 2)), out _); // backup now holds the 1-star save
            File.WriteAllText(file, "{ not json");

            var recovered = new JsonChallengeProgressRepository(file);
            var data = recovered.Load();
            Assert.AreEqual(1, data.BestStars("a"), "recovered from the backup");
            data.Set("b", new ChallengeRecord(3, 1));
            Assert.IsTrue(recovered.TrySave(data, out var error), error);

            StringAssert.DoesNotContain("not json", File.ReadAllText(file + ".bak"), "the damaged file did not become the backup");
            File.WriteAllText(file, "{ broken again");
            Assert.AreEqual(1, new JsonChallengeProgressRepository(file).Load().BestStars("a"), "the good backup is still there");
        }

        [TestCase("garbage")]
        [TestCase("{}")]
        [TestCase("")]
        [TestCase("{\"formatVersion\": 0, \"levels\": []}")]
        public void DamagedFileWithoutBackup_GivesEmpty_AndCanBeOverwritten(string json)
        {
            Write(json);
            var repository = new JsonChallengeProgressRepository(file);
            Assert.AreEqual(0, repository.Load().Count);
            Assert.IsFalse(repository.IsReadOnly);
            Assert.IsTrue(repository.TrySave(Data(("a", 1, 1)), out var error), error);
        }

        [Test]
        public void BadValues_AreClampedOrDropped_UnknownIdsKept()
        {
            Write("{\"formatVersion\": 1, \"levels\": [" +
                  "{\"id\": \"a\", \"bestStars\": 9, \"fewestCharges\": -2}," +
                  "{\"id\": \"\", \"bestStars\": 2, \"fewestCharges\": 1}," +
                  "{\"id\": \"zero\", \"bestStars\": 0, \"fewestCharges\": 1}," +
                  "{\"id\": \"old_level\", \"bestStars\": 2, \"fewestCharges\": 2}," +
                  "{\"id\": \"old_level\", \"bestStars\": 1, \"fewestCharges\": 1}]}");

            var data = new JsonChallengeProgressRepository(file).Load();
            Assert.AreEqual(2, data.Count);
            data.TryGet("a", out var a);
            Assert.AreEqual(3, a.BestStars);
            Assert.AreEqual(0, a.FewestCharges);
            data.TryGet("old_level", out var old);
            Assert.AreEqual(2, old.BestStars, "a repeated id keeps the best of both");
            Assert.AreEqual(1, old.FewestCharges);
        }

        [Test]
        public void NewerVersion_GivesEmpty_ReadOnly_AndIsNotOverwritten()
        {
            const string future = "{\"formatVersion\": 99, \"levels\": []}";
            Write(future);
            var repository = new JsonChallengeProgressRepository(file);
            Assert.AreEqual(0, repository.Load().Count);
            Assert.IsTrue(repository.IsReadOnly);
            Assert.IsFalse(repository.TrySave(Data(("a", 1, 1)), out var error));
            Assert.IsNotEmpty(error);
            Assert.AreEqual(future, File.ReadAllText(file));
        }

        [Test]
        public void NewerVersion_IsProtected_EvenWithoutLoad()
        {
            const string future = "{\"formatVersion\": 2}";
            Write(future);
            var repository = new JsonChallengeProgressRepository(file);
            Assert.IsFalse(repository.TrySave(Data(("a", 1, 1)), out _));
            Assert.AreEqual(future, File.ReadAllText(file));
        }

        [Test]
        public void OldVersion_IsMigratedOnLoad()
        {
            // Pretend the current format is 2 and version 1 stored stars under another name.
            Write("{\"formatVersion\": 1, \"levels\": [{\"id\": \"a\", \"stars\": 2, \"fewestCharges\": 3}]}");
            var migrator = new SaveMigrator(2).Register(1, json =>
                json.Replace("\"stars\"", "\"bestStars\"").Replace("\"formatVersion\": 1", "\"formatVersion\": 2"));

            var data = new JsonChallengeProgressRepository(file, migrator).Load();
            Assert.AreEqual(2, data.BestStars("a"));
        }

        [Test]
        public void FailedMigration_FallsBackToEmpty()
        {
            Write("{\"formatVersion\": 1, \"levels\": []}");
            var migrator = new SaveMigrator(2); // no step registered
            Assert.AreEqual(0, new JsonChallengeProgressRepository(file, migrator).Load().Count);
        }

        [Test]
        public void Constructor_RejectsEmptyPath() =>
            Assert.Throws<ArgumentException>(() => new JsonChallengeProgressRepository(""));
    }
}
