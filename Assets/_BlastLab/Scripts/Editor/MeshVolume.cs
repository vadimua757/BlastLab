using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// Volume enclosed by a closed triangle mesh (divergence theorem): the sum of the signed volumes of the tetrahedra
    /// (origin, a, b, c) over all triangles. Each triangle counts on its own, so unwelded meshes (flat shading, split
    /// vertices) give the same result as welded ones. Unity winding (Cross(b − a, c − a) along the outward normal) gives
    /// a positive volume; an inside-out mesh gives a negative one.
    /// </summary>
    public static class MeshVolume
    {
        /// <summary>Signed volume of all sub-meshes of a readable triangle <paramref name="mesh"/>.</summary>
        public static float Of(Mesh mesh)
        {
            if (mesh == null) throw new ArgumentNullException(nameof(mesh));
            var vertices = new List<Vector3>();
            mesh.GetVertices(vertices);
            var indices = new List<int>();
            var volume = 0.0;
            for (var s = 0; s < mesh.subMeshCount; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles)
                    throw new InvalidOperationException($"Mesh '{mesh.name}': sub-mesh {s} is not triangles.");
                mesh.GetTriangles(indices, s);
                volume += Sum(vertices, indices);
            }
            return (float)volume;
        }

        /// <summary>Signed volume of <paramref name="triangles"/> (index triples) over <paramref name="vertices"/>.</summary>
        public static float Of(IList<Vector3> vertices, IList<int> triangles) => (float)Sum(vertices, triangles);

        private static double Sum(IList<Vector3> vertices, IList<int> triangles)
        {
            var sum = 0.0;
            for (var i = 0; i + 2 < triangles.Count; i += 3)
            {
                var a = vertices[triangles[i]];
                var b = vertices[triangles[i + 1]];
                var c = vertices[triangles[i + 2]];
                // a · (b × c), in double: big props sum thousands of small terms.
                sum += a.x * ((double)b.y * c.z - (double)b.z * c.y)
                     + a.y * ((double)b.z * c.x - (double)b.x * c.z)
                     + a.z * ((double)b.x * c.y - (double)b.y * c.x);
            }
            return sum / 6.0;
        }
    }
}
