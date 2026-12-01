using BlastLab.Application;
using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Core
{
    /// <summary>
    /// Composition root of the Sandbox scene: builds the catalog, placement rules and <see cref="SandboxBuilder"/>
    /// from the configs and hands them to the views. Everything is wired explicitly here.
    /// </summary>
    public sealed class SandboxBootstrapper : MonoBehaviour
    {
        [SerializeField] private ObjectCatalogConfig catalog;
        [SerializeField] private PlacementSettings placementSettings;
        [SerializeField] private SandboxView sandboxView;
        [SerializeField] private PlacementController placementController;
        [SerializeField] private BuildPanelView buildPanel;
        [SerializeField] private DestructionSettings destructionSettings;
        [SerializeField] private DebrisPool debrisPool;
        [SerializeField] private LaunchTapController launchTap;
        [SerializeField] private BlastSettings blastSettings;
        [SerializeField] private BlastController blastController;
        [SerializeField] private BlastEffectsView blastEffects;

        /// <summary>The sandbox editing service, created on Awake.</summary>
        public SandboxBuilder Builder { get; private set; }

        private void Awake()
        {
            if (catalog == null || placementSettings == null || sandboxView == null || placementController == null ||
                buildPanel == null || destructionSettings == null || debrisPool == null || launchTap == null ||
                blastSettings == null || blastController == null || blastEffects == null)
            {
                Debug.LogError("SandboxBootstrapper: a reference is not assigned.", this);
                enabled = false;
                return;
            }

            var objectCatalog = catalog.BuildCatalog();
            var rules = placementSettings.CreateRules(objectCatalog);
            Builder = new SandboxBuilder(rules, new SandboxLayout());

            var cellSize = placementSettings.CellSize;
            debrisPool.Initialize(destructionSettings);
            sandboxView.Initialize(Builder, catalog, cellSize, destructionSettings, debrisPool);
            placementController.Initialize(Builder, sandboxView, catalog, cellSize);
            buildPanel.Initialize(Builder, placementController, catalog);
            blastController.Initialize(Builder, blastSettings);
            launchTap.Initialize(Builder, blastController);
            blastEffects.Initialize(blastController, Builder);
        }
    }
}
