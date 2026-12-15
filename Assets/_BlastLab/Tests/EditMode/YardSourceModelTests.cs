using System;
using System.Collections.Generic;
using System.IO;
using BlastLab.Editor;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BlastLab.Tests
{
    /// <summary>
    /// TASK 016a: <see cref="YardSourceModel"/> joins an FBX hierarchy with its sidecar. Most tests build the hierarchy
    /// in memory (GameObjects with MeshFilter/MeshRenderer, materials named like the slots), so they run without Blender;
    /// the last ones load Art/Models/Yard/Source/prop_car_sedan.fbx and are ignored until it is exported.
    /// </summary>
    public class YardSourceModelTests
    {
        private const string SedanFbx = YardModelImportRules.SourceFolder + "prop_car_sedan.fbx";
        private static readonly string[] SedanSlots = { "Paint", "Rubber", "Accent" };

        private readonly List<Object> created = new List<Object>();
        private GameObject root;

        [SetUp]
        public void SetUp()
        {
            root = Track(new GameObject("prop_test"));
        }

        [TearDown]
        public void TearDown()
        {
            for (var i = created.Count - 1; i >= 0; i--)
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
        }

        [Test]
        public void ValidModel_PartsByNameWithSlotsFrameAndStages()
        {
            AddNode("hood", 1f, "Accent", "Paint");
            AddNode("body_front", 1f, "Paint");
            AddNode("body_front__dent2", 1f, "Paint");
            AddNode("body_front__dent1", 1f, "Paint");
            var manifest = Manifest(
                Part("body_front", "body"),
                Part("hood", "hood", frame: new Quaternion(0f, 0f, 0f, 2f)),
                Stage("body_front__dent2", "body_front", 2),
                Stage("body_front__dent1", "body_front", 1));

            var model = YardSourceModel.FromObjects(root, manifest, SedanSlots, "test");

            Assert.AreEqual("prop_test", model.Id);
            Assert.AreEqual(new[] { "body_front", "hood", "body_front__dent2", "body_front__dent1" }, Names(model.Parts), "sidecar order");
            var hood = model.Get("hood");
            Assert.AreEqual(1, hood.Index);
            Assert.AreEqual("hood", hood.Group);
            CollectionAssert.AreEqual(new[] { 2, 0 }, hood.SubmeshToSlot, "Accent -> 2, Paint -> 0");
            Assert.AreEqual(Quaternion.identity, hood.Frame, "frame normalised");
            Assert.AreSame(root.transform.Find("hood").GetComponent<MeshFilter>().sharedMesh, hood.Mesh);
            Assert.AreEqual(new[] { "body_front__dent1", "body_front__dent2" }, Names(model.StagesOf("body_front")));
            Assert.IsEmpty(model.StagesOf("hood"));
            Assert.IsFalse(model.TryGet("roof", out _));
            Assert.Throws<InvalidOperationException>(() => model.Get("roof"));
        }

        [Test]
        public void ShedFields_AreExposed()
        {
            AddNode("front_b00", 1f, "Main");
            var part = Part("front_b00", "");
            part.wall = "front";
            part.board = 0;
            var manifest = Manifest(part);
            manifest.slots = new[] { "Main", "Trim" };
            manifest.dims = new YardPartsManifestDims { wallHalf = 1.25f, boardThickness = 0.025f, wallHeight = 2.1f };
            var model = YardSourceModel.FromObjects(root, manifest, manifest.slots, "test");

            Assert.AreEqual("front", model.Get("front_b00").Wall);
            Assert.AreEqual(0, model.Get("front_b00").Board);
            Assert.IsTrue(model.Manifest.dims.IsSet);
        }

        [Test]
        public void NameOnlyInSidecar_Throws()
        {
            AddNode("hood", 1f, "Paint");
            ExpectError(Manifest(Part("hood", "hood"), Part("trunk", "trunk")), "'trunk' is in the sidecar but not in the FBX");
        }

        [Test]
        public void NameOnlyInFbx_Throws()
        {
            AddNode("hood", 1f, "Paint");
            AddNode("trunk", 1f, "Paint");
            ExpectError(Manifest(Part("hood", "hood")), "'trunk' is in the FBX but not in the sidecar");
        }

        [Test]
        public void DuplicateNodeName_Throws()
        {
            AddNode("hood", 1f, "Paint");
            AddNode("hood", 1f, "Paint");
            ExpectError(Manifest(Part("hood", "hood")), "'hood' is duplicated in the FBX");
        }

        [Test]
        public void DuplicateSidecarName_Throws()
        {
            AddNode("hood", 1f, "Paint");
            ExpectError(Manifest(Part("hood", "hood"), Part("hood", "hood")), "'hood' is duplicated in the sidecar");
        }

        [Test]
        public void UnknownMaterial_Throws()
        {
            AddNode("hood", 1f, "Chrome");
            ExpectError(Manifest(Part("hood", "hood")), "unknown material 'Chrome'");
        }

        [Test]
        public void MaterialNotDeclaredInSidecarSlots_Throws()
        {
            AddNode("hood", 1f, "Accent");
            var manifest = Manifest(Part("hood", "hood"));
            manifest.slots = new[] { "Paint", "Rubber" };
            ExpectError(manifest, "unknown material 'Accent'");
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void NonIdentityNode_Throws(int which)
        {
            var node = AddNode("hood", 1f, "Paint").transform;
            if (which == 0) node.localPosition = new Vector3(0f, 0.01f, 0f);
            if (which == 1) node.localRotation = Quaternion.Euler(0f, 1f, 0f);
            if (which == 2) node.localScale = new Vector3(1f, 1f, 1.01f);
            ExpectError(Manifest(Part("hood", "hood")), "'hood' transform is not identity");
        }

        [Test]
        public void NonIdentityRoot_Throws()
        {
            AddNode("hood", 1f, "Paint");
            root.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            ExpectError(Manifest(Part("hood", "hood")), "'prop_test' transform is not identity");
        }

        [Test]
        public void StageVertexCountDiffers_Throws()
        {
            AddNode("body_front", 1f, "Paint");
            AddNode("body_front__dent1", 1f, "Paint", "Paint"); // two sub-meshes = twice the vertices
            ExpectError(Manifest(Part("body_front", "body"), Stage("body_front__dent1", "body_front", 1)),
                "stage 'body_front__dent1' has 48 vertices, its basis 'body_front' has 24");
        }

        [Test]
        public void StageOfMissingBasis_Throws()
        {
            AddNode("body_front__dent1", 1f, "Paint");
            ExpectError(Manifest(Stage("body_front__dent1", "body_front", 1)), "missing basis 'body_front'");
        }

        [Test]
        public void MissingFrame_Throws()
        {
            AddNode("hood", 1f, "Paint");
            ExpectError(Manifest(Part("hood", "hood", frame: new Quaternion(0f, 0f, 0f, 0f))), "'hood' has no frame");
        }

        [Test]
        public void MissingFbxOrSidecar_Throws()
        {
            var noFbx = Assert.Throws<InvalidOperationException>(() =>
                YardSourceModel.Load(YardModelImportRules.SourceFolder + "no_such_model.fbx", SedanSlots));
            StringAssert.Contains("FBX not found", noFbx.Message);

            // An existing model asset with a sidecar path that does not exist.
            const string anyModel = "Assets/_BlastLab/Prefabs/Objects/prop_car_sedan.prefab";
            var noSidecar = Assert.Throws<InvalidOperationException>(() =>
                YardSourceModel.Load(anyModel, YardModelImportRules.SourceFolder + "no_such_model.parts.json", SedanSlots));
            StringAssert.Contains("sidecar not found", noSidecar.Message);
        }

        [Test]
        public void SidecarPath_IsNextToFbx()
        {
            Assert.AreEqual(YardModelImportRules.SourceFolder + "prop_car_sedan.parts.json", YardSourceModel.SidecarPathOf(SedanFbx));
        }

        // ---- Real export (needs Tools/Blender output) ----

        [Test]
        public void SedanFbx_LoadsWithSidecar()
        {
            RequireSedanFbx();
            var model = YardSourceModel.Load(SedanFbx, SedanSlots);

            Assert.AreEqual("prop_car_sedan", model.Id);
            Assert.IsNotEmpty(model.Parts);
            foreach (var part in model.Parts)
            {
                Assert.IsTrue(part.Mesh.isReadable, $"{part.Name}: mesh must be readable");
                Assert.AreEqual(part.Data.triangles, part.Mesh.triangles.Length / 3, $"{part.Name}: triangles in sidecar vs FBX");
            }
        }

        private static void RequireSedanFbx()
        {
            if (!File.Exists(SedanFbx)) Assert.Ignore($"{SedanFbx} is not exported yet (TASK 016a, tech-artist: Tools/Blender).");
        }

        // ---- Helpers ----

        private void ExpectError(YardPartsManifest manifest, string fragment)
        {
            var exception = Assert.Throws<InvalidOperationException>(() => YardSourceModel.FromObjects(root, manifest, SedanSlots, "test.fbx"));
            StringAssert.Contains(fragment, exception.Message);
            StringAssert.Contains("test.fbx", exception.Message);
        }

        // A child node with an unwelded box per material (24 vertices each), one sub-mesh per material.
        private GameObject AddNode(string name, float size, params string[] materials)
        {
            var builder = new LowPolyMesh(materials.Length);
            for (var s = 0; s < materials.Length; s++) builder.AddBox(Matrix4x4.Translate(Vector3.right * (2f * s)), Vector3.one * size, s);
            var mesh = Track(builder.ToMesh(name, false, out _));

            var node = Track(new GameObject(name));
            node.transform.SetParent(root.transform, false);
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var shared = new Material[materials.Length];
            for (var s = 0; s < materials.Length; s++)
                shared[s] = Track(new Material(Shader.Find("Hidden/InternalErrorShader")) { name = materials[s] });
            node.AddComponent<MeshRenderer>().sharedMaterials = shared;
            return node;
        }

        private static YardPartsManifest Manifest(params YardPartsManifestPart[] parts) => new YardPartsManifest
        {
            format = 1,
            id = "prop_test",
            blender = "5.3.1",
            slots = SedanSlots,
            parts = parts,
        };

        private static YardPartsManifestPart Part(string name, string group, Quaternion? frame = null) => new YardPartsManifestPart
        {
            name = name,
            group = group,
            wall = "",
            board = -1,
            frame = frame ?? Quaternion.identity,
            stageOf = "",
            stage = 0,
        };

        private static YardPartsManifestPart Stage(string name, string basis, int stage)
        {
            var part = Part(name, "body");
            part.stageOf = basis;
            part.stage = stage;
            return part;
        }

        private static string[] Names(IReadOnlyList<YardSourcePart> parts)
        {
            var names = new string[parts.Count];
            for (var i = 0; i < names.Length; i++) names[i] = parts[i].Name;
            return names;
        }

        private T Track<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }
    }
}
