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
        [Tooltip("Challenge levels: shown above every target object (no collider). Empty = targets are not marked.")]
        [SerializeField] private GameObject targetMarkerPrefab;
        [Tooltip("Gap between the top of a target and its marker, world units.")]
        [SerializeField, Min(0f)] private float targetMarkerGap = 0.35f;

        private readonly Dictionary<int, PlacedObjectView> views = new Dictionary<int, PlacedObjectView>();
        private readonly Dictionary<int, DestructibleBlock> blocks = new Dictionary<int, DestructibleBlock>();
        private readonly Dictionary<int, BlastCharge> charges = new Dictionary<int, BlastCharge>();
        // Target markers (challenge levels, a handful): instance id, marker (child of the target), half target height.
        private readonly List<int> markerIds = new List<int>();
        private readonly List<Transform> markers = new List<Transform>();
        private readonly List<float> markerHalfHeights = new List<float>();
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

        /// <summary>Raised when a strong hit chips a block without breaking it: point, outward normal, strength 0..1, kind.</summary>
        public event Action<Vector3, Vector3, float, MaterialKind> BlockChipped;

        public int SpawnedCount => views.Count;

        /// <summary>The layout shown (challenge authoring captures it); null before <see cref="Initialize"/>.</summary>
        public SandboxLayout CurrentLayout => builder?.Layout;

        /// <summary>Target markers currently spawned (challenge levels).</summary>
        public int TargetMarkerCount => markers.Count;

        /// <summary>Squared speed of the fastest awake, unbroken block (0 if none). Does not allocate.</summary>
        public float MaxAwakeBlockSpeedSqr()
        {
            var max = 0f;
            foreach (var block in blocks.Values)
            {
                var speed = block.SpeedSqr;
                if (speed > max) max = speed;
            }
            return max;
        }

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

        /// <summary>
        /// World bounds of the layout as placed (grid footprints, not the moving bodies): false when it is empty.
        /// Used to frame the camera on a challenge level.
        /// </summary>
        public bool TryGetLayoutBounds(out Bounds bounds)
        {
            bounds = default;
            if (builder == null) return false;
            var any = false;
            var objects = builder.Layout.Objects;
            for (var i = 0; i < objects.Count; i++)
            {
                var placed = objects[i];
                if (!builder.Catalog.TryGet(placed.ObjectId, out var spec)) continue;
                var footprint = spec.GetFootprint(placed.Rotation);
                var size = new Vector3(footprint.X, footprint.Y, footprint.Z) * cellSize;
                var pivot = GridPlacementMath.PivotPosition(placed.Position, footprint, cellSize);
                var box = new Bounds(pivot + Vector3.up * (size.y * 0.5f), size);
                if (any) bounds.Encapsulate(box);
                else bounds = box;
                any = true;
            }
            return any;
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
                var tierIntegrity = integrityTable.MaxFor(spec.Durability);

                // Multi-part objects: one integrity shared by the block (breaking) and its parts model (body stages).
                PartAssembly assembly = null;
                var hasAssembly = config.Assembly != null && instance.TryGetComponent(out assembly)
                    && assembly.PartCount == config.Assembly.Parts.Count; // mismatch: Validate Catalog reports it, object breaks whole
                if (!hasAssembly && config.Assembly != null)
                    UnityEngine.Debug.LogWarning($"BlastLab: '{config.Id}' has an assembly config but its prefab has no matching PartAssembly; it breaks whole. Run Validate Catalog.", instance);
                var integrity = new BlockIntegrity(hasAssembly ? config.Assembly.BodyIntegrityFor(tierIntegrity) : tierIntegrity);

                block.Initialize(placed.InstanceId, integrity, spec.Size, cellSize,
                    debrisPool, destructionSettings, config.Fracture, materialKinds.Get(config.MaterialKind));
                if (hasAssembly && assembly.Initialize(config.Assembly, integrity, tierIntegrity, debrisPool, materialKinds,
                        destructionSettings))
                {
                    block.AttachAssembly(assembly);
                    assembly.PartShattered += OnBlockShattered; // glass: same pooled sparkle and sound as a break
                }
                block.Broken += OnBlockBroken;
                block.Shattered += OnBlockShattered;
                block.Chipped += OnBlockChipped;
                blocks[placed.InstanceId] = block;
            }

            Move(placed);
            if (placed.IsTarget) AddTargetMarker(placed.InstanceId, instance, spec);
        }

        // A marker floats above the target and goes away with it (child object: hidden when the target breaks).
        private void AddTargetMarker(int instanceId, GameObject instance, ObjectSpec spec)
        {
            if (targetMarkerPrefab == null || spec == null) return;
            var marker = Instantiate(targetMarkerPrefab, instance.transform).transform;
            marker.name = "TargetMarker";
            markerIds.Add(instanceId);
            markers.Add(marker);
            markerHalfHeights.Add(spec.Size.Y * cellSize * 0.5f);
            PlaceMarker(markers.Count - 1);
        }

        // Markers stay upright above their target while it tilts or topples: a few transforms, no allocations.
        private void LateUpdate()
        {
            for (var i = 0; i < markers.Count; i++)
                if (markers[i].parent.gameObject.activeInHierarchy) PlaceMarker(i);
        }

        // World up from the target's centre: above its top when upright, never inside it when tilted.
        private void PlaceMarker(int index)
        {
            var owner = markers[index].parent;
            var halfHeight = markerHalfHeights[index];
            var center = owner.position + owner.rotation * new Vector3(0f, halfHeight, 0f);
            markers[index].SetPositionAndRotation(center + Vector3.up * (halfHeight + targetMarkerGap), Quaternion.identity);
        }

        private void RemoveTargetMarker(int instanceId)
        {
            var index = markerIds.IndexOf(instanceId);
            if (index < 0) return;
            markerIds.RemoveAt(index);
            markers.RemoveAt(index);
            markerHalfHeights.RemoveAt(index);
        }

        private void OnBlockBroken(int instanceId) => BlockBroken?.Invoke(instanceId);

        private void OnBlockShattered(Vector3 center, Vector3 size, MaterialKind kind) => BlockShattered?.Invoke(center, size, kind);

        private void OnBlockChipped(Vector3 point, Vector3 normal, float strength, MaterialKind kind) =>
            BlockChipped?.Invoke(point, normal, strength, kind);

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
                block.Chipped -= OnBlockChipped;
                if (block.Assembly != null) block.Assembly.PartShattered -= OnBlockShattered;
                blocks.Remove(instanceId);
            }
            charges.Remove(instanceId);
            RemoveTargetMarker(instanceId);
            Destroy(view.gameObject);
        }
    }
}
