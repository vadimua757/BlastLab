using System.Linq;
using BlastLab.Domain;
using BlastLab.Editor;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>Checks the real catalog assets in the project, so broken data is caught before Play.</summary>
    public class CatalogAssetTests
    {
        private const string CatalogPath = "Assets/_BlastLab/ScriptableObjects/Catalog/ObjectCatalog.asset";
        private const string PlacementPath = "Assets/_BlastLab/ScriptableObjects/PlacementSettings.asset";

        private static ObjectCatalogConfig LoadCatalog()
        {
            var config = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(CatalogPath);
            Assert.IsNotNull(config, $"Catalog asset not found at {CatalogPath}.");
            return config;
        }

        [Test]
        public void Catalog_BuildsWithoutErrors_AndHasBlocksAndACharge()
        {
            var catalog = LoadCatalog().BuildCatalog();
            Assert.GreaterOrEqual(catalog.All.Count(s => s.Category == ObjectCategory.Block), 5, "Expected at least 5 blocks.");
            Assert.GreaterOrEqual(catalog.All.Count(s => s.Category == ObjectCategory.Charge), 1, "Expected at least 1 charge.");
        }

        [Test]
        public void EveryBreakableEntry_HasAFractureSet_WithValidPieces()
        {
            var kinds = AssetDatabase.LoadAssetAtPath<MaterialKindSettings>("Assets/_BlastLab/ScriptableObjects/MaterialKindSettings.asset");
            Assert.IsNotNull(kinds, "MaterialKindSettings asset is missing.");

            foreach (var config in LoadCatalog().Objects.Where(c => c.Category != ObjectCategory.Charge))
            {
                Assert.IsTrue(kinds.Has(config.MaterialKind), $"{config.Id}: no settings for {config.MaterialKind}.");
                Assert.IsNotNull(config.Fracture, $"{config.Id}: run BlastLab ▸ Generate Fracture Sets.");
                Assert.Greater(config.Fracture.Fragments.Count, 0, $"{config.Id}: fracture set is empty.");

                foreach (var fragment in config.Fracture.Fragments)
                {
                    Assert.IsNotNull(fragment.mesh, $"{config.Id}: piece without a mesh.");
                    Assert.IsNotNull(fragment.materials, $"{config.Id}: piece without materials.");
                    Assert.IsTrue(fragment.materials.All(m => m != null), $"{config.Id}: piece with an empty material slot.");
                    Assert.Greater(fragment.colliderSize.sqrMagnitude, 0f, $"{config.Id}: piece without a collider size.");
                    Assert.Greater(fragment.volume, 0f, $"{config.Id}: piece without volume.");
                }
            }
        }

        [Test]
        public void EveryEntry_HasAnIcon()
        {
            foreach (var config in LoadCatalog().Objects)
                Assert.IsNotNull(config.Icon, $"{config.Id}: icon is missing.");
        }

        [Test]
        public void Charges_OfferDifferentPowerLevels_WithinRange()
        {
            var levels = LoadCatalog().Objects
                .Where(c => c.Category == ObjectCategory.Charge)
                .Select(c => c.ChargePowerLevel)
                .ToList();

            Assert.GreaterOrEqual(levels.Count, 3, "Expected several charge variants.");
            Assert.AreEqual(levels.Count, levels.Distinct().Count(), "Each charge variant has its own power level.");
            Assert.IsTrue(levels.All(l => l >= 1 && l <= 5), "Power levels are 1-5.");
        }

        [Test]
        public void EveryEntry_HasPrefabWithCollider_MatchingItsSize()
        {
            var cellSize = AssetDatabase.LoadAssetAtPath<PlacementSettings>(PlacementPath).CellSize;

            foreach (var config in LoadCatalog().Objects)
            {
                Assert.IsNotNull(config, "Empty catalog slot.");
                Assert.IsNotNull(config.Prefab, $"{config.Id}: prefab is missing.");
                Assert.IsFalse(string.IsNullOrWhiteSpace(config.DisplayName), $"{config.Id}: display name is empty.");

                var collider = config.Prefab.GetComponent<Collider>();
                Assert.IsNotNull(collider, $"{config.Id}: prefab root needs a Collider.");

                // Prefab convention: pivot at the bottom centre, size = cells × cell size (tolerance for round shapes).
                var expected = (Vector3)config.SizeInCells * cellSize;
                var size = ColliderSize(collider);
                Assert.AreEqual(expected.x, size.x, 0.01f, $"{config.Id}: width does not match SizeInCells.");
                Assert.AreEqual(expected.y, size.y, 0.01f, $"{config.Id}: height does not match SizeInCells.");
                Assert.AreEqual(expected.z, size.z, 0.01f, $"{config.Id}: depth does not match SizeInCells.");
            }
        }

        [TestCase("block_shed_wood", ObjectCategory.Block, CatalogGroup.Yard)]
        [TestCase("prop_fence_wood", ObjectCategory.Prop, CatalogGroup.Auto)]
        [TestCase("prop_mailbox", ObjectCategory.Prop, CatalogGroup.Auto)]
        public void YardProp_IsPrebuilt_WithOneRootCollider_AndWithinBudgets(string id, ObjectCategory category, CatalogGroup group)
        {
            var config = LoadCatalog().Objects.FirstOrDefault(c => c != null && c.Id == id);
            Assert.IsNotNull(config, $"{id} is not in the catalog (BlastLab ▸ Build Yard Props).");
            Assert.AreEqual(category, config.Category);
            Assert.AreEqual(group, config.Group);
            Assert.AreEqual(FractureStyle.Prebuilt, config.FractureStyle);

            var colliders = config.Prefab.GetComponentsInChildren<Collider>(true);
            Assert.AreEqual(1, colliders.Length, $"{id}: only the root footprint collider is allowed.");
            Assert.AreSame(config.Prefab, colliders[0].gameObject, $"{id}: the collider must be on the root.");
            Assert.IsInstanceOf<BoxCollider>(colliders[0]);

            Assert.IsNotNull(config.Fracture, $"{id}: no Prebuilt fracture set.");
            Assert.Greater(config.Fracture.Fragments.Count, 1, $"{id}: should break into its parts.");
            Assert.LessOrEqual(config.Fracture.MaxPiecesPerBreak, YardBudgets.PieceLimit(id), $"{id}: largest break over the piece limit.");
            Assert.IsTrue(YardBudgets.TryGetTriangleBudget(id, out var budget), $"{id}: no triangle budget.");
            Assert.LessOrEqual(CatalogValidator.CountTriangles(config.Prefab), budget);
        }

        [Test]
        public void YardProps_SitBeforeTheCharges_AndKeepTheOlderOrder()
        {
            var ids = LoadCatalog().Objects.Select(c => c.Id).ToList();
            var firstCharge = LoadCatalog().Objects.ToList().FindIndex(c => c.Category == ObjectCategory.Charge);
            foreach (var id in new[] { "block_shed_wood", "prop_fence_wood", "prop_mailbox" })
                Assert.Less(ids.IndexOf(id), firstCharge, $"{id} should be listed before the charges.");
            CollectionAssert.AreEqual(
                new[] { "block_cube", "block_brick", "block_beam", "block_plank", "block_pillar", "block_slab", "block_heavy", "prop_barrel", "prop_cardboard_box" },
                ids.Take(9), "Existing entries keep their order.");
        }

        [Test]
        public void GlassKind_HasItsOwnPhysics_BreakSounds_AndShardMaterial()
        {
            var kinds = AssetDatabase.LoadAssetAtPath<MaterialKindSettings>("Assets/_BlastLab/ScriptableObjects/MaterialKindSettings.asset");
            var glass = kinds.Get(MaterialKind.Glass);
            Assert.AreEqual(MaterialKind.Glass, glass.kind);
            Assert.IsNotNull(glass.physics);
            Assert.AreEqual("Glass", glass.physics.name);
            Assert.GreaterOrEqual(glass.breakClips.Length, 2, "Glass needs its own break sounds.");
            Assert.IsTrue(glass.breakClips.All(c => c != null && c.name.StartsWith("Break_Glass_")));

            var shard = AssetDatabase.LoadAssetAtPath<Material>("Assets/_BlastLab/Art/Materials/Items/Glass_Shard.mat");
            Assert.IsNotNull(shard, "Glass_Shard.mat is missing.");
            Assert.AreEqual("Universal Render Pipeline/Lit", shard.shader.name);
            Assert.AreEqual(1f, shard.GetFloat("_Surface"), "Shards are Transparent.");
            Assert.IsFalse(shard.GetShaderPassEnabled("ShadowCaster"), "Shards cast no shadows.");
        }

        private static Vector3 ColliderSize(Collider collider)
        {
            switch (collider)
            {
                case BoxCollider box: return Vector3.Scale(box.size, collider.transform.lossyScale);
                case SphereCollider sphere: return Vector3.one * sphere.radius * 2f;
                case CapsuleCollider capsule:
                    return new Vector3(capsule.radius * 2f, capsule.height, capsule.radius * 2f);
                default:
                    Assert.Fail($"Unsupported collider {collider.GetType().Name}.");
                    return Vector3.zero;
            }
        }
    }
}
