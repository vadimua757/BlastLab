using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlastLab.Simulation
{
    /// <summary>
    /// Splits a box into convex pieces (a Voronoi diagram of seed points clipped to the box). Used offline by the
    /// editor tool to pre-fracture objects; pure geometry, deterministic for the same seeds.
    /// Seeds arranged on a grid that is coarse along one axis give elongated pieces (wood splinters along the grain).
    /// </summary>
    public static class VoronoiFracture
    {
        private const float Epsilon = 1e-5f;

        /// <summary>Jittered grid of seeds inside the box. Same <paramref name="randomSeed"/>, same result.</summary>
        public static List<Vector3> GridSeeds(Vector3 center, Vector3 size, Vector3Int grid, float jitter, int randomSeed)
        {
            if (grid.x < 1 || grid.y < 1 || grid.z < 1) throw new ArgumentException("Grid must be at least 1 on every axis.");
            var random = new System.Random(randomSeed);
            var seeds = new List<Vector3>(grid.x * grid.y * grid.z);
            var min = center - size * 0.5f;
            var step = new Vector3(size.x / grid.x, size.y / grid.y, size.z / grid.z);

            for (var x = 0; x < grid.x; x++)
            for (var y = 0; y < grid.y; y++)
            for (var z = 0; z < grid.z; z++)
            {
                var offset = new Vector3(
                    (float)(random.NextDouble() - 0.5) * jitter,
                    (float)(random.NextDouble() - 0.5) * jitter,
                    (float)(random.NextDouble() - 0.5) * jitter);
                seeds.Add(min + Vector3.Scale(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) + offset, step));
            }
            return seeds;
        }

        /// <summary>
        /// Like <see cref="FractureBox(Vector3, Vector3, IReadOnlyList{Vector3})"/>, but distances count less along axes
        /// with a larger <paramref name="stretch"/>: pieces come out that much longer along those axes (wood splinters
        /// along the grain). The split is made in a squeezed space and scaled back, so pieces stay convex.
        /// </summary>
        public static List<FractureCell> FractureBox(Vector3 center, Vector3 size, IReadOnlyList<Vector3> seeds, Vector3 stretch)
        {
            if (!(stretch.x > 0f && stretch.y > 0f && stretch.z > 0f)) throw new ArgumentException("Stretch must be positive.", nameof(stretch));

            var squeezedSeeds = new List<Vector3>(seeds.Count);
            foreach (var seed in seeds) squeezedSeeds.Add(Divide(seed, stretch));
            var squeezed = FractureBox(Divide(center, stretch), Divide(size, stretch), squeezedSeeds);

            var cells = new List<FractureCell>(squeezed.Count);
            foreach (var cell in squeezed)
            {
                var faces = new List<FracturePolygon>(cell.Faces.Count);
                foreach (var face in cell.Faces)
                {
                    var points = new List<Vector3>(face.Points.Count);
                    foreach (var p in face.Points) points.Add(Vector3.Scale(p, stretch));
                    // Normals transform with the inverse scale.
                    faces.Add(new FracturePolygon(points, Divide(face.Normal, stretch).normalized, face.IsCut));
                }
                cells.Add(new FractureCell(faces));
            }
            return cells;
        }

        private static Vector3 Divide(Vector3 a, Vector3 b) => new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);

        /// <summary>One convex cell per seed. Seeds outside the box or on top of each other may produce no cell.</summary>
        public static List<FractureCell> FractureBox(Vector3 center, Vector3 size, IReadOnlyList<Vector3> seeds)
        {
            if (seeds == null || seeds.Count == 0) throw new ArgumentException("At least one seed is needed.", nameof(seeds));

            var cells = new List<FractureCell>(seeds.Count);
            for (var i = 0; i < seeds.Count; i++)
            {
                var faces = BoxFaces(center, size);
                for (var j = 0; j < seeds.Count && faces.Count > 0; j++)
                {
                    if (i == j) continue;
                    var normal = seeds[j] - seeds[i];
                    if (normal.sqrMagnitude < Epsilon) continue;
                    faces = Clip(faces, (seeds[i] + seeds[j]) * 0.5f, normal.normalized);
                }

                if (faces.Count >= 4)
                {
                    var cell = new FractureCell(faces);
                    if (cell.Volume > 1e-7f) cells.Add(cell);
                }
            }
            return cells;
        }

        // Keeps the part of the convex polyhedron on the negative side of the plane and closes it with a cut face.
        private static List<FracturePolygon> Clip(List<FracturePolygon> faces, Vector3 planePoint, Vector3 planeNormal)
        {
            var result = new List<FracturePolygon>(faces.Count + 1);
            var capPoints = new List<Vector3>();

            foreach (var face in faces)
            {
                var clipped = new List<Vector3>(face.Points.Count + 2);
                var points = face.Points;
                for (var k = 0; k < points.Count; k++)
                {
                    var a = points[k];
                    var b = points[(k + 1) % points.Count];
                    var da = Vector3.Dot(a - planePoint, planeNormal);
                    var db = Vector3.Dot(b - planePoint, planeNormal);
                    var aInside = da <= Epsilon;
                    var bInside = db <= Epsilon;

                    if (aInside) clipped.Add(a);
                    if (aInside != bInside)
                    {
                        var t = da / (da - db);
                        var hit = a + (b - a) * t;
                        clipped.Add(hit);
                        capPoints.Add(hit);
                    }
                    if (aInside && Mathf.Abs(da) <= Epsilon) capPoints.Add(a);
                }

                if (clipped.Count >= 3) result.Add(new FracturePolygon(clipped, face.Normal, face.IsCut));
            }

            var cap = SortAroundNormal(Deduplicate(capPoints), planeNormal);
            if (cap.Count >= 3) result.Add(new FracturePolygon(cap, planeNormal, true));
            return result;
        }

        private static List<Vector3> Deduplicate(List<Vector3> points)
        {
            var unique = new List<Vector3>(points.Count);
            foreach (var p in points)
            {
                var duplicate = false;
                foreach (var q in unique)
                {
                    if ((p - q).sqrMagnitude < 1e-8f)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (!duplicate) unique.Add(p);
            }
            return unique;
        }

        // Counter-clockwise around the normal (right-handed basis e1, e2 = n x e1).
        private static List<Vector3> SortAroundNormal(List<Vector3> points, Vector3 normal)
        {
            if (points.Count < 3) return points;
            var centroid = Vector3.zero;
            foreach (var p in points) centroid += p;
            centroid /= points.Count;

            var e1 = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var e2 = Vector3.Cross(normal, e1);
            points.Sort((a, b) =>
            {
                var da = a - centroid;
                var db = b - centroid;
                return Mathf.Atan2(Vector3.Dot(da, e2), Vector3.Dot(da, e1))
                    .CompareTo(Mathf.Atan2(Vector3.Dot(db, e2), Vector3.Dot(db, e1)));
            });
            return points;
        }

        // Six faces, counter-clockwise seen from outside.
        private static List<FracturePolygon> BoxFaces(Vector3 center, Vector3 size)
        {
            var h = size * 0.5f;
            var faces = new List<FracturePolygon>(6);
            AddQuad(faces, center, Vector3.right, Vector3.up, Vector3.forward, h);
            AddQuad(faces, center, Vector3.left, Vector3.forward, Vector3.up, h);
            AddQuad(faces, center, Vector3.up, Vector3.forward, Vector3.right, h);
            AddQuad(faces, center, Vector3.down, Vector3.right, Vector3.forward, h);
            AddQuad(faces, center, Vector3.forward, Vector3.right, Vector3.up, h);
            AddQuad(faces, center, Vector3.back, Vector3.up, Vector3.right, h);
            return faces;
        }

        private static void AddQuad(List<FracturePolygon> faces, Vector3 center, Vector3 n, Vector3 u, Vector3 v, Vector3 half)
        {
            var c = center + Vector3.Scale(n, half);
            var hu = Vector3.Scale(u, half);
            var hv = Vector3.Scale(v, half);
            faces.Add(new FracturePolygon(new List<Vector3> { c - hu - hv, c + hu - hv, c + hu + hv, c - hu + hv }, n, false));
        }
    }
}
