using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Presentation;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>Checks the catalog for the mistakes that break objects in the game (BlastLab ▸ Validate Catalog).</summary>
    public static class CatalogValidator
    {
        [MenuItem("BlastLab/Validate Catalog")]
        public static void ValidateFromMenu()
        {
            var problems = Validate();
            if (problems.Count == 0) Debug.Log("BlastLab: catalog is valid.");
            else Debug.LogWarning("BlastLab: catalog problems:\n- " + string.Join("\n- ", problems));
        }

        /// <summary>Human-readable problems; empty when everything is fine.</summary>
        public static List<string> Validate()
        {
            var problems = new List<string>();
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(ObjectAuthoring.CatalogPath);
            if (catalog == null)
            {
                problems.Add($"Catalog not found at {ObjectAuthoring.CatalogPath}.");
                return problems;
            }

            var ids = new HashSet<string>();
            foreach (var config in catalog.Objects)
            {
                if (config == null)
                {
                    problems.Add("Empty slot in the catalog.");
                    continue;
                }

                var name = string.IsNullOrEmpty(config.Id) ? config.name : config.Id;
                if (!ObjectId.IsValid(config.Id)) problems.Add($"{name}: invalid id.");
                else if (!ids.Add(config.Id)) problems.Add($"{name}: duplicate id.");
                if (string.IsNullOrWhiteSpace(config.DisplayName)) problems.Add($"{name}: display name is empty.");
                if (config.Icon == null) problems.Add($"{name}: no icon (BlastLab ▸ Rebuild Catalog Icons).");

                if (config.Prefab == null)
                {
                    problems.Add($"{name}: prefab is missing.");
                    continue;
                }

                var footprint = (Vector3)config.SizeInCells * ObjectAuthoring.CellSize;
                var box = config.Prefab.GetComponent<BoxCollider>();
                var sphere = config.Prefab.GetComponent<SphereCollider>();
                if (box == null && sphere == null) problems.Add($"{name}: prefab root needs a BoxCollider (footprint).");
                else if (box != null && (box.size - footprint).sqrMagnitude > 1e-4f)
                    problems.Add($"{name}: collider size {box.size} does not match the footprint {footprint}.");

                if (config.Category != ObjectCategory.Charge && (config.Fracture == null || config.Fracture.Fragments.Count == 0))
                    problems.Add($"{name}: no break pieces (BlastLab ▸ Generate Fracture Sets).");
            }
            return problems;
        }
    }
}
