using System.Collections.Generic;
using BlastLab.Editor;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>TASK 016a: <see cref="LowPolyMesh.AppendMesh"/> — sub-mesh → slot mapping, pose, normals, UV0, winding.</summary>
    public class LowPolyMeshAppendTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var item in created) Object.DestroyImmediate(item);
            created.Clear();
        }

        [Test]
        public void SubmeshesGoToMappedSlots()
        {
            var source = TwoSubmeshSource();
            var builder = new LowPolyMesh(3);
            builder.AppendMesh(source, new[] { 2, 0 }, Matrix4x4.identity);
            var result = Track(builder.ToMesh("result", false, out _));

            Assert.AreEqual(3, result.subMeshCount);
            Assert.AreEqual(source.GetTriangles(1), result.GetTriangles(0), "source sub-mesh 1 -> slot 0");
            Assert.AreEqual(0, result.GetTriangles(1).Length, "slot 1 unused");
            Assert.AreEqual(source.GetTriangles(0), result.GetTriangles(2), "source sub-mesh 0 -> slot 2");
            Assert.AreEqual(source.vertexCount, result.vertexCount, "vertex order and count kept (no welding)");
        }

        [Test]
        public void TwoSubmeshesIntoOneSlot_Merge()
        {
            var source = TwoSubmeshSource();
            var builder = new LowPolyMesh(2);
            builder.AppendMesh(source, new[] { 1, 1 }, Matrix4x4.identity);

            Assert.IsFalse(builder.HasTriangles(0));
            Assert.AreEqual(source.GetTriangles(0).Length / 3 + source.GetTriangles(1).Length / 3, builder.TriangleCount);
        }

        [Test]
        public void PoseMovesPositionsAndRotatesNormals_UvsCopied()
        {
            var source = TwoSubmeshSource();
            var rotation = Quaternion.Euler(0f, 90f, 0f);
            var offset = new Vector3(1f, 2f, 3f);
            var builder = new LowPolyMesh(2);
            builder.AppendMesh(source, new[] { 0, 1 }, Matrix4x4.TRS(offset, rotation, Vector3.one));
            var result = Track(builder.ToMesh("result", false, out _));

            var sv = source.vertices;
            var sn = source.normals;
            var su = source.uv;
            for (var i = 0; i < sv.Length; i++)
            {
                AssertNear(rotation * sv[i] + offset, result.vertices[i], $"vertex {i}");
                AssertNear(rotation * sn[i], result.normals[i], $"normal {i}");
                Assert.AreEqual(su[i], result.uv[i], $"uv {i}");
            }
        }

        [Test]
        public void AppendsAfterExistingGeometry()
        {
            var source = TwoSubmeshSource();
            var builder = new LowPolyMesh(2);
            builder.AddBox(Matrix4x4.identity, Vector3.one, 0);
            var before = builder.VertexCount;
            builder.AppendMesh(source, new[] { 0, 1 }, Matrix4x4.identity);
            var result = Track(builder.ToMesh("result", false, out _));

            var expected = source.GetTriangles(1);
            for (var i = 0; i < expected.Length; i++) expected[i] += before;
            Assert.AreEqual(expected, result.GetTriangles(1));
        }

        [Test]
        public void MirroringPose_KeepsFacesOutward()
        {
            var box = new LowPolyMesh(1);
            box.AddBox(Matrix4x4.identity, new Vector3(1f, 2f, 3f), 0);
            var source = Track(box.ToMesh("box", false, out _));
            var builder = new LowPolyMesh(1);
            builder.AppendMesh(source, new[] { 0 }, Matrix4x4.Scale(new Vector3(-1f, 1f, 1f)));
            var result = Track(builder.ToMesh("mirrored", false, out _));

            Assert.AreEqual(6f, MeshVolume.Of(result), 1e-4f);
        }

        [Test]
        public void WrongSlotMap_Throws()
        {
            var source = TwoSubmeshSource();
            var builder = new LowPolyMesh(2);
            Assert.Throws<System.ArgumentException>(() => builder.AppendMesh(source, new[] { 0 }, Matrix4x4.identity));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => builder.AppendMesh(source, new[] { 0, 2 }, Matrix4x4.identity));
            Assert.AreEqual(0, builder.VertexCount, "nothing added on error");
        }

        // Two quads (4 unwelded vertices each) in two sub-meshes, with distinct normals and UVs.
        private Mesh TwoSubmeshSource()
        {
            var mesh = Track(new Mesh { name = "source" });
            mesh.SetVertices(new List<Vector3>
            {
                new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(1f, 1f, 0f), new Vector3(0f, 1f, 0f),
                new Vector3(0f, 0f, 1f), new Vector3(0f, 0f, 2f), new Vector3(0f, 1f, 2f), new Vector3(0f, 1f, 1f),
            });
            mesh.SetNormals(new List<Vector3>
            {
                Vector3.back, Vector3.back, Vector3.back, Vector3.back,
                Vector3.left, Vector3.left, Vector3.left, Vector3.left,
            });
            mesh.SetUVs(0, new List<Vector2>
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, 0f), new Vector2(3f, 0f), new Vector2(3f, 1f), new Vector2(2f, 1f),
            });
            mesh.subMeshCount = 2;
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            mesh.SetTriangles(new[] { 4, 5, 6, 4, 6, 7 }, 1);
            return mesh;
        }

        private Mesh Track(Mesh mesh)
        {
            created.Add(mesh);
            return mesh;
        }

        private static void AssertNear(Vector3 expected, Vector3 actual, string what) =>
            Assert.Less((expected - actual).magnitude, 1e-5f, $"{what}: expected {expected:F4}, got {actual:F4}");
    }
}
