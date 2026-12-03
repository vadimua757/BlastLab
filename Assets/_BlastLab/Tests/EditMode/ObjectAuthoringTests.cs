using System.Linq;
using BlastLab.Domain;
using BlastLab.Editor;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace BlastLab.Tests
{
    /// <summary>The "add a new object" tool: validation, size suggestion, and a full create/delete round trip.</summary>
    public class ObjectAuthoringTests
    {
        private const string TestId = "prop_test_authoring";

        private static GameObject Model(string id) => AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjectAuthoring.PrefabDir}/{id}.prefab");

        private static ObjectRequest ValidRequest() => new ObjectRequest
        {
            Model = Model("block_brick"),
            Id = TestId,
            DisplayName = "Test Crate",
            Category = ObjectCategory.Prop,
            Durability = DurabilityTier.Light,
            SizeInCells = new Vector3Int(2, 1, 1),
            MaterialKind = MaterialKind.Wood,
            FractureStyle = FractureStyle.Parts,
        };

        [TearDown]
        public void TearDown()
        {
            if (ObjectAuthoring.IdExists(TestId)) ObjectAuthoring.Delete(TestId);
        }

        [Test]
        public void Validate_AcceptsAGoodRequest() => CollectionAssert.IsEmpty(ObjectAuthoring.Validate(ValidRequest()));

        [Test]
        public void Validate_RejectsMissingModel_BadOrTakenId_AndZeroSize()
        {
            var request = ValidRequest();
            request.Model = null;
            Assert.IsNotEmpty(ObjectAuthoring.Validate(request));

            request = ValidRequest();
            request.Id = "Bad Id";
            Assert.IsNotEmpty(ObjectAuthoring.Validate(request));

            request = ValidRequest();
            request.Id = "block_cube"; // already in the catalog
            Assert.IsNotEmpty(ObjectAuthoring.Validate(request));

            request = ValidRequest();
            request.SizeInCells = new Vector3Int(2, 0, 1);
            Assert.IsNotEmpty(ObjectAuthoring.Validate(request));
        }

        [Test]
        public void SuggestCells_MatchesTheModelSize()
        {
            // The wooden crate prefab fills a 1 x 0.5 x 0.5 m footprint.
            Assert.AreEqual(new Vector3Int(2, 1, 1), ObjectAuthoring.SuggestCells(Model("block_brick")));
        }

        [Test]
        public void Create_AddsAWorkingCatalogEntry_AndDeleteRemovesIt()
        {
            LogAssert.ignoreFailingMessages = true; // a placeholder-icon warning is expected without a GPU
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(ObjectAuthoring.CatalogPath);
            var countBefore = catalog.Objects.Count;

            var config = ObjectAuthoring.Create(ValidRequest());

            Assert.AreEqual(countBefore + 1, catalog.Objects.Count);
            var index = catalog.Objects.ToList().IndexOf(config);
            var firstCharge = catalog.Objects.ToList().FindIndex(c => c.Category == ObjectCategory.Charge);
            Assert.Less(index, firstCharge, "Props are listed before the charges.");

            var collider = config.Prefab.GetComponent<BoxCollider>();
            Assert.IsNotNull(collider);
            Assert.AreEqual(new Vector3(1f, 0.5f, 0.5f), collider.size, "Collider matches the footprint.");
            Assert.IsNotNull(config.Fracture);
            Assert.Greater(config.Fracture.Fragments.Count, 0, "Break pieces were generated.");
            Assert.IsNotNull(config.Icon, "An icon was created.");
            Assert.DoesNotThrow(() => catalog.BuildCatalog(), "The catalog is still valid for the game.");
            CollectionAssert.IsEmpty(CatalogValidator.Validate().Where(p => p.StartsWith(TestId) && !p.Contains("icon")).ToList());

            ObjectAuthoring.Delete(TestId);
            Assert.AreEqual(countBefore, catalog.Objects.Count);
            Assert.IsFalse(ObjectAuthoring.IdExists(TestId));
        }

        [Test]
        public void CurrentCatalog_PassesTheValidator() => CollectionAssert.IsEmpty(CatalogValidator.Validate());
    }
}
