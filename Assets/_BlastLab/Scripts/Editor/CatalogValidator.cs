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
        public const string VfxSettingsPath = "Assets/_BlastLab/ScriptableObjects/VfxSettings.asset";

        /// <summary>Allowed difference between the volumes of a fracture set's side variants (TASK 015).</summary>
        public const float VariantVolumeTolerance = 0.02f;

        /// <summary>Wood chips: pieces in the chip set and their largest size in metres (TASK 015).</summary>
        public const int MinWoodChips = 2;
        public const int MaxWoodChips = 4;
        public const float MaxChipSize = 0.2f;

        [MenuItem("BlastLab/Validate Catalog")]
        public static void ValidateFromMenu()
        {
            var warnings = new List<string>();
            var problems = Validate(warnings);
            if (warnings.Count > 0) Debug.LogWarning("BlastLab: catalog notes:\n- " + string.Join("\n- ", warnings));
            if (problems.Count == 0) Debug.Log("BlastLab: catalog is valid.");
            else Debug.LogWarning("BlastLab: catalog problems:\n- " + string.Join("\n- ", problems));
        }

        /// <summary>
        /// Human-readable problems; empty when everything is fine. <paramref name="warnings"/> (optional) gets notes that do
        /// not fail the check, such as wood that has no splinters or chips yet.
        /// </summary>
        public static List<string> Validate(List<string> warnings = null)
        {
            var problems = new List<string>();
            var settings = YardBudgets.LoadDestructionSettings();
            if (settings == null) problems.Add($"DestructionSettings not found at {YardBudgets.DestructionSettingsPath}.");
            var kinds = AssetDatabase.LoadAssetAtPath<MaterialKindSettings>(MaterialKindSettingsPath);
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

                // The largest break (side variant) + detached parts + the chip reserve of materials with chips.
                var pieceLimit = YardBudgets.PieceLimit(config.Id, settings);
                var hasChips = kinds != null && kinds.Has(config.MaterialKind) && kinds.Get(config.MaterialKind).HasChips;
                var chipReserve = hasChips ? YardBudgets.ChipReserve(settings) : 0;
                var pieces = (config.Fracture != null ? config.Fracture.MaxPiecesPerBreak : 0)
                    + (config.Assembly != null ? config.Assembly.PieceCount : 0);
                if (pieces + chipReserve > pieceLimit)
                    problems.Add(chipReserve > 0
                        ? $"{name}: {pieces} break pieces (detached parts included) + {chipReserve} chip reserve, budget {pieceLimit}."
                        : $"{name}: {pieces} break pieces (detached parts included), budget {pieceLimit}.");
                ValidateVariants(name, config.Fracture, problems);

                ValidateAssembly(name, config.Prefab, config.Assembly, problems);

                if (YardBudgets.TryGetTriangleBudget(config.Id, out var triangleBudget))
                {
                    var triangles = CountTriangles(config.Prefab);
                    if (triangles > triangleBudget) problems.Add($"{name}: {triangles} triangles, budget {triangleBudget}.");
                }
            }

            ValidateMaterialKinds(problems);
            ValidateSplinters(kinds, AssetDatabase.LoadAssetAtPath<VfxSettings>(VfxSettingsPath), problems, warnings);
            return problems;
        }

        /// <summary>
        /// Side variants of a fracture set (TASK 015): each non-empty, indices valid and used once per variant, and every
        /// variant's volume within <see cref="VariantVolumeTolerance"/> of the first variant's (each must make the whole
        /// object). A set without variants is not checked.
        /// </summary>
        public static void ValidateVariants(string name, FractureSet set, List<string> problems)
        {
            if (set == null || !set.HasVariants) return;
            var fragments = set.Fragments;
            var variants = set.Variants;
            var used = new HashSet<int>();
            var reference = -1f;
            for (var v = 0; v < variants.Count; v++)
            {
                var variant = variants[v];
                var label = string.IsNullOrEmpty(variant.name) ? v.ToString() : variant.name;
                if (variant.fragments == null || variant.fragments.Length == 0)
                {
                    problems.Add($"{name}: variant {label} has no pieces.");
                    continue;
                }

                used.Clear();
                var volume = 0f;
                var valid = true;
                foreach (var index in variant.fragments)
                {
                    if (index < 0 || index >= fragments.Count)
                    {
                        problems.Add($"{name}: variant {label} uses fragment {index}, the set has {fragments.Count}.");
                        valid = false;
                        continue;
                    }
                    if (!used.Add(index))
                    {
                        problems.Add($"{name}: variant {label} uses fragment {index} twice.");
                        valid = false;
                        continue;
                    }
                    volume += fragments[index].volume;
                }
                if (!valid) continue;

                if (reference < 0f) reference = volume;
                else if (reference > 0f && Mathf.Abs(volume - reference) > reference * VariantVolumeTolerance)
                    problems.Add($"{name}: variant {label} volume {volume:0.###} differs from the first variant's {reference:0.###} by more than {VariantVolumeTolerance:P0}.");
            }
        }

        /// <summary>
        /// Splinters and chips (TASK 015). Wood must have splinter meshes, a material and a chip set of
        /// <see cref="MinWoodChips"/>–<see cref="MaxWoodChips"/> small pieces once any of that is set; while wood has none of
        /// it yet, only a warning is added. Any kind's chip set must have meshes and small pieces; the kinds' live splinter
        /// caps together must fit <see cref="VfxSettings.MaxSplinterParticles"/>.
        /// </summary>
        public static void ValidateSplinters(MaterialKindSettings kinds, VfxSettings vfx, List<string> problems, List<string> warnings)
        {
            if (kinds == null) return;
            var liveTotal = 0;
            foreach (MaterialKind kind in Enum.GetValues(typeof(MaterialKind)))
            {
                if (!kinds.Has(kind)) continue;
                var settings = kinds.Get(kind);
                var look = settings.splinters;
                var hasAnySplinterData = look.material != null || (look.meshes != null && look.meshes.Length > 0);

                if (kind == MaterialKind.Wood)
                {
                    if (!hasAnySplinterData && settings.chipSet == null)
                        warnings?.Add("MaterialKindSettings: Wood has no splinters and no chip set yet (TASK 015 tech-art).");
                    else
                    {
                        if (!look.IsEnabled) problems.Add("MaterialKindSettings: Wood splinters need at least one mesh and a material.");
                        if (settings.chipSet == null) problems.Add("MaterialKindSettings: Wood has no chip set.");
                        else if (settings.chipSet.Fragments.Count < MinWoodChips || settings.chipSet.Fragments.Count > MaxWoodChips)
                            problems.Add($"MaterialKindSettings: Wood chip set has {settings.chipSet.Fragments.Count} pieces, expected {MinWoodChips}–{MaxWoodChips}.");
                    }
                }

                if (look.IsEnabled)
                {
                    liveTotal += look.maxLive;
                    if (look.maxLive <= 0) problems.Add($"MaterialKindSettings: {kind} splinters need a live cap (maxLive).");
                    if (look.lifetime <= 0f || look.lifetime > 2.5f) problems.Add($"MaterialKindSettings: {kind} splinter lifetime must be 0–2.5 s.");
                }
                if (settings.chipSet != null) ValidateChipSet(kind, settings.chipSet, problems);
            }

            if (vfx != null && liveTotal > vfx.MaxSplinterParticles)
                problems.Add($"MaterialKindSettings: splinter live caps add up to {liveTotal}, VfxSettings allows {vfx.MaxSplinterParticles}.");
        }

        private static void ValidateChipSet(MaterialKind kind, FractureSet chipSet, List<string> problems)
        {
            var chips = chipSet.Fragments;
            if (chips.Count == 0) problems.Add($"MaterialKindSettings: {kind} chip set {chipSet.name} is empty.");
            for (var i = 0; i < chips.Count; i++)
            {
                var chip = chips[i];
                if (chip.mesh == null)
                {
                    problems.Add($"MaterialKindSettings: {kind} chip {i} has no mesh.");
                    continue;
                }
                var size = Vector3.Scale(chip.mesh.bounds.size, chip.localScale);
                var largest = Mathf.Max(Mathf.Abs(size.x), Mathf.Max(Mathf.Abs(size.y), Mathf.Abs(size.z)));
                if (largest > MaxChipSize) problems.Add($"MaterialKindSettings: {kind} chip {i} is {largest:0.##} m, at most {MaxChipSize} m.");
                if (chip.volume <= 0f) problems.Add($"MaterialKindSettings: {kind} chip {i} has no volume (mass).");
            }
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
