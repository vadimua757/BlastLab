using System;
using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Presentation;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// Checks the challenge levels against the object catalog and the placement settings (BlastLab ▸ Validate Challenges):
    /// every level builds, its start structure fits without overlaps, has targets and no charges, its thresholds are in
    /// order and its allowed charges are charges. Used by the menu, the authoring window and EditMode tests.
    /// <see cref="Warnings(ChallengeCatalogConfig)"/> lists what does not block shipping (a covered target marker).
    /// </summary>
    public static class ChallengeCatalogValidator
    {
        public const string PlacementSettingsPath = "Assets/_BlastLab/ScriptableObjects/PlacementSettings.asset";

        [MenuItem("BlastLab/Validate Challenges")]
        public static void ValidateFromMenu()
        {
            var problems = Validate();
            if (problems.Count == 0) Debug.Log("BlastLab: challenges are valid.");
            else Debug.LogWarning("BlastLab: challenge problems:\n- " + string.Join("\n- ", problems));

            var catalog = AssetDatabase.LoadAssetAtPath<ChallengeCatalogConfig>(ChallengeAssetBuilder.CatalogPath);
            var warnings = catalog != null ? Warnings(catalog) : new List<string>();
            if (warnings.Count > 0) Debug.LogWarning("BlastLab: challenge warnings:\n- " + string.Join("\n- ", warnings));
        }

        /// <summary>
        /// Things that do not stop the catalog from shipping but look wrong in the game (a target with an object
        /// directly on top hides its marker). Empty when nothing is found or the levels cannot be read.
        /// </summary>
        public static List<string> Warnings(ChallengeCatalogConfig catalog)
        {
            var warnings = new List<string>();
            foreach (var level in catalog.Levels)
                if (level != null) warnings.AddRange(LevelWarnings(level));
            return warnings;
        }

        /// <summary>Warnings of one level (see <see cref="Warnings(ChallengeCatalogConfig)"/>).</summary>
        public static List<string> LevelWarnings(ChallengeConfig level)
        {
            var warnings = new List<string>();
            var objects = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(ObjectAuthoring.CatalogPath);
            if (objects == null) return warnings;
            try
            {
                foreach (var warning in ChallengeValidator.Warnings(level.ToSpec(), objects.BuildCatalog()))
                    warnings.Add($"{level.name}: {warning}");
            }
            catch (Exception)
            {
                // Broken level data is reported by Validate.
            }
            return warnings;
        }

        /// <summary>Human-readable problems of the catalog asset; empty when everything is fine.</summary>
        public static List<string> Validate()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ChallengeCatalogConfig>(ChallengeAssetBuilder.CatalogPath);
            if (catalog == null) return new List<string> { $"Challenge catalog not found at {ChallengeAssetBuilder.CatalogPath}." };
            return Validate(catalog);
        }

        public static List<string> Validate(ChallengeCatalogConfig catalog)
        {
            var problems = new List<string>();
            if (!TryCreateRules(problems, out var rules)) return problems;
            if (catalog.Levels.Count == 0) problems.Add($"{catalog.name}: no levels.");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var level in catalog.Levels)
            {
                if (level == null)
                {
                    problems.Add($"{catalog.name}: empty slot.");
                    continue;
                }
                if (!ids.Add(level.Id)) problems.Add($"{level.name}: duplicate id '{level.Id}'.");
                problems.AddRange(ValidateLevel(level, rules));
            }

            if (problems.Count == 0)
            {
                try
                {
                    catalog.BuildCatalog();
                }
                catch (Exception e)
                {
                    problems.Add($"{catalog.name}: {e.Message}");
                }
            }
            return problems;
        }

        /// <summary>Problems of one level (the authoring window shows them live).</summary>
        public static List<string> ValidateLevel(ChallengeConfig level)
        {
            var problems = new List<string>();
            if (TryCreateRules(problems, out var rules)) problems.AddRange(ValidateLevel(level, rules));
            return problems;
        }

        private static List<string> ValidateLevel(ChallengeConfig level, PlacementRules rules)
        {
            var problems = new List<string>();
            if (!ObjectId.IsValid(level.Id)) problems.Add($"{level.name}: invalid id '{level.Id}'.");
            if (string.IsNullOrWhiteSpace(level.DisplayName)) problems.Add($"{level.name}: display name is empty.");
            if (level.MaxCharges < ChallengeConfig.MinCharges || level.MaxCharges > ChallengeConfig.MaxChargeLimit)
                problems.Add($"{level.name}: charge limit must be {ChallengeConfig.MinCharges}–{ChallengeConfig.MaxChargeLimit}.");

            ChallengeSpec spec;
            try
            {
                spec = level.ToSpec();
            }
            catch (Exception e)
            {
                problems.Add($"{level.name}: {e.Message}");
                return problems;
            }

            foreach (var error in ChallengeValidator.Validate(spec, rules)) problems.Add($"{level.name}: {error}");
            if (spec.RequiredTargets < 1) problems.Add($"{level.name}: no target has to be knocked down.");
            return problems;
        }

        private static bool TryCreateRules(List<string> problems, out PlacementRules rules)
        {
            rules = null;
            var objects = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(ObjectAuthoring.CatalogPath);
            var placement = AssetDatabase.LoadAssetAtPath<PlacementSettings>(PlacementSettingsPath);
            if (objects == null) problems.Add($"Object catalog not found at {ObjectAuthoring.CatalogPath}.");
            if (placement == null) problems.Add($"Placement settings not found at {PlacementSettingsPath}.");
            if (objects == null || placement == null) return false;
            try
            {
                rules = placement.CreateRules(objects.BuildCatalog());
                return true;
            }
            catch (Exception e)
            {
                problems.Add($"Object catalog: {e.Message}");
                return false;
            }
        }
    }
}
