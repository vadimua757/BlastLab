using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Translucent preview of where an object would go: green where it fits, red where it does not.
    /// One copy per catalog item, created on first use (colliders off, Ignore Raycast layer) and reused afterwards,
    /// so showing and moving the preview does not allocate.
    /// </summary>
    public sealed class GhostPreview
    {
        private const int IgnoreRaycastLayer = 2;

        private readonly Dictionary<ObjectId, Ghost> ghosts = new Dictionary<ObjectId, Ghost>();
        private readonly Transform parent;
        private readonly ObjectCatalogConfig catalog;
        private readonly Material validMaterial;
        private readonly Material invalidMaterial;
        private readonly float cellSize;

        private Ghost active;

        public GhostPreview(Transform parent, ObjectCatalogConfig catalog, Material validMaterial, Material invalidMaterial, float cellSize)
        {
            this.parent = parent;
            this.catalog = catalog;
            this.validMaterial = validMaterial;
            this.invalidMaterial = invalidMaterial;
            this.cellSize = cellSize;
        }

        /// <summary>A preview is shown right now.</summary>
        public bool IsVisible => active != null && active.Root.activeSelf;

        /// <summary>Whether the shown preview is the "fits" colour (meaningless while hidden).</summary>
        public bool IsValid => active != null && active.Valid;

        /// <summary>The shown preview object (tests and debugging), or null.</summary>
        public GameObject ActiveObject => IsVisible ? active.Root : null;

        public void Show(ObjectSpec spec, GridVector cell, GridRotation rotation, bool valid)
        {
            var ghost = GetGhost(spec.Id);
            if (ghost == null) return;
            if (active != null && active != ghost) active.Root.SetActive(false);
            active = ghost;

            SandboxView.ComputePose(spec, cell, rotation, cellSize, out var position, out var worldRotation);
            ghost.Root.transform.SetPositionAndRotation(position, worldRotation);
            ghost.SetValid(valid, validMaterial, invalidMaterial);
            if (!ghost.Root.activeSelf) ghost.Root.SetActive(true);
        }

        public void Hide()
        {
            if (active != null && active.Root.activeSelf) active.Root.SetActive(false);
        }

        private Ghost GetGhost(ObjectId id)
        {
            if (ghosts.TryGetValue(id, out var ghost)) return ghost;
            if (catalog == null || !catalog.TryGetConfig(id, out var config) || config.Prefab == null) return null;

            var root = Object.Instantiate(config.Prefab, parent);
            root.name = "Ghost_" + id;
            foreach (var collider in root.GetComponentsInChildren<Collider>()) collider.enabled = false;
            SetLayerRecursively(root.transform, IgnoreRaycastLayer);

            ghost = new Ghost(root, root.GetComponentsInChildren<Renderer>());
            ghosts.Add(id, ghost);
            return ghost;
        }

        private static void SetLayerRecursively(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            for (var i = 0; i < root.childCount; i++) SetLayerRecursively(root.GetChild(i), layer);
        }

        private sealed class Ghost
        {
            private readonly Renderer[] renderers;
            private bool? lastValid;

            public Ghost(GameObject root, Renderer[] renderers)
            {
                Root = root;
                this.renderers = renderers;
            }

            public GameObject Root { get; }

            public bool Valid => lastValid == true;

            public void SetValid(bool valid, Material validLook, Material invalidLook)
            {
                if (lastValid == valid) return;
                lastValid = valid;
                var material = valid ? validLook : invalidLook;
                foreach (var renderer in renderers) renderer.sharedMaterial = material;
            }
        }
    }
}
