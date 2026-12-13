using System.Collections.Generic;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// Merges boards into fewer break pieces (TASK 015) so an object stays within the piece limit: while there are more
    /// groups than the target, the adjacent parallel pair with the smallest total width is merged (ties: lower priority
    /// value first, then lower indices). Boards are boxes in the object's space; "parallel" = same long and thin axis,
    /// "adjacent" = side by side in one layer with at most <c>maxGap</c> between them. Pure and deterministic.
    /// </summary>
    public static class PlankGrouper
    {
        private const float Epsilon = 1e-4f;

        /// <summary>
        /// Groups of board indices (each board in exactly one group, groups in order of their first board, indices
        /// ascending). Stops above <paramref name="target"/> when no more pairs can be merged.
        /// Only boards with the same <paramref name="priority"/> are merged (for example one pallet); null = all equal.
        /// </summary>
        public static int[][] Group(IReadOnlyList<Bounds> boards, int target, IReadOnlyList<float> priority = null, float maxGap = 0.15f)
        {
            var groups = new List<Item>();
            for (var i = 0; i < boards.Count; i++)
            {
                var size = boards[i].size;
                LongAndThin(size, out var longAxis, out var thinAxis);
                groups.Add(new Item
                {
                    Bounds = boards[i],
                    Members = new List<int> { i },
                    LongAxis = longAxis,
                    ThinAxis = thinAxis,
                    Priority = priority != null ? priority[i] : 0f,
                });
            }

            while (groups.Count > Mathf.Max(1, target))
            {
                var bestA = -1;
                var bestB = -1;
                var bestWidth = float.PositiveInfinity;
                var bestPriority = float.PositiveInfinity;
                for (var a = 0; a < groups.Count; a++)
                for (var b = a + 1; b < groups.Count; b++)
                {
                    if (!CanMerge(groups[a], groups[b], maxGap)) continue;
                    var width = Width(groups[a]) + Width(groups[b]);
                    var pairPriority = groups[a].Priority;
                    var better = width < bestWidth - Epsilon
                        || (width <= bestWidth + Epsilon && pairPriority < bestPriority - Epsilon);
                    if (!better) continue;
                    bestA = a;
                    bestB = b;
                    bestWidth = width;
                    bestPriority = pairPriority;
                }
                if (bestA < 0) break;

                var merged = groups[bestA];
                merged.Bounds.Encapsulate(groups[bestB].Bounds);
                merged.Members.AddRange(groups[bestB].Members);
                merged.Members.Sort();
                groups[bestA] = merged;
                groups.RemoveAt(bestB);
            }

            groups.Sort((x, y) => x.Members[0].CompareTo(y.Members[0]));
            var result = new int[groups.Count][];
            for (var i = 0; i < groups.Count; i++) result[i] = groups[i].Members.ToArray();
            return result;
        }

        private struct Item
        {
            public Bounds Bounds;
            public List<int> Members;
            public int LongAxis;
            public int ThinAxis;
            public float Priority;
        }

        // Long = largest extent, thin = smallest (x before y before z on ties, so equal boards agree).
        private static void LongAndThin(Vector3 size, out int longAxis, out int thinAxis)
        {
            longAxis = 0;
            thinAxis = 0;
            for (var axis = 1; axis < 3; axis++)
            {
                if (size[axis] > size[longAxis] + Epsilon) longAxis = axis;
                if (size[axis] < size[thinAxis] - Epsilon) thinAxis = axis;
            }
            if (thinAxis == longAxis) thinAxis = (longAxis + 1) % 3;
        }

        private static int WidthAxis(Item item) => 3 - item.LongAxis - item.ThinAxis;

        private static float Width(Item item) => item.Bounds.size[WidthAxis(item)];

        private static bool CanMerge(Item a, Item b, float maxGap)
        {
            if (a.LongAxis != b.LongAxis || a.ThinAxis != b.ThinAxis) return false;
            if (Mathf.Abs(a.Priority - b.Priority) > Epsilon) return false;
            if (!Overlap(a.Bounds, b.Bounds, a.LongAxis, Epsilon)) return false;   // side by side along their length
            if (!Overlap(a.Bounds, b.Bounds, a.ThinAxis, Epsilon)) return false;   // in the same layer
            return Gap(a.Bounds, b.Bounds, WidthAxis(a)) <= maxGap + Epsilon;
        }

        private static bool Overlap(Bounds a, Bounds b, int axis, float tolerance) =>
            a.min[axis] < b.max[axis] + tolerance && b.min[axis] < a.max[axis] + tolerance;

        private static float Gap(Bounds a, Bounds b, int axis) =>
            Mathf.Max(0f, Mathf.Max(a.min[axis] - b.max[axis], b.min[axis] - a.max[axis]));
    }
}
