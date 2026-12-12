using System.Collections;
using System.Reflection;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>Catalog tabs in the real Sandbox scene (TASK 014): filtering, highlight, Launch and challenge mode.</summary>
    public class CatalogTabsPlayModeTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator Tabs_FilterTheCatalog_KeepSelection_AndHideInLaunchAndChallenge()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            yield return null;
            // Test code only: runtime code never searches for objects.
            var bootstrapper = Object.FindAnyObjectByType<SandboxBootstrapper>();
            var panel = Object.FindAnyObjectByType<BuildPanelView>();
            var placement = Object.FindAnyObjectByType<PlacementController>();
            Assert.IsNotNull(bootstrapper);
            var builder = bootstrapper.Builder;
            var tabs = (ThemedButton[])typeof(BuildPanelView)
                .GetField("tabButtons", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
            Assert.IsNotNull(tabs);
            Assert.AreEqual(4, tabs.Length, "All, Blocks, Yard, Charges");
            var buttons = Object.FindObjectsByType<CatalogButtonView>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            Assert.AreEqual(CatalogTab.All, panel.ActiveTab);
            Assert.IsTrue(panel.AreTabsShown);
            Assert.AreEqual(panel.CatalogButtonCount, panel.VisibleCatalogButtonCount, "All shows every item");
            Assert.IsTrue(tabs[0].IsSelected);

            // Choose a block, then look at the Charges tab: the block stays chosen while hidden.
            CatalogButtonView block = null;
            foreach (var button in buttons)
                if (CatalogFilter.TabOf(button.Group, button.Category) == CatalogTab.Blocks) { block = button; break; }
            Assert.IsNotNull(block);
            placement.SelectItem(block.Id);

            foreach (var tab in new[] { CatalogTab.Blocks, CatalogTab.Yard, CatalogTab.Charges, CatalogTab.All })
            {
                tabs[(int)tab].Button.onClick.Invoke();
                yield return null;
                Assert.AreEqual(tab, panel.ActiveTab);
                for (var i = 0; i < tabs.Length; i++) Assert.AreEqual(i == (int)tab, tabs[i].IsSelected, $"tab {i} highlight on {tab}");
                foreach (var button in buttons)
                    Assert.AreEqual(CatalogFilter.IsVisible(button.Group, button.Category, tab), button.gameObject.activeSelf,
                        $"{button.Id} on {tab}");
                Assert.IsTrue(placement.ActiveItem.HasValue && placement.ActiveItem.Value == block.Id, $"still chosen on {tab}");
            }

            tabs[(int)CatalogTab.Charges].Button.onClick.Invoke();
            builder.SetMode(SandboxMode.Launch);
            yield return null;
            Assert.IsFalse(panel.AreTabsShown, "no tabs in Launch");
            builder.SetMode(SandboxMode.Build);
            yield return null;
            Assert.IsTrue(panel.AreTabsShown);
            Assert.AreEqual(CatalogTab.Charges, panel.ActiveTab, "the tab survives a launch");

            // A challenge: no tabs, the catalog lists all allowed items (only charges).
            var spec = new ChallengeSpec("tabs_test", new[]
            {
                new PlacedObject(1, block.Id, GridVector.Zero, GridRotation.Deg0, isTarget: true),
            }, maxCharges: 2, requiredTargetShare: 1f);
            builder.SetRestrictions(BuildRestrictions.ForChallenge(spec));
            yield return null;
            Assert.IsFalse(panel.AreTabsShown, "no tabs in a challenge");
            Assert.AreEqual(CatalogTab.All, panel.ActiveTab);
            panel.SelectTab(CatalogTab.Blocks);
            Assert.AreEqual(CatalogTab.All, panel.ActiveTab, "tabs are ignored in a challenge");
            foreach (var button in buttons)
                Assert.AreEqual(button.Category == ObjectCategory.Charge, button.gameObject.activeSelf, $"{button.Id} in a challenge");

            builder.SetRestrictions(BuildRestrictions.None);
            yield return null;
            Assert.IsTrue(panel.AreTabsShown, "tabs are back in the free sandbox");
            Assert.AreEqual(panel.CatalogButtonCount, panel.VisibleCatalogButtonCount);
        }
    }
}
