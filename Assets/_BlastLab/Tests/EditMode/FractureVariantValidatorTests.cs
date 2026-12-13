using System.Collections.Generic;
using System.Reflection;
using BlastLab.Editor;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>TASK 015: Validate Catalog checks side variants, the chip reserve inputs and wood splinters/chips.</summary>
    public class FractureVariantValidatorTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var item in created)
                if (item != null) Object.DestroyImmediate(item);
            created.Clear();
        }

        private T Track<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }

        // Fragments 0–3: single boards of 0.25 each; 4: a whole wall panel of 1.0; 5: another 1.0 panel.
        private FractureSet Set(params FractureSet.Variant[] variants)
        {
            var set = Track(ScriptableObject.CreateInstance<FractureSet>());
            var fragments = new FractureSet.Fragment[6];
            for (var i = 0; i < 4; i++) fragments[i].volume = 0.25f;
            fragments[4].volume = 1f;
            fragments[5].volume = 1f;
            set.SetFragments(fragments);
            set.SetVariants(variants);
            return set;
        }

        private static FractureSet.Variant Variant(string name, Vector3 facing, params int[] fragments) =>
            new FractureSet.Variant { name = name, facing = facing, fragments = fragments };

        private static List<string> Check(FractureSet set)
        {
            var problems = new List<string>();
            CatalogValidator.ValidateVariants("shed", set, problems);
            return problems;
        }

        [Test]
        public void GoodVariants_AndNoVariants_Pass()
        {
            CollectionAssert.IsEmpty(Check(Set()));
            CollectionAssert.IsEmpty(Check(Set(
                Variant("+X", Vector3.right, 0, 1, 2, 3, 5),   // near wall as boards + far panel = 2.0
                Variant("-X", Vector3.left, 4, 5))));          // both panels = 2.0
            CollectionAssert.IsEmpty(Check(null));
        }

        [Test]
        public void EmptyVariant_IsReported()
        {
            StringAssert.Contains("has no pieces", string.Join("\n", Check(Set(Variant("+X", Vector3.right, 4, 5), Variant("-X", Vector3.left)))));
        }

        [Test]
        public void BadOrRepeatedIndex_IsReported()
        {
            StringAssert.Contains("uses fragment 9", string.Join("\n", Check(Set(Variant("+X", Vector3.right, 4, 9)))));
            StringAssert.Contains("uses fragment -1", string.Join("\n", Check(Set(Variant("+X", Vector3.right, -1, 4)))));
            StringAssert.Contains("twice", string.Join("\n", Check(Set(Variant("+X", Vector3.right, 4, 4)))));
        }

        [Test]
        public void VariantVolume_MustMatchWithinTwoPercent()
        {
            var problems = Check(Set(Variant("+X", Vector3.right, 4, 5), Variant("-X", Vector3.left, 0, 1, 2, 5)));
            StringAssert.Contains("volume", string.Join("\n", problems), "1.75 vs 2.0");
            CollectionAssert.IsEmpty(Check(Set(Variant("+X", Vector3.right, 4, 5), Variant("-X", Vector3.left, 5, 0, 1, 2, 3))));
        }

        private MaterialKindSettings Kinds(params MaterialKindSettings.Kind[] kinds)
        {
            var settings = Track(ScriptableObject.CreateInstance<MaterialKindSettings>());
            typeof(MaterialKindSettings).GetField("kinds", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(settings, kinds);
            return settings;
        }

        private FractureSet ChipSet(int count, float size)
        {
            var mesh = Track(new Mesh { name = "Chip" });
            mesh.vertices = new[] { Vector3.zero, new Vector3(size, 0f, 0f), new Vector3(0f, size * 0.5f, 0f) };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.RecalculateBounds();
            var chips = new FractureSet.Fragment[count];
            for (var i = 0; i < count; i++) chips[i] = new FractureSet.Fragment { mesh = mesh, localScale = Vector3.one, volume = 0.0005f };
            var set = Track(ScriptableObject.CreateInstance<FractureSet>());
            set.SetFragments(chips);
            return set;
        }

        private SplinterLook Look(int maxLive)
        {
            var mesh = Track(new Mesh { name = "Splinter" });
            return new SplinterLook
            {
                meshes = new[] { mesh },
                material = Track(new Material(Shader.Find("Hidden/InternalErrorShader"))),
                lifetime = 1.5f,
                maxLive = maxLive,
            };
        }

        private static List<string> Splinters(MaterialKindSettings kinds, VfxSettings vfx, List<string> warnings)
        {
            var problems = new List<string>();
            CatalogValidator.ValidateSplinters(kinds, vfx, problems, warnings);
            return problems;
        }

        [Test]
        public void WoodWithoutAnySplinterData_IsOnlyAWarning()
        {
            var warnings = new List<string>();
            CollectionAssert.IsEmpty(Splinters(Kinds(new MaterialKindSettings.Kind { kind = MaterialKind.Wood, density = 1f }), null, warnings));
            Assert.AreEqual(1, warnings.Count);
            StringAssert.Contains("Wood", warnings[0]);
        }

        [Test]
        public void WoodHalfSetUp_IsAProblem_FullySetUpPasses()
        {
            var warnings = new List<string>();
            var noChips = Splinters(Kinds(new MaterialKindSettings.Kind { kind = MaterialKind.Wood, splinters = Look(150) }), null, warnings);
            StringAssert.Contains("no chip set", string.Join("\n", noChips));

            var noSplinters = Splinters(Kinds(new MaterialKindSettings.Kind { kind = MaterialKind.Wood, chipSet = ChipSet(3, 0.1f) }), null, warnings);
            StringAssert.Contains("splinters need", string.Join("\n", noSplinters));

            var tooMany = Splinters(Kinds(new MaterialKindSettings.Kind { kind = MaterialKind.Wood, splinters = Look(150), chipSet = ChipSet(6, 0.1f) }), null, warnings);
            StringAssert.Contains("6 pieces", string.Join("\n", tooMany));

            var tooBig = Splinters(Kinds(new MaterialKindSettings.Kind { kind = MaterialKind.Wood, splinters = Look(150), chipSet = ChipSet(3, 0.5f) }), null, warnings);
            StringAssert.Contains("at most", string.Join("\n", tooBig));

            CollectionAssert.IsEmpty(Splinters(Kinds(new MaterialKindSettings.Kind { kind = MaterialKind.Wood, splinters = Look(150), chipSet = ChipSet(3, 0.1f) }), null, warnings));
        }

        [Test]
        public void LiveCaps_MustFitTheSceneBudget()
        {
            var vfx = Track(ScriptableObject.CreateInstance<VfxSettings>()); // 400 by default
            var kinds = Kinds(
                new MaterialKindSettings.Kind { kind = MaterialKind.Wood, splinters = Look(300), chipSet = ChipSet(3, 0.1f) },
                new MaterialKindSettings.Kind { kind = MaterialKind.Concrete, splinters = Look(200) });
            StringAssert.Contains("add up to 500", string.Join("\n", Splinters(kinds, vfx, null)));
        }

        [Test]
        public void PieceLimit_ComesFromDestructionSettings_SlabKeepsItsLegacyLimit()
        {
            var settings = Track(ScriptableObject.CreateInstance<DestructionSettings>());
            Assert.AreEqual(settings.MaxPiecesPerObject, YardBudgets.PieceLimit("block_cube", settings));
            Assert.AreEqual(24, YardBudgets.PieceLimit("block_cube", null), "fallback");
            Assert.AreEqual(28, YardBudgets.PieceLimit("block_slab", settings));
            Assert.AreEqual(settings.MaxPiecesPerObject - settings.MinChipReserve, YardBudgets.BreakPieceTarget(settings));
            Assert.AreEqual(22, YardBudgets.BreakPieceTarget(settings), "24 pieces, 2 kept for chips");
            var asset = YardBudgets.LoadDestructionSettings();
            Assert.IsNotNull(asset);
            Assert.AreEqual(asset.MaxPiecesPerObject, YardBudgets.PieceLimit("prop_fence_wood"));
        }
    }
}
