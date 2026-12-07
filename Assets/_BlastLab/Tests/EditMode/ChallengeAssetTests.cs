using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Editor;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>The shipped challenge assets: catalog, four levels, settings and the target marker.</summary>
    public class ChallengeAssetTests
    {
        private ChallengeCatalogConfig catalog;
        private ObjectCatalogConfig objects;

        [SetUp]
        public void SetUp()
        {
            catalog = AssetDatabase.LoadAssetAtPath<ChallengeCatalogConfig>(ChallengeAssetBuilder.CatalogPath);
            objects = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(ObjectAuthoring.CatalogPath);
            Assert.IsNotNull(catalog, "challenge catalog asset exists");
            Assert.IsNotNull(objects, "object catalog asset exists");
        }

        [Test]
        public void Catalog_HasFourLevels_InOrder_AndBuilds()
        {
            CollectionAssert.AreEqual(ChallengeAssetBuilder.LevelIds, LevelIds());
            var built = catalog.BuildCatalog();
            Assert.AreEqual(4, built.Count);
            Assert.IsTrue(built.IsUnlocked(0, new ChallengeProgressData()), "the first level is always open");
            Assert.IsFalse(built.IsUnlocked(1, new ChallengeProgressData()), "the others open one by one");
        }

        [Test]
        public void Catalog_PassesTheValidator()
        {
            var problems = ChallengeCatalogValidator.Validate(catalog);
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void ShippedLevels_HaveNothingOnTopOfATarget()
        {
            var warnings = ChallengeCatalogValidator.Warnings(catalog);
            Assert.IsEmpty(warnings, string.Join("\n", warnings));
        }

        [Test]
        public void EveryLevel_HasTargets_SaneThresholds_AndOnlyChargesAllowed()
        {
            foreach (var level in catalog.Levels)
            {
                var spec = level.ToSpec();
                Assert.IsFalse(string.IsNullOrWhiteSpace(level.DisplayName), level.name);
                Assert.GreaterOrEqual(spec.TargetCount, 1, level.name);
                Assert.That(spec.RequiredTargets, Is.InRange(1, spec.TargetCount), level.name);
                Assert.That(spec.MaxCharges, Is.InRange(1, 5), level.name);
                Assert.That(spec.ThreeStarCharges, Is.InRange(1, spec.TwoStarCharges), level.name);
                Assert.That(spec.TwoStarCharges, Is.InRange(spec.ThreeStarCharges, spec.MaxCharges), level.name);
                Assert.IsNotEmpty(level.AllowedCharges, $"{level.name}: the catalog shows a chosen set of charges");
                foreach (var charge in level.AllowedCharges)
                {
                    Assert.IsNotNull(charge, level.name);
                    Assert.AreEqual(ObjectCategory.Charge, charge.Category, $"{level.name}: {charge.Id}");
                    Assert.IsTrue(objects.TryGetConfig(new ObjectId(charge.Id), out _), $"{level.name}: {charge.Id} is in the catalog");
                }
            }
        }

        [Test]
        public void Levels_MatchTheAgreedDesign()
        {
            // id → (targets, required, max, 2★, 3★): owner's level guide for TASK 012.
            var expected = new Dictionary<string, (int targets, int required, int max, int two, int three)>
            {
                { "challenge_01_tower", (1, 1, 3, 2, 1) },
                { "challenge_02_wall", (4, 3, 3, 2, 1) },
                { "challenge_03_two_towers", (4, 4, 4, 3, 2) },
                { "challenge_04_card_house", (6, 4, 5, 3, 2) },
            };
            foreach (var level in catalog.Levels)
            {
                var spec = level.ToSpec();
                Assert.IsTrue(expected.TryGetValue(spec.Id, out var e), spec.Id);
                Assert.AreEqual(e, (spec.TargetCount, spec.RequiredTargets, spec.MaxCharges, spec.TwoStarCharges, spec.ThreeStarCharges), spec.Id);
            }
        }

        [Test]
        public void AssetBuilder_RecreatesTheShippedLevels()
        {
            foreach (var shipped in catalog.Levels)
            {
                var built = ChallengeAssetBuilder.BuildLevel(shipped.Id);
                try
                {
                    var a = shipped.ToSpec();
                    var b = built.ToSpec();
                    Assert.AreEqual(shipped.DisplayName, built.DisplayName, a.Id);
                    Assert.AreEqual((a.MaxCharges, a.RequiredTargetShare, a.TwoStarCharges, a.ThreeStarCharges),
                        (b.MaxCharges, b.RequiredTargetShare, b.TwoStarCharges, b.ThreeStarCharges), a.Id);
                    CollectionAssert.AreEqual(a.StartObjects, b.StartObjects, $"{a.Id}: start objects (update ChallengeAssetBuilder.Fill)");
                    CollectionAssert.AreEqual(a.AllowedCharges, b.AllowedCharges, $"{a.Id}: allowed charges");
                }
                finally
                {
                    Object.DestroyImmediate(built);
                }
            }
        }

        [Test]
        public void Settings_AndTargetMarker_Exist()
        {
            var settings = AssetDatabase.LoadAssetAtPath<ChallengeSettings>(ChallengeAssetBuilder.SettingsPath);
            Assert.IsNotNull(settings);
            Assert.Greater(settings.SampleInterval, 0f);
            Assert.GreaterOrEqual(settings.SettleTimeoutSeconds, settings.SettleQuietSeconds);
            Assert.IsNotNull(settings.CreateSettleDetector());
            Assert.AreEqual(6f, settings.UnexplodedGraceSeconds, "time to set off the next charge");
            Assert.AreEqual(6f, settings.CreateSettleDetector().UnexplodedGraceSeconds);
            Assert.GreaterOrEqual(settings.CameraFramingMargin, 1f);

            var marker = AssetDatabase.LoadAssetAtPath<GameObject>(ChallengeAssetBuilder.MarkerPrefabPath);
            Assert.IsNotNull(marker);
            Assert.IsEmpty(marker.GetComponentsInChildren<Collider>(true), "the marker must not block taps or physics");
            Assert.AreEqual(2, marker.layer, "Ignore Raycast");
            Assert.IsNotNull(marker.GetComponent<MeshRenderer>().sharedMaterial);
        }

        private List<string> LevelIds()
        {
            var ids = new List<string>();
            foreach (var level in catalog.Levels) ids.Add(level != null ? level.Id : null);
            return ids;
        }
    }
}
