using System;

namespace BlastLab.Simulation
{
    /// <summary>
    /// How many physical chips may appear now (TASK 015). Chips share the per-object piece limit with the break pieces
    /// (the pieces of the break are always kept free) and only use pool slots above the reserve, so they never push
    /// out other debris. Pure, no allocations.
    /// </summary>
    public static class ChipBudget
    {
        /// <param name="requested">Chips wanted.</param>
        /// <param name="pieceLimit">Most pieces one object may have in total.</param>
        /// <param name="piecesPerBreak">Pieces the object's break needs (or used), detached parts included.</param>
        /// <param name="chipsSpawned">Chips this object already made since its last reset.</param>
        /// <param name="poolFree">Free debris pool slots.</param>
        /// <param name="poolReserve">Free slots chips must leave for break pieces.</param>
        /// <param name="frameRemaining">Chips still allowed this frame.</param>
        /// <returns>Between 0 and <paramref name="requested"/>.</returns>
        public static int Allowed(int requested, int pieceLimit, int piecesPerBreak, int chipsSpawned, int poolFree,
            int poolReserve, int frameRemaining)
        {
            if (requested <= 0) return 0;
            var objectRoom = pieceLimit - Math.Max(0, piecesPerBreak) - Math.Max(0, chipsSpawned);
            var poolRoom = poolFree - Math.Max(0, poolReserve);
            var allowed = Math.Min(requested, Math.Min(objectRoom, Math.Min(poolRoom, frameRemaining)));
            return allowed > 0 ? allowed : 0;
        }
    }
}
