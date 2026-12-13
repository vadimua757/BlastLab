using System.Collections.Generic;
using BlastLab.Editor;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>TASK 014b: Validate Catalog checks how a multi-part prefab is bound to its AssemblyConfig.</summary>
    public class AssemblyValidatorTests
    {
        private readonly List<Object> created = new List<Object>();
        private GameObject root;
        private PartAssembly assembly;
        private MeshFilter bodyFilter;
        private Renderer wheel;
        private Renderer window;
        private AssemblyConfig config;
        private Mesh cubeMesh;
        private Mesh sphereMesh;

        [SetUp]
        public void SetUp()
        {
            cubeMesh = PrimitiveMesh(PrimitiveType.Cube);
            sphereMesh = PrimitiveMesh(PrimitiveType.Sphere);

            root = Track(new GameObject("Car"));
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(4f, 1.5f, 2f);
            box.center = new Vector3(0f, 0.75f, 0f);
            assembly = root.AddComponent<PartAssembly>();

            bodyFilter = Child("Body").GetComponent<MeshFilter>();
            wheel = Child("Wheel").GetComponent<Renderer>();
            window = Child("Window").GetComponent<Renderer>();
            assembly.Bind(new[] { wheel, window }, bodyFilter);

            config = Track(ScriptableObject.CreateInstance<AssemblyConfig>());
            config.SetContent(3f, new[] { 0.75f, 0.4f }, new[] { cubeMesh, cubeMesh }, new[]
            {
                Part("wheel", AssemblyPartKind.Detachable, MaterialKind.Metal, 1),
                Part("window", AssemblyPartKind.Glass, MaterialKind.Glass, 3),
            });
        }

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

        private Mesh PrimitiveMesh(PrimitiveType type)
        {
            var temp = GameObject.CreatePrimitive(type);
            var mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(temp);
            return mesh;
        }

        // Mesh child without a collider (parts must not have their own).
        private GameObject Child(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = cubeMesh;
            child.AddComponent<MeshRenderer>();
            return child;
        }

        private AssemblyConfig.Part Part(string name, AssemblyPartKind kind, MaterialKind material, int pieces)
        {
            var part = new AssemblyConfig.Part { name = name, kind = kind, material = material, pieces = new FractureSet.Fragment[pieces] };
            for (var i = 0; i < pieces; i++)
                part.pieces[i] = new FractureSet.Fragment { mesh = cubeMesh, localRotation = Quaternion.identity, localScale = Vector3.one };
            return part;
        }

        private List<string> Validate()
        {
            var problems = new List<string>();
            CatalogValidator.ValidateAssembly("car", root, config, problems);
            return problems;
        }

        [Test]
        public void WellBuiltAssembly_HasNoProblems()
        {
            var problems = Validate();
            CollectionAssert.IsEmpty(problems, string.Join("\n", problems));
            Assert.AreEqual(4, config.PieceCount);
        }

        [Test]
        public void RendererCountMismatch_IsReported()
        {
            assembly.Bind(new[] { wheel }, bodyFilter);
            StringAssert.Contains("part renderers", string.Join("\n", Validate()));
        }

        [Test]
        public void ColliderOnPart_IsReported()
        {
            wheel.gameObject.AddComponent<BoxCollider>();
            StringAssert.Contains("exactly one collider", string.Join("\n", Validate()));
        }

        [Test]
        public void PartRendererOnRootOrBody_IsReported()
        {
            assembly.Bind(new[] { bodyFilter.GetComponent<Renderer>(), window }, bodyFilter);
            StringAssert.Contains("own child object", string.Join("\n", Validate()));
        }

        [Test]
        public void StageMeshWithOtherVertexCount_IsReported()
        {
            config.SetContent(3f, new[] { 0.75f, 0.4f }, new[] { cubeMesh, sphereMesh }, new[]
            {
                Part("wheel", AssemblyPartKind.Detachable, MaterialKind.Metal, 1),
                Part("window", AssemblyPartKind.Glass, MaterialKind.Glass, 3),
            });
            StringAssert.Contains("stage mesh 2 has", string.Join("\n", Validate()));
        }

        [Test]
        public void BadStagesAndPartsWithoutPieces_AreReported()
        {
            config.SetContent(3f, new[] { 0.4f, 0.75f }, new[] { cubeMesh, cubeMesh }, new[]
            {
                Part("wheel", AssemblyPartKind.Detachable, MaterialKind.Metal, 0),
                Part("window", AssemblyPartKind.Glass, MaterialKind.Metal, 1),
            });
            var problems = string.Join("\n", Validate());
            StringAssert.Contains("strictly descending", problems);
            StringAssert.Contains("has no pieces", problems);
            StringAssert.Contains("MaterialKind.Glass", problems);
        }

        [Test]
        public void PartAssemblyWithoutConfig_AndConfigWithoutPartAssembly_AreReported()
        {
            var problems = new List<string>();
            CatalogValidator.ValidateAssembly("car", root, null, problems);
            StringAssert.Contains("no assembly", string.Join("\n", problems));

            Object.DestroyImmediate(assembly);
            problems.Clear();
            CatalogValidator.ValidateAssembly("car", root, config, problems);
            StringAssert.Contains("needs a PartAssembly", string.Join("\n", problems));
        }

        [Test]
        public void PlainPrefabWithoutAssembly_IsNotChecked()
        {
            Object.DestroyImmediate(assembly);
            var problems = new List<string>();
            CatalogValidator.ValidateAssembly("crate", root, null, problems);
            CollectionAssert.IsEmpty(problems);
        }
    }
}
