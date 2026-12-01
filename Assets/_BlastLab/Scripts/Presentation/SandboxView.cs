using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Keeps scene objects in sync with the layout: spawns, moves and removes them when <see cref="SandboxBuilder"/>
    /// reports a change. Never changes the layout itself.
    /// </summary>
    public sealed class SandboxView : MonoBehaviour
    {
        [Tooltip("Parent for spawned objects. Defaults to this transform.")]
        [SerializeField] private Transform objectsRoot;

        private readonly Dictionary<int, PlacedObjectView> views = new Dictionary<int, PlacedObjectView>();
        private SandboxBuilder builder;
        private ObjectCatalogConfig catalog;
        private float cellSize;

        public int SpawnedCount => views.Count;

        public void Initialize(SandboxBuilder sandboxBuilder, ObjectCatalogConfig catalogConfig, float gridCellSize)
        {
            builder = sandboxBuilder;
            catalog = catalogConfig;
            cellSize = gridCellSize;
            if (objectsRoot == null) objectsRoot = transform;

            builder.ObjectAdded += Spawn;
            builder.ObjectMoved += Move;
            builder.ObjectRemoved += Despawn;

            foreach (var placed in builder.Layout.Objects) Spawn(placed);
        }

        private void OnDestroy()
        {
            if (builder == null) return;
            builder.ObjectAdded -= Spawn;
            builder.ObjectMoved -= Move;
            builder.ObjectRemoved -= Despawn;
        }

        public bool TryGetView(int instanceId, out PlacedObjectView view) => views.TryGetValue(instanceId, out view);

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
            Move(placed);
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
            Destroy(view.gameObject);
        }
    }
}
