using System.Collections.Generic;
using System.Linq;
using BlastLab.Domain;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEditor;

namespace BlastLab.Tests
{
    /// <summary>Catalog tabs (TASK 014): which items each tab lists, Auto mapping, catalog order.</summary>
    public class CatalogFilterTests
    {
        private const string CatalogPath = "Assets/_BlastLab/ScriptableObjects/Catalog/ObjectCatalog.asset";

        private static readonly CatalogTab[] GroupTabs = { CatalogTab.Blocks, CatalogTab.Yard, CatalogTab.Charges };

        [TestCase(ObjectCategory.Block, CatalogTab.Blocks)]
        [TestCase(ObjectCategory.Prop, CatalogTab.Yard)]
        [TestCase(ObjectCategory.Charge, CatalogTab.Charges)]
        public void Auto_ResolvesByCategory(ObjectCategory category, CatalogTab expected) =>
            Assert.AreEqual(expected, CatalogFilter.TabOf(CatalogGroup.Auto, category));

        [TestCase(CatalogGroup.Blocks, CatalogTab.Blocks)]
        [TestCase(CatalogGroup.Yard, CatalogTab.Yard)]
        [TestCase(CatalogGroup.Charges, CatalogTab.Charges)]
        public void ExplicitGroup_WinsOverCategory(CatalogGroup group, CatalogTab expected)
        {
            foreach (var category in new[] { ObjectCategory.Block, ObjectCategory.Prop, ObjectCategory.Charge })
                Assert.AreEqual(expected, CatalogFilter.TabOf(group, category), $"{group} + {category}");
        }

        [Test]
        public void All_ListsEverything()
        {
            foreach (var group in new[] { CatalogGroup.Auto, CatalogGroup.Blocks, CatalogGroup.Yard, CatalogGroup.Charges })
            foreach (var category in new[] { ObjectCategory.Block, ObjectCategory.Prop, ObjectCategory.Charge })
                Assert.IsTrue(CatalogFilter.IsVisible(group, category, CatalogTab.All), $"{group} + {category}");
        }

        [Test]
        public void EachTab_ListsOnlyItsGroup_AndEveryItemIsInExactlyOneTab()
        {
            foreach (var group in new[] { CatalogGroup.Auto, CatalogGroup.Blocks, CatalogGroup.Yard, CatalogGroup.Charges })
            foreach (var category in new[] { ObjectCategory.Block, ObjectCategory.Prop, ObjectCategory.Charge })
            {
                var tabs = GroupTabs.Where(t => CatalogFilter.IsVisible(group, category, t)).ToList();
                Assert.AreEqual(1, tabs.Count, $"{group} + {category} is in one tab");
                Assert.AreEqual(CatalogFilter.TabOf(group, category), tabs[0]);
            }
        }

        [Test]
        public void ShedLikeBlock_InYardGroup_IsNotUnderBlocks()
        {
            Assert.IsTrue(CatalogFilter.IsVisible(CatalogGroup.Yard, ObjectCategory.Block, CatalogTab.Yard));
            Assert.IsFalse(CatalogFilter.IsVisible(CatalogGroup.Yard, ObjectCategory.Block, CatalogTab.Blocks));
        }

        [Test]
        public void RealCatalog_TabsSplitItInOrder_AndChargesAreUnderCharges()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(CatalogPath);
            Assert.IsNotNull(catalog);
            var all = catalog.Objects.ToList();

            var listed = new List<string>();
            foreach (var tab in GroupTabs)
            {
                var ids = Filter(all, tab);
                var positions = ids.Select(id => all.FindIndex(c => c.Id == id)).ToList();
                CollectionAssert.IsOrdered(positions, $"{tab} keeps the catalog order");
                listed.AddRange(ids);
            }
            CollectionAssert.AreEquivalent(all.Select(c => c.Id), listed, "every item is in exactly one tab");
            CollectionAssert.AreEqual(all.Select(c => c.Id), Filter(all, CatalogTab.All), "All lists the whole catalog in order");

            foreach (var config in all.Where(c => c.Category == ObjectCategory.Charge))
                Assert.AreEqual(CatalogTab.Charges, CatalogFilter.TabOf(config.Group, config.Category), config.Id);
            Assert.IsNotEmpty(Filter(all, CatalogTab.Blocks));
        }

        private static List<string> Filter(IEnumerable<SandboxObjectConfig> configs, CatalogTab tab) =>
            configs.Where(c => CatalogFilter.IsVisible(c.Group, c.Category, tab)).Select(c => c.Id).ToList();
    }
}
