using System.Collections.Generic;
using BlastLab.Editor;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>TASK 016a: <see cref="MeshVolume"/> (divergence theorem) on welded and unwelded closed meshes.</summary>
    public class MeshVolumeTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var item in created) Object.DestroyImmediate(item);
            created.Clear();
        }

        [Test]
        public void WeldedUnitCube_IsOne()
        {
            var vertices = new List<Vector3>();
            for (var i = 0; i < 8; i++) vertices.Add(new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1));
            var triangles = new List<int>();
            // Faces by corner index (bit 0 = x, bit 1 = y, bit 2 = z); winding fixed below to face outwards.
            int[][] faces =
            {
                new[] { 0, 2, 6, 4 }, new[] { 1, 3, 7, 5 }, new[] { 0, 1, 5, 4 },
                new[] { 2, 3, 7, 6 }, new[] { 0, 1, 3, 2 }, new[] { 4, 5, 7, 6 },
            };
            var centre = Vector3.one * 0.5f;
            foreach (var f in faces)
            {
                var faceCentre = (vertices[f[0]] + vertices[f[1]] + vertices[f[2]] + vertices[f[3]]) / 4f;
                var normal = Vector3.Cross(vertices[f[1]] - vertices[f[0]], vertices[f[2]] - vertices[f[0]]);
                var flip = Vector3.Dot(normal, faceCentre - centre) < 0f;
                AddTriangle(triangles, f[0], f[1], f[2], flip);
                AddTriangle(triangles, f[0], f[2], f[3], flip);
            }

            Assert.AreEqual(8, vertices.Count);
            Assert.AreEqual(1f, MeshVolume.Of(vertices, triangles), 1e-5f);
        }

        [Test]
        public void UnweldedBox_AwayFromOrigin_IsSizeProduct()
        {
            var builder = new LowPolyMesh(1);
            builder.AddBox(Matrix4x4.TRS(new Vector3(5f, -3f, 7f), Quaternion.Euler(20f, 35f, 10f), Vector3.one), new Vector3(2f, 3f, 4f), 0);
            var mesh = Track(builder.ToMesh("box", false, out _));

            Assert.AreEqual(24, mesh.vertexCount, "flat-shaded box: 4 own vertices per face");
            Assert.AreEqual(24f, MeshVolume.Of(mesh), 1e-3f);
        }

        [Test]
        public void TriangularPrism_IsBaseAreaTimesLength()
        {
            var builder = new LowPolyMesh(2);
            var profile = new List<Vector2> { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 2f) };
            builder.AddPrism(Matrix4x4.Translate(new Vector3(-1f, 2f, 0.5f)), profile, 3f, 1);
            var mesh = Track(builder.ToMesh("prism", false, out _));

            Assert.AreEqual(3f, MeshVolume.Of(mesh), 1e-4f); // 0.5 · 1 · 2 · 3
        }

        [Test]
        public void SumsAllSubmeshes()
        {
            var builder = new LowPolyMesh(2);
            builder.AddBox(Matrix4x4.identity, Vector3.one, 0);
            builder.AddBox(Matrix4x4.Translate(Vector3.right * 3f), new Vector3(1f, 1f, 2f), 1);
            var mesh = Track(builder.ToMesh("two", false, out _));

            Assert.AreEqual(2, mesh.subMeshCount);
            Assert.AreEqual(3f, MeshVolume.Of(mesh), 1e-4f);
        }

        [Test]
        public void InsideOutMesh_IsNegative()
        {
            var builder = new LowPolyMesh(1);
            builder.AddBox(Matrix4x4.identity, new Vector3(1f, 2f, 3f), 0);
            var mesh = Track(builder.ToMesh("box", false, out _));
            var triangles = mesh.triangles;
            for (var i = 0; i < triangles.Length; i += 3) (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);

            Assert.AreEqual(-6f, MeshVolume.Of(mesh.vertices, triangles), 1e-4f);
        }

        private Mesh Track(Mesh mesh)
        {
            created.Add(mesh);
            return mesh;
        }

        private static void AddTriangle(List<int> list, int a, int b, int c, bool flip)
        {
            list.Add(a);
            if (flip) { list.Add(c); list.Add(b); }
            else { list.Add(b); list.Add(c); }
        }
    }
}
