using System;
using System.Collections.Generic;
using System.IO;
using BlastLab.Application;
using BlastLab.Domain;
using BlastLab.Infrastructure;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class SaveLoadTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");
        private static readonly ObjectId Orb = new ObjectId("charge_orb");
        private static readonly DateTime SavedAt = new DateTime(2026, 12, 3, 10, 30, 0, DateTimeKind.Utc);

        private string folder;
        private JsonLayoutRepository repository;
        private SandboxBuilder builder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "BlastLabSaveTests_" + Guid.NewGuid().ToString("N"));
            repository = new JsonLayoutRepository(folder);
            builder = NewBuilder();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private static SandboxBuilder NewBuilder(int maxCharges = 5)
        {
            var catalog = new ObjectCatalog(new[]
            {
                new ObjectSpec(Cube, ObjectCategory.Block, DurabilityTier.Light, new GridVector(2, 2, 2)),
                new ObjectSpec(Orb, ObjectCategory.Charge, DurabilityTier.Light, new GridVector(1, 1, 1)),
            });
            var rules = new PlacementRules(catalog, new GridBounds(-10, 10, -10, 10, 10), new PlacementLimits(50, maxCharges));
            return new SandboxBuilder(rules, new SandboxLayout());
        }

        private static SavedLayout Layout(params PlacedObject[] objects) => new SavedLayout(SavedAt, objects);

        private static PlacedObject Cube_(int id, int x, GridRotation rotation = GridRotation.Deg0, bool target = false) =>
            new PlacedObject(id, Cube, new GridVector(x, 0, 0), rotation, target);

        private string SlotFile(int slot) => Path.Combine(folder, $"slot_{slot + 1}.json");

        // --- Repository ---

        [Test]
        public void Repository_SaveThenLoad_RoundTripsEverything()
        {
            var saved = Layout(Cube_(3, 0, GridRotation.Deg90, target: true), new PlacedObject(7, Orb, new GridVector(5, 1, -4), GridRotation.Deg270));
            Assert.IsTrue(repository.TrySave(1, saved, new byte[] { 1, 2, 3 }, out var error), error);

            Assert.IsTrue(repository.TryLoad(1, out var loaded, out error), error);
            Assert.AreEqual(SavedAt, loaded.SavedAtUtc);
            Assert.AreEqual(0, loaded.UnreadableCount);
            CollectionAssert.AreEqual(saved.Objects, loaded.Objects);
            Assert.IsTrue(loaded.Objects[0].IsTarget);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, repository.LoadThumbnail(1));
        }

        [Test]
        public void Repository_ListSlots_ShowsStateCountAndTime()
        {
            repository.TrySave(0, Layout(Cube_(1, 0), Cube_(2, 4)), null, out _);

            var slots = repository.ListSlots();
            Assert.AreEqual(3, slots.Count);
            Assert.AreEqual(SaveSlotState.Saved, slots[0].State);
            Assert.AreEqual(2, slots[0].ObjectCount);
            Assert.AreEqual(SavedAt, slots[0].SavedAtUtc);
            Assert.AreEqual(SaveSlotState.Empty, slots[1].State);
            Assert.IsNull(repository.LoadThumbnail(0));
        }

        [Test]
        public void Repository_Write_LeavesNoTempFile_AndKeepsBackupOfPreviousSave()
        {
            repository.TrySave(0, Layout(Cube_(1, 0)), null, out _);
            repository.TrySave(0, Layout(Cube_(1, 0), Cube_(2, 4)), null, out _);

            Assert.IsFalse(File.Exists(SlotFile(0) + ".tmp"));
            Assert.IsTrue(File.Exists(SlotFile(0) + ".bak"));
            StringAssert.DoesNotContain("\"instanceId\": 2", File.ReadAllText(SlotFile(0) + ".bak"), "backup holds the previous save");
            StringAssert.Contains("\"instanceId\": 2", File.ReadAllText(SlotFile(0)));
        }

        [Test]
        public void Repository_DamagedFile_FallsBackToBackup()
        {
            repository.TrySave(0, Layout(Cube_(1, 0)), null, out _);
            repository.TrySave(0, Layout(Cube_(1, 0), Cube_(2, 4)), null, out _);
            File.WriteAllText(SlotFile(0), "{ this is not json");

            Assert.IsTrue(repository.TryLoad(0, out var loaded, out var error), error);
            Assert.AreEqual(1, loaded.Objects.Count, "the previous save comes back");
        }

        [Test]
        public void Repository_DamagedFileWithoutBackup_IsReportedNotThrown()
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(SlotFile(2), "garbage");

            Assert.AreEqual(SaveSlotState.Damaged, repository.ListSlots()[2].State);
            Assert.IsFalse(repository.TryLoad(2, out _, out var error));
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void Repository_EmptyJsonObject_IsDamaged()
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(SlotFile(0), "{}");
            Assert.AreEqual(SaveSlotState.Damaged, repository.ListSlots()[0].State);
        }

        [Test]
        public void Repository_NewerVersion_IsReported_AndNotOverwritten()
        {
            Directory.CreateDirectory(folder);
            const string future = "{\"formatVersion\": 99, \"objects\": []}";
            File.WriteAllText(SlotFile(0), future);

            Assert.AreEqual(SaveSlotState.FromNewerVersion, repository.ListSlots()[0].State);
            Assert.IsFalse(repository.TryLoad(0, out _, out _));
            Assert.IsFalse(repository.TrySave(0, Layout(Cube_(1, 0)), null, out var error));
            Assert.IsNotEmpty(error);
            Assert.AreEqual(future, File.ReadAllText(SlotFile(0)));
        }

        [Test]
        public void Repository_BadEntries_AreDroppedAndCounted()
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(SlotFile(0),
                "{\"formatVersion\":1,\"savedAtUtc\":\"2026-12-03T10:30:00Z\",\"objects\":[" +
                "{\"instanceId\":1,\"objectId\":\"block_cube\",\"x\":0,\"y\":0,\"z\":0,\"rotation\":0}," +
                "{\"instanceId\":2,\"objectId\":\"Bad Id!\",\"x\":0,\"y\":0,\"z\":0,\"rotation\":0}," +
                "{\"instanceId\":3,\"objectId\":\"block_cube\",\"x\":4,\"y\":0,\"z\":0,\"rotation\":9}]}");

            Assert.IsTrue(repository.TryLoad(0, out var loaded, out var error), error);
            Assert.AreEqual(1, loaded.Objects.Count);
            Assert.AreEqual(2, loaded.UnreadableCount);
        }

        [Test]
        public void Repository_Delete_RemovesFilesAndBackup()
        {
            repository.TrySave(0, Layout(Cube_(1, 0)), new byte[] { 9 }, out _);
            repository.TrySave(0, Layout(Cube_(1, 0)), new byte[] { 9 }, out _);
            repository.Delete(0);

            Assert.AreEqual(SaveSlotState.Empty, repository.ListSlots()[0].State);
            Assert.IsNull(repository.LoadThumbnail(0));
            Assert.IsEmpty(Directory.GetFiles(folder));
        }

        [Test]
        public void Repository_InvalidSlot_ReturnsError()
        {
            Assert.IsFalse(repository.TrySave(3, Layout(), null, out var error));
            Assert.IsNotEmpty(error);
            Assert.IsFalse(repository.TryLoad(-1, out _, out _));
        }

        // --- Migration ---

        [Test]
        public void Migrator_RunsStepsInOrder()
        {
            var migrator = new SaveMigrator(3)
                .Register(1, json => json + "a")
                .Register(2, json => json + "b");

            Assert.IsTrue(migrator.TryMigrate("x", 1, out var result, out _));
            Assert.AreEqual("xab", result);
            Assert.IsTrue(migrator.TryMigrate("x", 2, out result, out _));
            Assert.AreEqual("xb", result);
        }

        [Test]
        public void Migrator_MissingStep_Fails()
        {
            var migrator = new SaveMigrator(3).Register(2, json => json);
            Assert.IsFalse(migrator.TryMigrate("x", 1, out _, out var error));
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void Repository_OldVersion_IsMigratedOnLoad()
        {
            // Pretend version 2 renamed "block_old" to "block_cube": a version 1 file must still load.
            var migrator = new SaveMigrator(2).Register(1, json => json.Replace("block_old", "block_cube"));
            var migrating = new JsonLayoutRepository(folder, 3, migrator);
            Directory.CreateDirectory(folder);
            File.WriteAllText(SlotFile(0),
                "{\"formatVersion\":1,\"objects\":[{\"instanceId\":4,\"objectId\":\"block_old\",\"x\":1,\"y\":0,\"z\":2,\"rotation\":1}]}");

            Assert.IsTrue(migrating.TryLoad(0, out var loaded, out var error), error);
            Assert.AreEqual(Cube, loaded.Objects[0].ObjectId);
            Assert.AreEqual(new GridVector(1, 0, 2), loaded.Objects[0].Position);
        }

        // --- Builder.ReplaceLayout and the service ---

        [Test]
        public void ReplaceLayout_ReplacesObjects_KeepsIds_AndClearsHistory()
        {
            builder.Place(Cube, new GridVector(-6, 0, 0), GridRotation.Deg0);
            var removed = new List<int>();
            var added = new List<int>();
            builder.ObjectRemoved += removed.Add;
            builder.ObjectAdded += p => added.Add(p.InstanceId);

            var skipped = builder.ReplaceLayout(new[] { Cube_(10, 0), Cube_(12, 4, target: true) });

            Assert.AreEqual(0, skipped);
            CollectionAssert.AreEqual(new[] { 1 }, removed);
            CollectionAssert.AreEqual(new[] { 10, 12 }, added);
            Assert.IsFalse(builder.CanUndo);
            Assert.IsTrue(builder.Layout.Objects[1].IsTarget);

            builder.Place(Cube, new GridVector(-6, 0, 0), GridRotation.Deg0);
            Assert.AreEqual(13, builder.Layout.Objects[2].InstanceId, "new ids continue after the loaded ones");
        }

        [Test]
        public void ReplaceLayout_SkipsUnknownOverlappingDuplicateAndOverLimit()
        {
            var limited = NewBuilder(maxCharges: 1);
            var skipped = limited.ReplaceLayout(new[]
            {
                Cube_(1, 0),
                Cube_(2, 1),                                                            // overlaps 1
                Cube_(1, 6),                                                            // duplicate id
                new PlacedObject(3, new ObjectId("gone_item"), new GridVector(4, 0, 4), GridRotation.Deg0),
                Cube_(4, 50),                                                           // out of bounds
                new PlacedObject(5, Orb, new GridVector(0, 0, 5), GridRotation.Deg0),
                new PlacedObject(6, Orb, new GridVector(2, 0, 5), GridRotation.Deg0), // over the charge limit
            });

            Assert.AreEqual(5, skipped);
            Assert.AreEqual(2, limited.Layout.Count);
        }

        [Test]
        public void ReplaceLayout_InLaunchMode_Throws()
        {
            builder.SetMode(SandboxMode.Launch);
            Assert.Throws<InvalidOperationException>(() => builder.ReplaceLayout(new PlacedObject[0]));
        }

        [Test]
        public void Service_SaveThenLoad_RestoresLayout()
        {
            var service = new LayoutSaveService(builder, repository, () => SavedAt);
            builder.Place(Cube, new GridVector(0, 0, 0), GridRotation.Deg90);
            builder.Place(Cube, new GridVector(4, 0, 0), GridRotation.Deg0);
            Assert.IsTrue(service.Save(0, null, out var error), error);

            builder.Delete(builder.Layout.Objects[0].InstanceId);
            builder.Place(Cube, new GridVector(-6, 0, 0), GridRotation.Deg0);

            Assert.IsTrue(service.Load(0, out var skipped, out error), error);
            Assert.AreEqual(0, skipped);
            Assert.AreEqual(2, builder.Layout.Count);
            Assert.AreEqual(new GridVector(0, 0, 0), builder.Layout.Objects[0].Position);
            Assert.AreEqual(GridRotation.Deg90, builder.Layout.Objects[0].Rotation);
            Assert.AreEqual(SavedAt, repository.ListSlots()[0].SavedAtUtc);
        }

        [Test]
        public void Service_Load_RefusedInLaunchMode_AndOnEmptySlot()
        {
            var service = new LayoutSaveService(builder, repository);
            Assert.IsFalse(service.Load(0, out _, out var error));
            Assert.IsNotEmpty(error);

            repository.TrySave(0, Layout(Cube_(1, 0)), null, out _);
            builder.SetMode(SandboxMode.Launch);
            Assert.IsFalse(service.Load(0, out _, out error));
            Assert.IsNotEmpty(error);
        }

        // --- Preferences ---

        [Test]
        public void Preferences_MissingFile_GivesDefaults()
        {
            var prefs = new JsonPreferencesRepository(Path.Combine(folder, "settings.json"), new PlayerPreferences(quality: "Low")).Load();
            Assert.AreEqual("Low", prefs.Quality);
            Assert.AreEqual(0.8f, prefs.Volume, 1e-5f);
            Assert.IsTrue(prefs.Haptics);
        }

        [Test]
        public void Preferences_RoundTrip()
        {
            var path = Path.Combine(folder, "settings.json");
            var store = new JsonPreferencesRepository(path);
            Assert.IsTrue(store.TrySave(new PlayerPreferences("High", 0.25f, false, 1.5f, "Medium"), out var error), error);

            var loaded = new JsonPreferencesRepository(path).Load();
            Assert.AreEqual("High", loaded.Quality);
            Assert.AreEqual("Medium", loaded.DetectedQuality);
            Assert.AreEqual(0.25f, loaded.Volume, 1e-5f);
            Assert.IsFalse(loaded.Haptics);
            Assert.AreEqual(1.5f, loaded.CameraSensitivity, 1e-5f);
        }

        [Test]
        public void Preferences_CorruptFile_GivesDefaults_AndOutOfRangeIsClamped()
        {
            var path = Path.Combine(folder, "settings.json");
            Directory.CreateDirectory(folder);
            File.WriteAllText(path, "nope");
            Assert.AreEqual(1f, new JsonPreferencesRepository(path).Load().CameraSensitivity, 1e-5f);

            File.WriteAllText(path, "{\"formatVersion\":1,\"highQuality\":true,\"volume\":7,\"haptics\":true,\"cameraSensitivity\":-3}");
            var clamped = new JsonPreferencesRepository(path).Load();
            Assert.AreEqual(1f, clamped.Volume, 1e-5f);
            Assert.AreEqual(PlayerPreferences.MinSensitivity, clamped.CameraSensitivity, 1e-5f);
        }

        [Test]
        public void Preferences_Version1File_LoadsAsAutoQuality()
        {
            var path = Path.Combine(folder, "settings.json");
            Directory.CreateDirectory(folder);
            File.WriteAllText(path, "{\"formatVersion\":1,\"highQuality\":true,\"volume\":0.5,\"haptics\":false,\"cameraSensitivity\":1.2}");

            var loaded = new JsonPreferencesRepository(path).Load();
            Assert.IsTrue(loaded.IsAutoQuality);
            Assert.AreEqual(0.5f, loaded.Volume, 1e-5f);
            Assert.IsFalse(loaded.Haptics);
        }

        [Test]
        public void Preferences_With_ChangesOnlyGivenValues()
        {
            var changed = new PlayerPreferences().With(volume: 0.1f);
            Assert.AreEqual(0.1f, changed.Volume, 1e-5f);
            Assert.IsTrue(changed.IsAutoQuality);
            Assert.IsNull(changed.DetectedQuality);
            Assert.AreEqual(1f, changed.CameraSensitivity, 1e-5f);
        }

        // TASK 014: damage of multi-part objects lives only in Launch mode; the layout file format must not change.
        [Test]
        public void LayoutFile_Fields_AreUnchanged()
        {
            CollectionAssert.AreEquivalent(new[] { "formatVersion", "savedAtUtc", "objects" }, SerializedFields(typeof(LayoutFileDto)));
            CollectionAssert.AreEquivalent(new[] { "instanceId", "objectId", "x", "y", "z", "rotation", "isTarget" },
                SerializedFields(typeof(PlacedObjectDto)));
            Assert.AreEqual(1, JsonLayoutRepository.CurrentFormatVersion);
        }

        private static List<string> SerializedFields(Type type)
        {
            var names = new List<string>();
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                                                 System.Reflection.BindingFlags.NonPublic))
                if (!field.IsNotSerialized) names.Add(field.Name);
            return names;
        }
    }
}
