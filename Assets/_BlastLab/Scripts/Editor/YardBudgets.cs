using System.Collections.Generic;
using BlastLab.Simulation;
using UnityEditor;

namespace BlastLab.Editor
{
    /// <summary>
    /// Content budgets checked by <see cref="CatalogValidator"/> (TASK 014): break pieces per object and triangles of the
    /// yard props on Mali-G68 class phones. Ids not in the triangle table are not checked for triangles.
    /// TASK 015: the piece limit comes from <see cref="DestructionSettings.MaxPiecesPerObject"/> (the same number the game
    /// uses for chips); <see cref="DefaultMaxPiecesPerObject"/> is only the fallback when the settings asset is missing.
    /// </summary>
    public static class YardBudgets
    {
        public const string DestructionSettingsPath = "Assets/_BlastLab/ScriptableObjects/DestructionSettings.asset";

        /// <summary>Fallback piece limit when no <see cref="DestructionSettings"/> is given.</summary>
        public const int DefaultMaxPiecesPerObject = 24;

        /// <summary>Fallback chip reserve when no <see cref="DestructionSettings"/> is given.</summary>
        public const int DefaultMinChipReserve = 2;

        private static readonly Dictionary<string, int> Triangles = new Dictionary<string, int>
        {
            { "prop_car_sedan", 6000 },
            { "prop_bicycle", 2500 },
            { "block_shed_wood", 5000 },
            { "prop_fence_wood", 1500 },
            { "prop_mailbox", 800 },
        };

        // Objects made before the piece budget existed, with the count they shipped with.
        private static readonly Dictionary<string, int> LegacyPieceLimits = new Dictionary<string, int>
        {
            { "block_slab", 28 }, // cement bags: one piece per bag
        };

        /// <summary>The project's destruction settings (null when the asset is missing).</summary>
        public static DestructionSettings LoadDestructionSettings() =>
            AssetDatabase.LoadAssetAtPath<DestructionSettings>(DestructionSettingsPath);

        /// <summary>Triangle budget of the whole prefab (all its meshes) for <paramref name="id"/>; false if it has none.</summary>
        public static bool TryGetTriangleBudget(string id, out int triangles) => Triangles.TryGetValue(id, out triangles);

        /// <summary>Most break pieces allowed for <paramref name="id"/>, from the project's destruction settings.</summary>
        public static int PieceLimit(string id) => PieceLimit(id, LoadDestructionSettings());

        /// <summary>
        /// Most break pieces allowed for <paramref name="id"/>: <see cref="DestructionSettings.MaxPiecesPerObject"/>
        /// (fallback <see cref="DefaultMaxPiecesPerObject"/> when <paramref name="settings"/> is null); legacy objects keep
        /// the count they shipped with.
        /// </summary>
        public static int PieceLimit(string id, DestructionSettings settings)
        {
            if (id != null && LegacyPieceLimits.TryGetValue(id, out var legacy)) return legacy;
            return settings != null ? settings.MaxPiecesPerObject : DefaultMaxPiecesPerObject;
        }

        /// <summary>Pieces kept free for physical chips on objects whose material has a chip set.</summary>
        public static int ChipReserve(DestructionSettings settings) =>
            settings != null ? settings.MinChipReserve : DefaultMinChipReserve;

        /// <summary>Break pieces a generated wooden object should have at most: the piece limit minus the chip reserve.</summary>
        public static int BreakPieceTarget(DestructionSettings settings) =>
            (settings != null ? settings.MaxPiecesPerObject : DefaultMaxPiecesPerObject) - ChipReserve(settings);
    }
}
