using System.Collections.Generic;
using System.Linq;
using BlastLab.Editor;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>
    /// TASK 015.2: the shed's side variants (owner decision 6) from <see cref="YardPropsBuilder.DescribeShed"/>: deterministic,
    /// every board and part exactly once per variant, within the piece target, the door whole, the near wall in boards,
    /// the far walls as panels, the roof as two slopes; and the written fracture set matches the description.
    /// </summary>
    public class YardLayoutTests
    {
        private const string ShedFracturePath = "Assets/_BlastLab/ScriptableObjects/Fracture/block_shed_wood_Fracture.asset";

        private static readonly (string Wall, Vector3 Facing)[] Sides =
        {
            ("front", new Vector3(0f, 0f, -1f)),
            ("back", new Vector3(0f, 0f, 1f)),
            ("left", new Vector3(-1f, 0f, 0f)),
            ("right", new Vector3(1f, 0f, 0f)),
        };

        private static ShedLayout layout;

        private static ShedLayout Layout => layout ?? (layout = YardPropsBuilder.DescribeShed());

        [Test]
        public void DescribeShed_TwiceGivesTheSameLayout()
        {
            var first = YardPropsBuilder.DescribeShed().Describe();
            var second = YardPropsBuilder.DescribeShed().Describe();
            Assert.AreEqual(first, second);
        }

        [Test]
        public void Layout_HasAllWallBoards_AndEveryFragmentIsUsed()
        {
            Assert.AreEqual(68, Layout.Boards.Length, "14 front + 18 back + 2 × 18 gable boards (the 4 short header boards are one part)");
            Assert.AreEqual(Layout.Parts.Length, Layout.Parts.Distinct().Count(), "part names are unique");
            Assert.AreEqual(Layout.Fragments.Length, Layout.Fragments.Select(f => f.Name).Distinct().Count(), "fragment names are unique");
            var used = new HashSet<int>(Layout.Variants.SelectMany(v => v.Fragments));
            Assert.AreEqual(Layout.Fragments.Length, used.Count, "every fragment belongs to some variant");
        }

        [Test]
        public void EveryVariant_CoversEveryBoardAndPartExactlyOnce()
        {
            foreach (var variant in Layout.Variants)
            {
                var boards = variant.Fragments.SelectMany(i => Layout.Fragments[i].Boards).ToList();
                CollectionAssert.AreEquivalent(Layout.Boards, boards, $"{variant.Name}: boards");
                var parts = variant.Fragments.SelectMany(i => Layout.Fragments[i].Parts).ToList();
                CollectionAssert.AreEquivalent(Layout.Parts, parts, $"{variant.Name}: parts");
                CollectionAssert.AllItemsAreUnique(variant.Fragments, $"{variant.Name}: fragment used twice");
            }
        }

        [Test]
        public void EveryVariant_HasTheSameVolume()
        {
            var reference = Layout.Variants[0].Fragments.Sum(i => Layout.Fragments[i].Volume);
            foreach (var variant in Layout.Variants)
                Assert.AreEqual(reference, variant.Fragments.Sum(i => Layout.Fragments[i].Volume), reference * 1e-4f, variant.Name);
        }

        [Test]
        public void EveryVariant_FitsThePieceTarget_OfTheSettings()
        {
            var settings = YardBudgets.LoadDestructionSettings();
            Assert.IsNotNull(settings);
            var target = settings.MaxPiecesPerObject - settings.MinChipReserve;
            Assert.AreEqual(target, Layout.PieceTarget);
            Assert.LessOrEqual(target, 22, "24 − 2 chip reserve");
            foreach (var variant in Layout.Variants)
                Assert.LessOrEqual(variant.Fragments.Length, target, variant.Name);
        }

        [Test]
        public void Door_IsOnePiece_TheSameInEveryVariant()
        {
            var door = Layout.Fragments[Layout.DoorFragment];
            Assert.AreEqual("door", door.Name);
            CollectionAssert.AreEqual(new[] { "door" }, door.Parts);
            foreach (var variant in Layout.Variants)
                Assert.AreEqual(1, variant.Fragments.Count(i => Layout.Fragments[i].Parts.Contains("door")), variant.Name);
            foreach (var variant in Layout.Variants)
                CollectionAssert.Contains(variant.Fragments, Layout.DoorFragment, variant.Name);
        }

        [Test]
        public void Variants_FaceTheFourSides_NearWallInBoards_FarWallsAsPanels_RoofInTwoSlopes()
        {
            Assert.AreEqual(Sides.Length, Layout.Variants.Length);
            for (var v = 0; v < Sides.Length; v++)
            {
                var variant = Layout.Variants[v];
                Assert.AreEqual(Sides[v].Wall, variant.Name);
                Assert.AreEqual(Sides[v].Facing, variant.Facing);

                var fragments = variant.Fragments.Select(i => Layout.Fragments[i]).ToList();
                var nearSingles = fragments.Count(f => f.Wall == variant.Name && f.Boards.Length == 1 && f.Parts.Length == 1);
                Assert.That(nearSingles, Is.InRange(14, 18), $"{variant.Name}: near wall as single boards");

                foreach (var (wall, _) in Sides)
                {
                    if (wall == variant.Name) continue;
                    var panels = fragments.Where(f => f.Wall == wall).ToList();
                    Assert.That(panels.Count, Is.InRange(1, 2), $"{variant.Name}: far wall {wall} as 1–2 panels");
                }

                var roof = fragments.Where(f => f.Wall.StartsWith("roof_")).ToList();
                Assert.AreEqual(2, roof.Count, $"{variant.Name}: two roof slopes");
                Assert.AreEqual(1, roof.Count(f => f.Parts.Contains("ridge_cap")), $"{variant.Name}: the ridge rides on one slope");
            }
        }

        [Test]
        public void NearWallBoards_ArePlankShaped()
        {
            foreach (var variant in Layout.Variants)
            foreach (var index in variant.Fragments)
            {
                var f = Layout.Fragments[index];
                if (f.Wall != variant.Name || f.Parts.Length != 1) continue;
                var sides = new[] { f.Size.x, f.Size.y, f.Size.z }.OrderBy(s => s).ToArray();
                Assert.LessOrEqual(sides[0], 0.05f, $"{f.Name}: thin");
                Assert.LessOrEqual(sides[1], 0.25f, $"{f.Name}: narrow");
                var gable = f.Wall == "left" || f.Wall == "right";
                Assert.That(sides[2], Is.InRange(1.5f, gable ? 2.9f : 2.1f), $"{f.Name}: wall-high (gable boards reach the roof line)");
            }
        }

        // One box collider per pool piece: in each variant the wall pieces' boxes (prefab space; roof slopes are tilted and
        // left out) must not overlap, or the near-wall boards spawn inside a frame or panel and are pushed out.
        [Test]
        public void WallPieceColliders_DoNotOverlap_InAnyVariant()
        {
            const float tolerance = 0.001f;
            foreach (var variant in Layout.Variants)
            {
                var boxes = variant.Fragments.Select(i => Layout.Fragments[i]).Where(f => !f.Wall.StartsWith("roof_")).ToList();
                foreach (var f in boxes) Assert.AreEqual(Quaternion.identity, f.Rotation, $"{f.Name}: wall pieces are not rotated");
                for (var a = 0; a < boxes.Count; a++)
                for (var b = a + 1; b < boxes.Count; b++)
                {
                    var depth = Penetration(Box(boxes[a]), Box(boxes[b]));
                    Assert.LessOrEqual(depth, tolerance, $"{variant.Name}: {boxes[a].Name} and {boxes[b].Name} colliders overlap by {depth:0.###} m");
                }
            }
        }

        [Test]
        public void NearWallFrame_ColliderIsTheRailSlab_NotTheWholeWall()
        {
            foreach (var wall in new[] { "front", "back", "left", "right" })
            {
                var frame = Layout.Fragments.Single(f => f.Name == wall + "_frame");
                var thin = Mathf.Min(frame.ColliderSize.x, frame.ColliderSize.z);
                Assert.LessOrEqual(thin, 0.08f, $"{wall}_frame: collider {frame.ColliderSize} reaches into the board layer");
                Assert.Less(frame.ColliderSize.y, 2.05f, $"{wall}_frame: collider height");
            }
        }

        private static Bounds Box(ShedLayout.Fragment f) => new Bounds(f.Position + f.ColliderCenter, f.ColliderSize);

        private static float Penetration(Bounds a, Bounds b)
        {
            var depth = float.MaxValue;
            for (var axis = 0; axis < 3; axis++)
                depth = Mathf.Min(depth, Mathf.Min(a.max[axis], b.max[axis]) - Mathf.Max(a.min[axis], b.min[axis]));
            return Mathf.Max(0f, depth);
        }

        [Test]
        public void WrittenFractureSet_MatchesTheDescription()
        {
            var set = AssetDatabase.LoadAssetAtPath<FractureSet>(ShedFracturePath);
            Assert.IsNotNull(set, "run BlastLab ▸ Build Yard Props");
            Assert.AreEqual(Layout.Fragments.Length, set.Fragments.Count, "fragments");
            Assert.AreEqual(Layout.Variants.Length, set.Variants.Count, "variants");
            for (var i = 0; i < Layout.Fragments.Length; i++)
            {
                Assert.AreEqual("block_shed_wood_" + Layout.Fragments[i].Name, set.Fragments[i].mesh.name, $"fragment {i}");
                Assert.AreEqual(Layout.Fragments[i].Volume, set.Fragments[i].volume, 1e-4f, $"fragment {i} volume");
                var size = Vector3.Max(Layout.Fragments[i].ColliderSize, Vector3.one * 0.02f);
                Assert.Less((size - set.Fragments[i].colliderSize).magnitude, 1e-4f, $"fragment {i} collider size");
                Assert.Less((Layout.Fragments[i].ColliderCenter - set.Fragments[i].colliderCenter).magnitude, 1e-3f, $"fragment {i} collider centre");
            }
            for (var v = 0; v < Layout.Variants.Length; v++)
            {
                Assert.AreEqual(Layout.Variants[v].Name, set.Variants[v].name);
                Assert.AreEqual(Layout.Variants[v].Facing, set.Variants[v].facing);
                CollectionAssert.AreEqual(Layout.Variants[v].Fragments, set.Variants[v].fragments, Layout.Variants[v].Name);
            }

            var problems = new List<string>();
            CatalogValidator.ValidateVariants("block_shed_wood", set, problems);
            CollectionAssert.IsEmpty(problems);
            for (var v = 0; v < Sides.Length; v++)
                Assert.AreEqual(v, set.PickVariant(Sides[v].Facing * 2f + Vector3.up * 0.5f), $"a hit from {Sides[v].Wall} picks its variant");
        }

        [Test]
        public void IntactModel_KeepsItsTriangles()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_BlastLab/Art/Models/Yard/block_shed_wood.asset");
            Assert.IsNotNull(mesh);
            var triangles = 0;
            for (var s = 0; s < mesh.subMeshCount; s++) triangles += (int)mesh.GetIndexCount(s) / 3;
            Assert.AreEqual(Layout.IntactTriangles, triangles, "the intact model is the 014a panels, unchanged");
        }
    }
}
