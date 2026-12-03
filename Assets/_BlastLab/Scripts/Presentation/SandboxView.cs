using System;
using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Domain;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Keeps scene objects in sync with the layout: spawns, moves and removes them when <see cref="SandboxBuilder"/>
    /// reports a change. Blocks and props get a <see cref="DestructibleBlock"/>. Entering launch arms them;
    /// returning to build puts every object back where the layout says and clears the debris.
    /// Never changes the layout itself.
    /// </summary>
    public sealed class SandboxView : MonoBehaviour
    {
        [Tooltip("Parent for spawned objects. Defaults to this transform.")]
        [SerializeField] private Transform objectsRoot;

        private readonly Dictionary<int, PlacedObjectView> views = new Dictionary<int, PlacedObjectView>();
        private readonly Dictionary<int, DestructibleBlock> blocks = new Dictionary<int, DestructibleBlock>();
        private readonly Dictionary<int, BlastCharge> charges = new Dictionary<int, BlastCharge>();
        private SandboxBuilder builder;
        private ObjectCatalogConfig catalog;
        private float cellSize;
        private DestructionSettings destructionSettings;
        private IntegrityTable integrityTable;
        private DebrisPool debrisPool;
        private MaterialKindSettings materialKinds;

        /// <summary>Raised when a block breaks during launch, with its layout instance id.</summary>
        public event Action<int> BlockBroken;

        /// <summary>Raised when a block breaks: centre, size and material kind (for dust and sound).</summary>
        public event Action<Vector3, Vector3, MaterialKind> BlockShattered;

        public int SpawnedCount => views.Count;

        public void Initialize(SandboxBuilder sandboxBuilder, ObjectCatalogConfig catalogConfig, float gridCellSize,
            DestructionSettings settings, DebrisPool pool, MaterialKindSettings kinds)
        {
            builder = sandboxBuilder;
            catalog = catalogConfig;
            cellSize = gridCellSize;
            destructionSettings = settings;
            integrityTable = settings.CreateIntegrityTable();
            debrisPool = pool;
            materialKinds = kinds;
            if (objectsRoot == null) objectsRoot = transform;

            builder.ObjectAdded += Spawn;
            builder.ObjectMoved += Move;
            builder.ObjectRemoved += Despawn;
            builder.ModeChanged += OnModeChanged;
            builder.LaunchRestarted += OnLaunchRestarted;

            foreach (var placed in builder.Layout.Objects) Spawn(placed);
        }

        private void OnDestroy()
        {
            if (builder == null) return;
            builder.ObjectAdded -= Spawn;
            builder.ObjectMoved -= Move;
            builder.ObjectRemoved -= Despawn;
            builder.ModeChanged -= OnModeChanged;
            builder.LaunchRestarted -= OnLaunchRestarted;
        }

        public bool TryGetView(int instanceId, out PlacedObjectView view) => views.TryGetValue(instanceId, out view);

        public bool TryGetBlock(int instanceId, out DestructibleBlock block) => blocks.TryGetValue(instanceId, out block);

        public bool TryGetCharge(int instanceId, out BlastCharge charge) => charges.TryGetValue(instanceId, out charge);

        /// <summary>World pose for an object of <paramref name="spec"/> at a grid position (pivot = bottom centre).</summary>
        public static void ComputePose(ObjectSpec spec, GridVector cell, GridRotation rotation, float cellSize,
            out Vector3 position, out Quaternion worldRotation)
        {
            position = GridPlacementMath.PivotPosition(cell, spec.GetFootprint(rotation), cellSize);
            worldRotation = Quaternion.Euler(0f, GridPlacementMath.YawDegrees(rotation), 0f);
        }

        private void Spawn(PlacedObject placed)
        {
            if (!catalog.TryGetConfig(placed.ObjectId, out var config) || config.Prefab == null)
            {
                Debug.LogError($"SandboxView: no prefab for '{placed.ObjectId}'.", this);
                return;
            }

            var instance = Instantiate(config.Prefab, objectsRoot);
            instance.name = $"{placed.ObjectId}#{placed.InstanceId}";
            var view = instance.AddComponent<PlacedObjectView>();
            view.Bind(placed.InstanceId);
            views[placed.InstanceId] = view;

            // Charges become Blast Orbs; everything else can break.
            if (builder.Catalog.TryGet(placed.ObjectId, out var spec) && spec.Category == ObjectCategory.Charge)
            {
                var charge = instance.AddComponent<BlastCharge>();
                charge.Initialize(placed.InstanceId, config.ChargePowerLevel);
                charges[placed.InstanceId] = charge;
            }
            else if (spec != null)
            {
                if (!instance.TryGetComponent<Rigidbody>(out _)) instance.AddComponent<Rigidbody>();
                var block = instance.AddComponent<DestructibleBlock>();
                block.Initialize(placed.InstanceId, integrityTable.Create(spec.Durability), spec.Size, cellSize,
                    debrisPool, destructionSettings, config.Fracture, materialKinds.Get(config.MaterialKind));
                block.Broken += OnBlockBroken;
                block.Shattered += OnBlockShattered;
                blocks[placed.InstanceId] = block;
            }

            Move(placed);
        }

        private void OnBlockBroken(int instanceId) => BlockBroken?.Invoke(instanceId);

        private void OnBlockShattered(Vector3 center, Vector3 size, MaterialKind kind) => BlockShattered?.Invoke(center, size, kind);

        private void OnModeChanged(SandboxMode mode)
        {
            if (mode == SandboxMode.Launch) ArmForLaunch();
            else RestoreLayout();
        }

        // Same launch again: put everything back as placed, then arm it.
        private void OnLaunchRestarted()
        {
            RestoreLayout();
            ArmForLaunch();
        }

        private void ArmForLaunch()
        {
            // Make sure physics queries (neighbour checks) see the latest placed positions.
            Physics.SyncTransforms();
            foreach (var block in blocks.Values) block.EnterLaunch();
        }

        // The layout is the truth: clear debris, make blocks whole and put everything back.
        private void RestoreLayout()
        {
            debrisPool.ReleaseAll();
            foreach (var block in blocks.Values) block.ResetState();
            foreach (var charge in charges.Values) charge.ResetState();
            foreach (var placed in builder.Layout.Objects) Move(placed);
        }

        private void Move(PlacedObject placed)
        {
            if (!views.TryGetValue(placed.InstanceId, out var view)) return;
            if (!builder.Catalog.TryGet(placed.ObjectId, out var spec)) return;

            ComputePose(spec, placed.Position, placed.Rotation, cellSize, out var position, out var rotation);
            view.transform.SetPositionAndRotation(position, rotation);
        }

        private void Despawn(int instanceId)
        {
            if (!views.TryGetValue(instanceId, out var view)) return;
            views.Remove(instanceId);
            if (blocks.TryGetValue(instanceId, out var block))
            {
                block.Broken -= OnBlockBroken;
                block.Shattered -= OnBlockShattered;
                blocks.Remove(instanceId);
            }
            charges.Remove(instanceId);
            Destroy(view.gameObject);
        }
    }
}
