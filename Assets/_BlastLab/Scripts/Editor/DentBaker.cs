using System.Collections.Generic;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// Bakes the dent stage meshes of a multi-part object's body (TASK 014b) in the Editor: copies of the intact mesh
    /// whose vertices are pushed inwards, against the surface normal, by a few soft "dents". Purely visual and abstract.
    /// <list type="bullet">
    /// <item>Deterministic: the dents come from a seed made from the object id, so rerunning gives the same meshes.</item>
    /// <item>Same vertices, triangles, sub-meshes and UVs as the source; only positions (and normals/tangents) change,
    /// so PartAssembly can swap <c>sharedMesh</c> without any runtime work.</item>
    /// <item>Vertices at the same position move together (flat-shaded meshes keep closed seams), along the average
    /// normal of the faces that meet there.</item>
    /// <item>Monotonic: every later stage pushes each vertex at least as far as the stage before (the same dents get
    /// deeper and new ones appear).</item>
    /// </list>
    /// </summary>
    public static class DentBaker
    {
        private const float WeldPrecision = 1e-4f;

        /// <summary>One soft dent: centre on the surface, reach, and depth per stage.</summary>
        private struct Dent
        {
            public Vector3 Center;
            public float Radius;
            public int FirstStage;
            public float Depth;
        }

        /// <summary>
        /// Dent stage meshes 1..<paramref name="stageCount"/> of <paramref name="source"/>. <paramref name="maxDepth"/> is the
        /// deepest push at the last stage (metres); stage k reaches about k / stageCount of it. Vertices below
        /// <paramref name="minHeight"/> (under the object) are left alone.
        /// </summary>
        public static Mesh[] Bake(Mesh source, string seedKey, int stageCount, float maxDepth, float minHeight)
        {
            var result = new Mesh[Mathf.Max(0, stageCount)];
            if (source == null || stageCount <= 0) return result;

            var vertices = source.vertices;
            var triangles = source.triangles;
            var bounds = source.bounds;

            // Weld by position: one push direction per position, from the area-weighted face normals meeting there.
            var weldIndex = new int[vertices.Length];
            var welded = new Dictionary<Vector3Int, int>();
            var weldPositions = new List<Vector3>();
            for (var i = 0; i < vertices.Length; i++)
            {
                var key = Key(vertices[i]);
                if (!welded.TryGetValue(key, out var w))
                {
                    w = weldPositions.Count;
                    welded.Add(key, w);
                    weldPositions.Add(vertices[i]);
                }
                weldIndex[i] = w;
            }

            var weldNormals = new Vector3[weldPositions.Count];
            for (var t = 0; t < triangles.Length; t += 3)
            {
                var a = vertices[triangles[t]];
                var b = vertices[triangles[t + 1]];
                var c = vertices[triangles[t + 2]];
                var area = Vector3.Cross(b - a, c - a); // length = twice the area, direction = face normal
                weldNormals[weldIndex[triangles[t]]] += area;
                weldNormals[weldIndex[triangles[t + 1]]] += area;
                weldNormals[weldIndex[triangles[t + 2]]] += area;
            }
            for (var w = 0; w < weldNormals.Length; w++)
            {
                var n = weldNormals[w];
                // Opposite faces cancel inside closed shapes; fall back to "away from the middle", flattened.
                if (n.sqrMagnitude < 1e-8f)
                {
                    n = weldPositions[w] - bounds.center;
                    n.y *= 0.5f;
                }
                weldNormals[w] = n.sqrMagnitude > 1e-10f ? n.normalized : Vector3.up;
            }
            var seed = Seed(seedKey);
            var random = new System.Random(seed);
            var dents = MakeDents(random, weldPositions, stageCount, maxDepth, minHeight);

            // Per position: a little roughness so dents look crumpled rather than perfectly round.
            var rough = new float[weldPositions.Count];
            for (var w = 0; w < rough.Length; w++) rough[w] = 0.75f + 0.5f * Hash01(weldPositions[w], seed);

            for (var stage = 1; stage <= stageCount; stage++)
            {
                var push = new float[weldPositions.Count];
                for (var w = 0; w < push.Length; w++)
                {
                    var p = weldPositions[w];
                    if (p.y < minHeight) continue;
                    var depth = 0f;
                    foreach (var dent in dents)
                    {
                        if (dent.FirstStage > stage) continue;
                        var d = (p - dent.Center).magnitude / dent.Radius;
                        if (d >= 1f) continue;
                        var falloff = 1f - d * d;
                        // A dent deepens with each stage after it appears.
                        var grow = 1f + 0.9f * (stage - dent.FirstStage);
                        depth += dent.Depth * grow * falloff * falloff;
                    }
                    var cap = maxDepth * stage / stageCount;
                    push[w] = Mathf.Min(depth * rough[w], cap);
                }

                var moved = new Vector3[vertices.Length];
                for (var i = 0; i < vertices.Length; i++)
                {
                    var w = weldIndex[i];
                    moved[i] = vertices[i] - weldNormals[w] * push[w];
                }

                var mesh = Object.Instantiate(source);
                mesh.name = $"{source.name}_stage{stage}";
                mesh.vertices = moved;
                mesh.RecalculateNormals(); // flat-shaded source: every face keeps its own vertices, so normals stay flat
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                mesh.UploadMeshData(false);
                result[stage - 1] = mesh;
            }
            return result;
        }

        // Three dents per stage, centred on surface points above the underbody, spread out along the object.
        private static List<Dent> MakeDents(System.Random random, List<Vector3> positions, int stageCount, float maxDepth, float minHeight)
        {
            var candidates = new List<Vector3>();
            foreach (var p in positions)
                if (p.y >= minHeight + 0.1f) candidates.Add(p);
            if (candidates.Count == 0) candidates.AddRange(positions);

            var dents = new List<Dent>();
            var perStage = 3;
            for (var stage = 1; stage <= stageCount; stage++)
            for (var k = 0; k < perStage; k++)
            {
                // Pick the candidate farthest from existing dents out of a few random tries (spreads them out).
                var best = candidates[random.Next(candidates.Count)];
                var bestDistance = -1f;
                for (var tryIndex = 0; tryIndex < 6; tryIndex++)
                {
                    var candidate = candidates[random.Next(candidates.Count)];
                    var nearest = float.MaxValue;
                    foreach (var dent in dents) nearest = Mathf.Min(nearest, (candidate - dent.Center).sqrMagnitude);
                    if (nearest > bestDistance)
                    {
                        bestDistance = nearest;
                        best = candidate;
                    }
                }
                dents.Add(new Dent
                {
                    Center = best,
                    Radius = Mathf.Lerp(0.45f, 0.85f, (float)random.NextDouble()),
                    FirstStage = stage,
                    Depth = maxDepth / stageCount * Mathf.Lerp(0.55f, 0.9f, (float)random.NextDouble()),
                });
            }
            return dents;
        }

        private static Vector3Int Key(Vector3 p) =>
            new Vector3Int(Mathf.RoundToInt(p.x / WeldPrecision), Mathf.RoundToInt(p.y / WeldPrecision), Mathf.RoundToInt(p.z / WeldPrecision));

        // FNV-1a: stable across runs and platforms (string.GetHashCode is not guaranteed to be).
        private static int Seed(string key)
        {
            unchecked
            {
                var hash = 2166136261u;
                foreach (var c in key ?? string.Empty)
                {
                    hash ^= c;
                    hash *= 16777619u;
                }
                return (int)(hash & 0x7fffffff);
            }
        }

        private static float Hash01(Vector3 p, int salt)
        {
            var key = Key(p);
            unchecked
            {
                var h = (uint)(key.x * 73856093) ^ (uint)(key.y * 19349663) ^ (uint)(key.z * 83492791) ^ (uint)(salt * 2654435761u);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h & 0xffffff) / (float)0x1000000;
            }
        }
    }
}
