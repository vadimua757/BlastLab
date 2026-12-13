using System.Collections.Generic;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>TASK 015: the break variant follows the side that was hit; a set without variants uses all its fragments.</summary>
    public class FractureVariantPickerTests
    {
        private static readonly Vector3[] Sides = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

        [Test]
        public void Pick_ChoosesTheFacingClosestToTheHitDirection()
        {
            Assert.AreEqual(0, FractureVariantPicker.Pick(new Vector3(2f, 0f, 0.3f), Sides));
            Assert.AreEqual(1, FractureVariantPicker.Pick(new Vector3(-1f, 0f, -0.2f), Sides));
            Assert.AreEqual(2, FractureVariantPicker.Pick(new Vector3(0.1f, 0f, 3f), Sides));
            Assert.AreEqual(3, FractureVariantPicker.Pick(new Vector3(0.4f, 0f, -1f), Sides));
        }

        [Test]
        public void Pick_IgnoresHeight_AndUnnormalisedFacings()
        {
            Assert.AreEqual(1, FractureVariantPicker.Pick(new Vector3(-0.2f, 50f, 0f), Sides), "only the horizontal part counts");
            var scaled = new[] { new Vector3(5f, 3f, 0f), new Vector3(0f, -2f, 0.5f) };
            Assert.AreEqual(1, FractureVariantPicker.Pick(new Vector3(0.1f, 0f, 1f), scaled));
        }

        [Test]
        public void Pick_FallsBackToZero()
        {
            Assert.AreEqual(0, FractureVariantPicker.Pick(Vector3.zero, Sides), "no hit");
            Assert.AreEqual(0, FractureVariantPicker.Pick(Vector3.up * 3f, Sides), "straight from above");
            Assert.AreEqual(0, FractureVariantPicker.Pick(Vector3.left, new Vector3[0]));
            Assert.AreEqual(0, FractureVariantPicker.Pick(Vector3.left, null));
            Assert.AreEqual(0, FractureVariantPicker.Pick(new Vector3(float.NaN, 0f, 0f), Sides));
        }

        [Test]
        public void Pick_TiesKeepTheLowerIndex_AndIsDeterministic()
        {
            var same = new List<Vector3> { Vector3.right, Vector3.right, Vector3.left };
            Assert.AreEqual(0, FractureVariantPicker.Pick(Vector3.right, same));
            var diagonal = new Vector3(1f, 0f, 1f);
            Assert.AreEqual(0, FractureVariantPicker.Pick(diagonal, Sides), "right and forward tie: lower index");
            for (var i = 0; i < 5; i++) Assert.AreEqual(2, FractureVariantPicker.Pick(new Vector3(0.3f, 0f, 1f), Sides));
        }

        [Test]
        public void FractureSet_WithoutVariants_UsesAllFragments()
        {
            var set = ScriptableObject.CreateInstance<FractureSet>();
            try
            {
                set.SetFragments(new FractureSet.Fragment[5]);
                Assert.IsFalse(set.HasVariants);
                Assert.AreEqual(1, set.VariantCount);
                Assert.AreEqual(0, set.PickVariant(Vector3.left));
                Assert.AreEqual(5, set.CountOf(0));
                Assert.AreEqual(5, set.MaxPiecesPerBreak);
                for (var i = 0; i < 5; i++) Assert.AreEqual(i, set.FragmentIndex(0, i));
            }
            finally
            {
                Object.DestroyImmediate(set);
            }
        }

        [Test]
        public void FractureSet_WithVariants_PicksBySide_AndCountsItsPieces()
        {
            var set = ScriptableObject.CreateInstance<FractureSet>();
            try
            {
                set.SetFragments(new FractureSet.Fragment[6]);
                set.SetVariants(new[]
                {
                    new FractureSet.Variant { name = "+X", facing = Vector3.right, fragments = new[] { 0, 1, 2, 5 } },
                    new FractureSet.Variant { name = "-X", facing = Vector3.left, fragments = new[] { 3, 4 } },
                });
                Assert.IsTrue(set.HasVariants);
                Assert.AreEqual(2, set.VariantCount);
                Assert.AreEqual(0, set.PickVariant(new Vector3(1f, 0f, 0.2f)));
                Assert.AreEqual(1, set.PickVariant(new Vector3(-1f, 1f, 0f)));
                Assert.AreEqual(0, set.PickVariant(Vector3.zero));
                Assert.AreEqual(4, set.CountOf(0));
                Assert.AreEqual(2, set.CountOf(1));
                Assert.AreEqual(0, set.CountOf(7), "invalid index");
                Assert.AreEqual(4, set.MaxPiecesPerBreak);
                Assert.AreEqual(5, set.FragmentIndex(0, 3));
                Assert.AreEqual(4, set.FragmentIndex(1, 1));

                set.SetVariants(null);
                Assert.IsFalse(set.HasVariants, "null variants = all fragments again");
                Assert.AreEqual(6, set.MaxPiecesPerBreak);
            }
            finally
            {
                Object.DestroyImmediate(set);
            }
        }
    }
}
