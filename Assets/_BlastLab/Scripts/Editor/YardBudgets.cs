using System.Collections.Generic;

namespace BlastLab.Editor
{
    /// <summary>
    /// Content budgets checked by <see cref="CatalogValidator"/> (TASK 014): break pieces per object and triangles of the
    /// yard props on Mali-G68 class phones. Ids not in the triangle table are not checked for triangles.
    /// </summary>
    public static class YardBudgets
    {
        /// <summary>Most break pieces one object may have (detached parts included); keeps the shared debris pool readable.</summary>
        public const int MaxPiecesPerObject = 24;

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

        /// <summary>Triangle budget of the whole prefab (all its meshes) for <paramref name="id"/>; false if it has none.</summary>
        public static bool TryGetTriangleBudget(string id, out int triangles) => Triangles.TryGetValue(id, out triangles);

        /// <summary>Most break pieces allowed for <paramref name="id"/>.</summary>
        public static int PieceLimit(string id) =>
            id != null && LegacyPieceLimits.TryGetValue(id, out var limit) ? limit : MaxPiecesPerObject;
    }
}
