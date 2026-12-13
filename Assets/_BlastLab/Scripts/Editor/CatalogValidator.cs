using System;
using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>Checks the catalog for the mistakes that break objects in the game (BlastLab ▸ Validate Catalog).</summary>
    public static class CatalogValidator
    {
        public const string MaterialKindSettingsPath = "Assets/_BlastLab/ScriptableObjects/MaterialKindSettings.asset";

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

                var pieceLimit = YardBudgets.PieceLimit(config.Id);
                var pieces = (config.Fracture != null ? config.Fracture.Fragments.Count : 0)
                    + (config.Assembly != null ? config.Assembly.PieceCount : 0);
                if (pieces > pieceLimit)
                    problems.Add($"{name}: {pieces} break pieces (detached parts included), budget {pieceLimit}.");

                ValidateAssembly(name, config.Prefab, config.Assembly, problems);

                if (YardBudgets.TryGetTriangleBudget(config.Id, out var triangleBudget))
                {
                    var triangles = CountTriangles(config.Prefab);
                    if (triangles > triangleBudget) problems.Add($"{name}: {triangles} triangles, budget {triangleBudget}.");
                }
            }

            ValidateMaterialKinds(problems);
            return problems;
        }

        /// <summary>
        /// Multi-part objects: the prefab's <see cref="PartAssembly"/> must match <paramref name="assembly"/> (one renderer per
        /// part, each on its own child), the root must hold the only collider (a BoxCollider, so a blast hits the object
        /// once), and dent stage meshes must keep the intact body's vertex count. A prefab with a PartAssembly but no
        /// assembly config is reported too (its parts would never come off).
        /// </summary>
        public static void ValidateAssembly(string name, GameObject prefab, AssemblyConfig assembly, List<string> problems)
        {
            if (prefab == null) return;
            var partAssembly = prefab.GetComponent<PartAssembly>();
            if (assembly == null)
            {
                if (partAssembly != null) problems.Add($"{name}: prefab has a PartAssembly but the config has no assembly.");
                return;
            }
            if (partAssembly == null)
            {
                problems.Add($"{name}: assembly {assembly.name} needs a PartAssembly on the prefab root.");
                return;
            }

            if ((prefab.transform.localScale - Vector3.one).sqrMagnitude > 1e-6f)
                problems.Add($"{name}: prefab root scale must be 1 (part boxes are in root space).");

            var colliders = prefab.GetComponentsInChildren<Collider>(true);
            if (colliders.Length != 1 || !(colliders[0] is BoxCollider) || colliders[0].gameObject != prefab)
                problems.Add($"{name}: a multi-part object needs exactly one collider, a BoxCollider on the root ({colliders.Length} found).");

            var parts = assembly.Parts;
            if (partAssembly.PartCount != parts.Count)
                problems.Add($"{name}: {partAssembly.PartCount} part renderers for {parts.Count} assembly parts.");

            var bodyFilter = partAssembly.BodyFilter;
            if (bodyFilter == null || bodyFilter.sharedMesh == null) problems.Add($"{name}: PartAssembly has no body mesh.");

            var seen = new HashSet<GameObject>();
            for (var i = 0; i < partAssembly.PartCount; i++)
            {
                var renderer = partAssembly.GetPartRenderer(i);
                if (renderer == null)
                {
                    problems.Add($"{name}: part renderer {i} is empty.");
                    continue;
                }
                var owner = renderer.gameObject;
                if (owner == prefab || (bodyFilter != null && owner == bodyFilter.gameObject) || !owner.transform.IsChildOf(prefab.transform))
                    problems.Add($"{name}: part renderer {i} must be on its own child object (it is hidden when the part goes).");
                else if (!seen.Add(owner))
                    problems.Add($"{name}: part renderer {i} shares its object with another part.");
            }

            for (var i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                var label = part != null && !string.IsNullOrEmpty(part.name) ? part.name : i.ToString();
                if (part == null || part.pieces == null || part.pieces.Length == 0)
                {
                    problems.Add($"{name}: part {label} has no pieces.");
                    continue;
                }
                for (var p = 0; p < part.pieces.Length; p++)
                    if (part.pieces[p].mesh == null) problems.Add($"{name}: part {label} piece {p} has no mesh.");
                if (part.kind == AssemblyPartKind.Glass && part.material != MaterialKind.Glass)
                    problems.Add($"{name}: glass part {label} should use MaterialKind.Glass.");
            }

            var stages = assembly.StageFractions;
            for (var i = 0; i < stages.Count; i++)
            {
                if (!(stages[i] > 0f && stages[i] < 1f) || (i > 0 && !(stages[i] < stages[i - 1])))
                {
                    problems.Add($"{name}: stage fractions must be strictly descending, each between 0 and 1.");
                    break;
                }
            }

            var meshes = assembly.BodyStageMeshes;
            if (meshes.Count != 0 && meshes.Count != stages.Count)
                problems.Add($"{name}: {meshes.Count} stage meshes for {stages.Count} stages.");
            var intact = bodyFilter != null ? bodyFilter.sharedMesh : null;
            for (var i = 0; i < meshes.Count; i++)
            {
                if (meshes[i] == null) problems.Add($"{name}: stage mesh {i + 1} is empty.");
                else if (intact != null && meshes[i].vertexCount != intact.vertexCount)
                    problems.Add($"{name}: stage mesh {i + 1} has {meshes[i].vertexCount} vertices, the body has {intact.vertexCount}.");
            }
        }

        /// <summary>Every <see cref="MaterialKind"/> needs an entry in MaterialKindSettings (pieces, dust, sound).</summary>
        private static void ValidateMaterialKinds(List<string> problems)
        {
            var kinds = AssetDatabase.LoadAssetAtPath<MaterialKindSettings>(MaterialKindSettingsPath);
            if (kinds == null)
            {
                problems.Add($"MaterialKindSettings not found at {MaterialKindSettingsPath}.");
                return;
            }
            foreach (MaterialKind kind in Enum.GetValues(typeof(MaterialKind)))
                if (!kinds.Has(kind)) problems.Add($"MaterialKindSettings: no entry for {kind}.");
        }

        /// <summary>Triangles of every mesh in the prefab (all sub-meshes, inactive children included).</summary>
        public static int CountTriangles(GameObject prefab)
        {
            long indices = 0;
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                for (var sub = 0; sub < mesh.subMeshCount; sub++)
                    if (mesh.GetTopology(sub) == MeshTopology.Triangles) indices += mesh.GetIndexCount(sub);
            }
            foreach (var skinned in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skinned.sharedMesh;
                if (mesh == null) continue;
                for (var sub = 0; sub < mesh.subMeshCount; sub++)
                    if (mesh.GetTopology(sub) == MeshTopology.Triangles) indices += mesh.GetIndexCount(sub);
            }
            return (int)(indices / 3);
        }
    }
}
