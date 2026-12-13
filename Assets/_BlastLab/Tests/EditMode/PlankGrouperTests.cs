using System.Collections.Generic;
using System.Linq;
using BlastLab.Editor;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>TASK 015: pallet boards are merged side by side, smallest first and lower pallets first, deterministically.</summary>
    public class PlankGrouperTests
    {
        private const float BoardWidth = 0.1f;
        private const float BoardSpacing = 0.2325f;

        // Three pallets like block_plank: 9 deck boards along Z (spaced in X), 3 bottom boards along Z, 3 stringers along X.
        private static void Pallets(out List<Bounds> boards, out List<float> priority)
        {
            boards = new List<Bounds>();
            priority = new List<float>();
            for (var p = 0; p < 3; p++)
            {
                var y = p * 0.165f;
                for (var i = -4; i <= 4; i++) Add(boards, priority, new Vector3(i * BoardSpacing, y + 0.121f, 0f), new Vector3(BoardWidth, 0.02f, 1f), y);
                for (var i = -1; i <= 1; i++) Add(boards, priority, new Vector3(i * 0.93f, y + 0.01f, 0f), new Vector3(BoardWidth, 0.02f, 1f), y);
                for (var i = -1; i <= 1; i++) Add(boards, priority, new Vector3(0f, y + 0.065f, i * 0.45f), new Vector3(2f, 0.09f, 0.08f), y);
            }
        }

        private static void Add(List<Bounds> boards, List<float> priority, Vector3 center, Vector3 size, float pallet)
        {
            boards.Add(new Bounds(center, size));
            priority.Add(pallet);
        }

        [Test]
        public void Pallets_AreReducedToTheTarget_EachBoardOnce()
        {
            Pallets(out var boards, out var priority);
            Assert.AreEqual(45, boards.Count);
            var groups = PlankGrouper.Group(boards, 22, priority, 0.25f);

            Assert.AreEqual(22, groups.Length);
            var all = groups.SelectMany(g => g).OrderBy(i => i).ToArray();
            CollectionAssert.AreEqual(Enumerable.Range(0, 45).ToArray(), all, "every board in exactly one group");
            foreach (var group in groups)
            {
                CollectionAssert.IsOrdered(group);
                var pallets = group.Select(i => priority[i]).Distinct().Count();
                Assert.AreEqual(1, pallets, "groups never span two pallets");
            }
        }

        [Test]
        public void OnlyDeckBoardsMerge_StringersAndFarBottomBoardsStaySingle()
        {
            Pallets(out var boards, out var priority);
            var groups = PlankGrouper.Group(boards, 22, priority, 0.25f);
            for (var p = 0; p < 3; p++)
            {
                for (var k = 9; k < 15; k++)
                {
                    var board = p * 15 + k;
                    var group = groups.Single(g => g.Contains(board));
                    Assert.AreEqual(1, group.Length, $"board {board} (bottom/stringer) stays single");
                }
            }
        }

        [Test]
        public void LowerPalletsMergeFirst_OnTies()
        {
            Pallets(out var boards, out var priority);
            // 45 -> 41: four merges of equal width; all of them in the lowest pallet.
            var groups = PlankGrouper.Group(boards, 41, priority, 0.25f);
            Assert.AreEqual(41, groups.Length);
            var merged = groups.Where(g => g.Length > 1).ToList();
            Assert.AreEqual(4, merged.Count);
            foreach (var group in merged) Assert.IsTrue(group.All(i => i < 9), "deck boards of the lowest pallet");
        }

        [Test]
        public void SmallestPairsMergeFirst_ThenLowerPallets()
        {
            Pallets(out var boards, out var priority);
            // 45 -> 33: single deck boards pair up first in every pallet (12 merges of the smallest width).
            var groups = PlankGrouper.Group(boards, 33, priority, 0.25f);
            for (var p = 0; p < 3; p++)
            {
                var deck = groups.Where(g => g.All(i => i / 15 == p && i % 15 < 9)).Select(g => g.Length).OrderBy(n => n).ToArray();
                CollectionAssert.AreEqual(new[] { 1, 2, 2, 2, 2 }, deck, $"pallet {p} deck after the first round");
            }

            // 45 -> 22: 23 merges, only deck boards can merge (24 possible); the upper pallet keeps its deck in two pieces.
            groups = PlankGrouper.Group(boards, 22, priority, 0.25f);
            var top = groups.Where(g => g.All(i => i / 15 == 2 && i % 15 < 9)).Select(g => g.Length).OrderBy(n => n).ToArray();
            CollectionAssert.AreEqual(new[] { 4, 5 }, top);
            Assert.AreEqual(1, groups.Count(g => g.All(i => i / 15 == 0 && i % 15 < 9)), "lowest pallet's deck merged first");
        }

        [Test]
        public void SameInput_SameGroups()
        {
            Pallets(out var boards, out var priority);
            var first = PlankGrouper.Group(boards, 22, priority, 0.25f);
            var second = PlankGrouper.Group(boards, 22, priority, 0.25f);
            Assert.AreEqual(first.Length, second.Length);
            for (var i = 0; i < first.Length; i++) CollectionAssert.AreEqual(first[i], second[i]);
        }

        [Test]
        public void NothingToMerge_ReturnsSingles_AndTargetAboveCountChangesNothing()
        {
            var far = new List<Bounds> { new Bounds(Vector3.zero, new Vector3(0.1f, 0.02f, 1f)), new Bounds(Vector3.right * 3f, new Vector3(0.1f, 0.02f, 1f)) };
            Assert.AreEqual(2, PlankGrouper.Group(far, 1).Length, "too far apart: not merged");
            var crossed = new List<Bounds> { new Bounds(Vector3.zero, new Vector3(0.1f, 0.02f, 1f)), new Bounds(new Vector3(0.15f, 0f, 0f), new Vector3(1f, 0.02f, 0.1f)) };
            Assert.AreEqual(2, PlankGrouper.Group(crossed, 1).Length, "not parallel: not merged");
            var near = new List<Bounds> { new Bounds(Vector3.zero, new Vector3(0.1f, 0.02f, 1f)), new Bounds(Vector3.right * 0.15f, new Vector3(0.1f, 0.02f, 1f)) };
            Assert.AreEqual(2, PlankGrouper.Group(near, 5).Length);
            Assert.AreEqual(1, PlankGrouper.Group(near, 1).Length);
            Assert.AreEqual(0, PlankGrouper.Group(new List<Bounds>(), 3).Length);
        }
    }
}
