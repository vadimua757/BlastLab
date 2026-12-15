using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlastLab.Editor
{
    /// <summary>
    /// Small flat-shaded mesh builder for procedural low-poly props (BlastLab ▸ Build Yard Props): planks, bevelled boxes,
    /// extruded convex profiles (prisms), cylinders. Every primitive is placed with a rotation + translation matrix
    /// (no scale) and goes into one of a few sub-meshes (one per material). UVs are in metres; on wood the texture
    /// grain (V) runs along the longest side of a plank.
    /// </summary>
    public sealed class LowPolyMesh
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int>[] submeshes;

        public LowPolyMesh(int submeshCount = 2)
        {
            submeshes = new List<int>[Mathf.Max(1, submeshCount)];
            for (var i = 0; i < submeshes.Length; i++) submeshes[i] = new List<int>();
        }

        public int SubmeshCount => submeshes.Length;
        public int VertexCount => vertices.Count;

        public int TriangleCount
        {
            get
            {
                var count = 0;
                foreach (var list in submeshes) count += list.Count / 3;
                return count;
            }
        }

        public bool HasTriangles(int submesh) => submeshes[submesh].Count > 0;

        public Bounds Bounds
        {
            get
            {
                if (vertices.Count == 0) return new Bounds();
                var bounds = new Bounds(vertices[0], Vector3.zero);
                for (var i = 1; i < vertices.Count; i++) bounds.Encapsulate(vertices[i]);
                return bounds;
            }
        }

        /// <summary>Moves every vertex by <paramref name="offset"/>.</summary>
        public void Translate(Vector3 offset)
        {
            for (var i = 0; i < vertices.Count; i++) vertices[i] += offset;
        }

        // ---------- Primitives ----------

        /// <summary>A plank (box) centred on the pose; the wood grain follows its longest side.</summary>
        public void AddPlank(Vector3 position, Quaternion rotation, Vector3 size, int submesh, Vector2 uvOffset = default) =>
            AddBox(Matrix4x4.TRS(position, rotation, Vector3.one), size, submesh, uvOffset);

        /// <summary>A box of <paramref name="size"/> centred on the pose (12 triangles).</summary>
        public void AddBox(Matrix4x4 pose, Vector3 size, int submesh, Vector2 uvOffset = default)
        {
            var half = size * 0.5f;
            var grain = LongestAxis(size);
            for (var axis = 0; axis < 3; axis++)
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var n = Vector3.zero;
                n[axis] = sign;
                var a = (axis + 1) % 3;
                var b = (axis + 2) % 3;
                var ua = Vector3.zero;
                ua[a] = 1f;
                var ub = Vector3.zero;
                ub[b] = 1f;
                var corners = new Vector3[4];
                corners[0] = Vector3.Scale(n - ua - ub, half);
                corners[1] = Vector3.Scale(n + ua - ub, half);
                corners[2] = Vector3.Scale(n + ua + ub, half);
                corners[3] = Vector3.Scale(n - ua + ub, half);

                // V along the grain if this face contains it; otherwise any in-face axes.
                Vector3 u, v;
                if (grain == a) { v = ua; u = ub; }
                else if (grain == b) { v = ub; u = ua; }
                else { u = ua; v = ub; }
                AddQuad(pose, corners, n, u, v, submesh, uvOffset);
            }
        }

        /// <summary>
        /// A box with its four edges along the longest side chamfered by <paramref name="bevel"/> metres
        /// (an octagon extruded along that side: 28 triangles). Catches highlights like a sanded post.
        /// </summary>
        public void AddBevelledBox(Matrix4x4 pose, Vector3 size, float bevel, int submesh, Vector2 uvOffset = default)
        {
            var axis = LongestAxis(size);
            var a = (axis + 1) % 3;
            var b = (axis + 2) % 3;
            var ha = size[a] * 0.5f;
            var hb = size[b] * 0.5f;
            bevel = Mathf.Clamp(bevel, 0f, Mathf.Min(ha, hb) * 0.9f);
            var profile = new List<Vector2>
            {
                new Vector2(-ha + bevel, -hb), new Vector2(ha - bevel, -hb), new Vector2(ha, -hb + bevel), new Vector2(ha, hb - bevel),
                new Vector2(ha - bevel, hb), new Vector2(-ha + bevel, hb), new Vector2(-ha, hb - bevel), new Vector2(-ha, -hb + bevel),
            };

            // Profile X -> axis a, profile Y -> axis b, extrusion Z -> the long axis.
            var basis = Matrix4x4.identity;
            var ea = Vector3.zero; ea[a] = 1f;
            var eb = Vector3.zero; eb[b] = 1f;
            var ez = Vector3.zero; ez[axis] = 1f;
            basis.SetColumn(0, ea);
            basis.SetColumn(1, eb);
            basis.SetColumn(2, ez);
            if (Vector3.Dot(Vector3.Cross(ea, eb), ez) < 0f) basis.SetColumn(2, -ez);
            AddPrism(pose * basis, profile, size[axis], submesh, uvOffset, grainAlongDepth: true);
        }

        /// <summary>
        /// A convex <paramref name="profile"/> in the pose's XY plane extruded along its Z axis by <paramref name="depth"/>
        /// (centred). Profile points go around the outline in either direction. With <paramref name="grainAlongDepth"/> the
        /// wood grain runs along Z (long posts); otherwise along the profile's Y (boards seen from the front: pickets, gables).
        /// </summary>
        public void AddPrism(Matrix4x4 pose, IList<Vector2> profile, float depth, int submesh, Vector2 uvOffset = default, bool grainAlongDepth = false)
        {
            var count = profile.Count;
            var hz = depth * 0.5f;

            // Caps: planar projection of the profile, V = profile Y.
            for (var side = -1; side <= 1; side += 2)
            {
                var cap = new Vector3[count];
                for (var i = 0; i < count; i++) cap[i] = new Vector3(profile[i].x, profile[i].y, side * hz);
                AddPolygon(pose, cap, new Vector3(0f, 0f, side), Vector3.right, Vector3.up, submesh, uvOffset);
            }

            // Sides: U along the outline, V along the depth (or swapped when the grain runs across the depth).
            var center = Vector2.zero;
            foreach (var p in profile) center += p;
            center /= count;
            var run = 0f;
            for (var i = 0; i < count; i++)
            {
                var p0 = profile[i];
                var p1 = profile[(i + 1) % count];
                var edge = p1 - p0;
                var length = edge.magnitude;
                if (length < 1e-5f) continue;
                var outward = new Vector3(edge.y, -edge.x, 0f).normalized;
                if (Vector2.Dot(new Vector2(outward.x, outward.y), (p0 + p1) * 0.5f - center) < 0f) outward = -outward;

                var corners = new[]
                {
                    new Vector3(p0.x, p0.y, -hz), new Vector3(p1.x, p1.y, -hz), new Vector3(p1.x, p1.y, hz), new Vector3(p0.x, p0.y, hz),
                };
                var uvs4 = new Vector2[4];
                for (var k = 0; k < 4; k++)
                {
                    var s = run + (k == 1 || k == 2 ? length : 0f);
                    var z = corners[k].z;
                    uvs4[k] = grainAlongDepth ? new Vector2(s, z) : new Vector2(z, s);
                }
                AddQuadUv(pose, corners, outward, uvs4, submesh, uvOffset);
                run += length;
            }
        }

        /// <summary>A cylinder along the pose's Y axis, centred, with flat caps.</summary>
        public void AddCylinder(Matrix4x4 pose, float radius, float length, int segments, int submesh, bool smooth = true, Vector2 uvOffset = default)
        {
            segments = Mathf.Max(3, segments);
            var hy = length * 0.5f;
            var circumference = 2f * Mathf.PI * radius;
            for (var i = 0; i < segments; i++)
            {
                var a0 = i / (float)segments * Mathf.PI * 2f;
                var a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                var d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                var d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                var corners = new[] { d0 * radius + Vector3.down * hy, d1 * radius + Vector3.down * hy, d1 * radius + Vector3.up * hy, d0 * radius + Vector3.up * hy };
                var u0 = i / (float)segments * circumference;
                var u1 = (i + 1) / (float)segments * circumference;
                var quadUvs = new[] { new Vector2(u0, -hy), new Vector2(u1, -hy), new Vector2(u1, hy), new Vector2(u0, hy) };
                if (smooth)
                {
                    var n = new[] { d0, d1, d1, d0 };
                    AddQuadNormals(pose, corners, n, quadUvs, submesh, uvOffset);
                }
                else
                {
                    AddQuadUv(pose, corners, ((d0 + d1) * 0.5f).normalized, quadUvs, submesh, uvOffset);
                }
            }
            for (var side = -1; side <= 1; side += 2)
            {
                var cap = new Vector3[segments];
                for (var i = 0; i < segments; i++)
                {
                    var a = i / (float)segments * Mathf.PI * 2f;
                    cap[i] = new Vector3(Mathf.Sin(a) * radius, side * hy, Mathf.Cos(a) * radius);
                }
                AddPolygon(pose, cap, new Vector3(0f, side, 0f), Vector3.right, Vector3.forward, submesh, uvOffset);
            }
        }

        /// <summary>Copies another builder's triangles into this one, placed with <paramref name="pose"/>.</summary>
        public void Append(LowPolyMesh other, Matrix4x4 pose)
        {
            var start = vertices.Count;
            var rotation = pose.rotation;
            for (var i = 0; i < other.vertices.Count; i++)
            {
                vertices.Add(pose.MultiplyPoint3x4(other.vertices[i]));
                normals.Add(rotation * other.normals[i]);
                uvs.Add(other.uvs[i]);
            }
            for (var s = 0; s < other.submeshes.Length && s < submeshes.Length; s++)
                foreach (var index in other.submeshes[s]) submeshes[s].Add(start + index);
        }

        /// <summary>
        /// Copies an imported mesh (positions, normals, UV0) into this builder, placed with <paramref name="pose"/>
        /// (rotation + translation). Sub-mesh <c>s</c> of <paramref name="source"/> goes into builder sub-mesh
        /// <c>submeshToSlot[s]</c>; vertex order is kept (dent stages match their basis vertex by vertex).
        /// A missing UV0 becomes (0, 0); missing normals throw, since the Blender exports always carry flat normals.
        /// </summary>
        public void AppendMesh(Mesh source, int[] submeshToSlot, Matrix4x4 pose)
        {
            if (source == null) throw new System.ArgumentNullException(nameof(source));
            if (submeshToSlot == null || submeshToSlot.Length != source.subMeshCount)
                throw new System.ArgumentException(
                    $"Mesh '{source.name}' has {source.subMeshCount} sub-meshes but the slot map has {submeshToSlot?.Length ?? 0} entries.", nameof(submeshToSlot));
            foreach (var slot in submeshToSlot)
                if (slot < 0 || slot >= submeshes.Length)
                    throw new System.ArgumentOutOfRangeException(nameof(submeshToSlot), $"Slot {slot} is outside 0..{submeshes.Length - 1}.");

            var sourceVertices = new List<Vector3>();
            var sourceNormals = new List<Vector3>();
            var sourceUvs = new List<Vector2>();
            source.GetVertices(sourceVertices);
            source.GetNormals(sourceNormals);
            source.GetUVs(0, sourceUvs);
            if (sourceNormals.Count != sourceVertices.Count)
                throw new System.InvalidOperationException($"Mesh '{source.name}' has no normals.");

            var start = vertices.Count;
            var normalMatrix = pose.inverse.transpose; // = the rotation for the usual rigid poses
            for (var i = 0; i < sourceVertices.Count; i++)
            {
                vertices.Add(pose.MultiplyPoint3x4(sourceVertices[i]));
                normals.Add(normalMatrix.MultiplyVector(sourceNormals[i]).normalized);
                uvs.Add(i < sourceUvs.Count ? sourceUvs[i] : Vector2.zero);
            }

            var mirrored = pose.determinant < 0f; // a mirroring pose turns the faces inside out; keep them facing outwards
            var indices = new List<int>();
            for (var s = 0; s < source.subMeshCount; s++)
            {
                if (source.GetTopology(s) != MeshTopology.Triangles)
                    throw new System.InvalidOperationException($"Mesh '{source.name}': sub-mesh {s} is not triangles.");
                source.GetTriangles(indices, s);
                var list = submeshes[submeshToSlot[s]];
                for (var t = 0; t + 2 < indices.Count; t += 3)
                {
                    list.Add(start + indices[t]);
                    list.Add(start + indices[mirrored ? t + 2 : t + 1]);
                    list.Add(start + indices[mirrored ? t + 1 : t + 2]);
                }
            }
        }

        // ---------- Output ----------

        /// <summary>
        /// Builds a Unity mesh. With <paramref name="dropEmptySubmeshes"/> sub-meshes without triangles are left out and
        /// <paramref name="usedSubmeshes"/> lists which builder sub-mesh each output sub-mesh came from (for the materials).
        /// </summary>
        public Mesh ToMesh(string name, bool dropEmptySubmeshes, out int[] usedSubmeshes)
        {
            var used = new List<int>();
            for (var s = 0; s < submeshes.Length; s++)
                if (!dropEmptySubmeshes || submeshes[s].Count > 0) used.Add(s);
            usedSubmeshes = used.ToArray();

            var mesh = new Mesh
            {
                name = name,
                indexFormat = vertices.Count < 65000 ? IndexFormat.UInt16 : IndexFormat.UInt32,
            };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = used.Count;
            for (var i = 0; i < used.Count; i++) mesh.SetTriangles(submeshes[used[i]], i, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(false);
            return mesh;
        }

        // ---------- Faces ----------

        private void AddQuad(Matrix4x4 pose, Vector3[] corners, Vector3 normal, Vector3 u, Vector3 v, int submesh, Vector2 uvOffset)
        {
            var quadUvs = new Vector2[4];
            for (var k = 0; k < 4; k++) quadUvs[k] = new Vector2(Vector3.Dot(corners[k], u), Vector3.Dot(corners[k], v));
            AddQuadUv(pose, corners, normal, quadUvs, submesh, uvOffset);
        }

        private void AddQuadUv(Matrix4x4 pose, Vector3[] corners, Vector3 normal, Vector2[] quadUvs, int submesh, Vector2 uvOffset) =>
            AddQuadNormals(pose, corners, new[] { normal, normal, normal, normal }, quadUvs, submesh, uvOffset);

        private void AddQuadNormals(Matrix4x4 pose, Vector3[] corners, Vector3[] cornerNormals, Vector2[] quadUvs, int submesh, Vector2 uvOffset)
        {
            var start = vertices.Count;
            var rotation = pose.rotation;
            for (var k = 0; k < 4; k++)
            {
                vertices.Add(pose.MultiplyPoint3x4(corners[k]));
                normals.Add(rotation * cornerNormals[k]);
                uvs.Add(quadUvs[k] + uvOffset);
            }
            var faceNormal = (cornerNormals[0] + cornerNormals[2]).normalized;
            var flip = Vector3.Dot(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]), faceNormal) < 0f;
            AddTriangle(submesh, start, start + 1, start + 2, flip);
            AddTriangle(submesh, start, start + 2, start + 3, flip);
        }

        // Convex polygon as a triangle fan, facing along normal.
        private void AddPolygon(Matrix4x4 pose, Vector3[] points, Vector3 normal, Vector3 u, Vector3 v, int submesh, Vector2 uvOffset)
        {
            var start = vertices.Count;
            var rotation = pose.rotation;
            foreach (var p in points)
            {
                vertices.Add(pose.MultiplyPoint3x4(p));
                normals.Add(rotation * normal);
                uvs.Add(new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v)) + uvOffset);
            }

            // Orientation from the polygon's area vector (robust for any starting vertex).
            var area = Vector3.zero;
            for (var i = 1; i < points.Length - 1; i++) area += Vector3.Cross(points[i] - points[0], points[i + 1] - points[0]);
            var flip = Vector3.Dot(area, normal) < 0f;
            for (var i = 1; i < points.Length - 1; i++) AddTriangle(submesh, start, start + i, start + i + 1, flip);
        }

        // Unity front faces: Cross(b - a, c - a) points along the face normal.
        private void AddTriangle(int submesh, int a, int b, int c, bool flip)
        {
            var list = submeshes[submesh];
            list.Add(a);
            if (flip) { list.Add(c); list.Add(b); }
            else { list.Add(b); list.Add(c); }
        }

        private static int LongestAxis(Vector3 size) =>
            size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
    }
}
