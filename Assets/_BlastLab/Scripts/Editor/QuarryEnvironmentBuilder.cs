using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlastLab.Editor
{
    /// <summary>
    /// BlastLab ▸ Build Quarry Environment: rebuilds the Sandbox surroundings — a flat concrete pad (the build area),
    /// a gravel quarry floor, terraced rock walls, boulders, concrete barriers and an HDRI sky that also lights the scene.
    /// Everything goes under one "Environment" object, which is replaced on every run. Tune the constants and rerun.
    /// Mobile budget: a few thousand triangles in total, no real-time extra lights.
    /// </summary>
    public static class QuarryEnvironmentBuilder
    {
        private const string ScenePath = "Assets/_BlastLab/Scenes/Sandbox.unity";
        private const string TextureDir = "Assets/_BlastLab/Art/Textures";
        private const string MaterialDir = "Assets/_BlastLab/Art/Materials/Environment";
        private const string MeshDir = "Assets/_BlastLab/Art/Meshes/Environment";
        private const string SkyPath = "Assets/_BlastLab/Art/Sky/kloofendal_48d_partly_cloudy_puresky_2k.hdr";

        // Build area: the placement grid spans ±20 m; the pad is a little larger.
        private const float PadHalfSize = 22f;
        private const float FloorRadius = 140f;

        // Quarry walls: terraces (rise, ledge depth), starting this far from the centre.
        private const float WallStartRadius = 50f;
        private const float BenchRise = 9f;
        private const float BenchSlopeRun = 3.5f;
        private const float LedgeDepth = 7f;
        private const int Benches = 3;
        private const int WallSegments = 160;
        private const float WallTextureTile = 4.5f; // metres per rock texture repeat

        private const int BoulderCount = 28;
        private const int Seed = 20261203;

        [MenuItem("BlastLab/Build Quarry Environment")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static void Build()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); // FIRST (objects created earlier would unload)
            EnsureFolder("Assets/_BlastLab/Art/Materials", "Environment");
            EnsureFolder("Assets/_BlastLab/Art/Meshes", "Environment");

            var old = GameObject.Find("Environment");
            if (old != null) Object.DestroyImmediate(old);
            var oldFloor = GameObject.Find("Floor"); // the original 50 x 50 m plane
            if (oldFloor != null) Object.DestroyImmediate(oldFloor);

            var root = new GameObject("Environment");
            var concrete = TexturedMaterial("Env_Concrete", "Concrete034", 0.3f);
            var gravel = TexturedMaterial("Env_Gravel", "Gravel043", 0.3f);
            var rock = TexturedMaterial("Env_Rock", "Rock051", 1f / WallTextureTile);

            // Pad: top face at y = 0, exactly where the grid starts.
            var pad = Child(root, "Pad", SaveMesh(BoxMesh(new Vector3(PadHalfSize * 2f, 0.3f, PadHalfSize * 2f), "Env_Pad")), concrete);
            pad.transform.localPosition = new Vector3(0f, -0.15f, 0f);
            pad.AddComponent<BoxCollider>();

            // Quarry floor: a wide disc just below the pad, so debris thrown off the pad lands on it.
            var floor = Child(root, "QuarryFloor", SaveMesh(DiscMesh(FloorRadius, 64, "Env_Floor")), gravel);
            floor.transform.localPosition = new Vector3(0f, -0.03f, 0f);
            var floorCollider = floor.AddComponent<BoxCollider>();
            floorCollider.center = new Vector3(0f, -0.5f, 0f);
            floorCollider.size = new Vector3(FloorRadius * 2f, 1f, FloorRadius * 2f);

            var walls = Child(root, "QuarryWalls", SaveMesh(WallMesh("Env_Walls")), rock);
            walls.AddComponent<MeshCollider>();

            BuildBoulders(root, rock);
            BuildBarriers(root, concrete);
            SetUpSky();

            foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("BlastLab: quarry environment built.");
        }

        // ---------- Walls ----------

        // Terraced ring: slope up, ledge, slope up... then the rim plateau. Radius and heights get low-frequency
        // noise so the pit looks dug, not turned on a lathe.
        private static Mesh WallMesh(string name)
        {
            var profile = new List<Vector2> { new Vector2(0f, 0f) }; // x = extra radius, y = height
            var r = 0f;
            for (var b = 0; b < Benches; b++)
            {
                r += BenchSlopeRun;
                profile.Add(new Vector2(r, (b + 1) * BenchRise));
                r += LedgeDepth;
                profile.Add(new Vector2(r, (b + 1) * BenchRise));
            }
            profile[profile.Count - 1] = new Vector2(r + 60f, Benches * BenchRise); // rim plateau to the horizon

            var rings = profile.Count;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            // Positions first. All noise is sampled on a circle (cos, sin of the angle), so the first and the last
            // segment meet exactly — no crack where the ring closes.
            var positions = new Vector3[WallSegments + 1, rings];
            for (var s = 0; s <= WallSegments; s++)
            {
                var angle = (s % WallSegments) / (float)WallSegments * Mathf.PI * 2f;
                var cos = Mathf.Cos(angle);
                var sin = Mathf.Sin(angle);
                var dir = new Vector3(sin, 0f, cos);
                var baseRadius = BaseRadius(angle);
                for (var p = 0; p < rings; p++)
                {
                    var point = profile[p];
                    var isLedge = p > 0 && Mathf.Approximately(point.y, profile[p - 1].y);
                    var rough = (Mathf.PerlinNoise(cos * 9f + p * 1.7f + 20f, sin * 9f + point.y * 0.13f + 20f) - 0.5f) * (isLedge ? 1.2f : 3f);
                    var height = point.y + (p == 0 ? 0f : (Mathf.PerlinNoise(cos * 5f + p * 2.3f + 40f, sin * 5f + 40f) - 0.5f) * 1.6f);
                    positions[s, p] = dir * (baseRadius + point.x + rough) + Vector3.up * height;
                }
            }

            // UVs in metres: v = distance up the profile; u = distance around the pit, the SAME for every ring of a
            // segment. (A separate u per ring sheared the texture across each slope: rings have different lengths,
            // so their u drifted apart further round the pit and the rock looked smeared.) u follows one reference
            // ring, the average of the wall rings, rescaled to a whole number of tiles so the seam matches.
            const float tile = WallTextureTile;
            var wallRings = rings - 1; // the outer rim edge is far away and flat: leave it out of the average
            var arcAt = new float[WallSegments + 1];
            for (var s = 1; s <= WallSegments; s++)
            {
                var step = 0f;
                for (var p = 0; p < wallRings; p++) step += Vector3.Distance(positions[s - 1, p], positions[s, p]);
                arcAt[s] = arcAt[s - 1] + step / wallRings;
            }
            var referenceLength = arcAt[WallSegments];
            var tiles = Mathf.Max(1f, Mathf.Round(referenceLength / tile));

            for (var s = 0; s <= WallSegments; s++)
            {
                var u = arcAt[s] / referenceLength * tiles * tile;
                var along = 0f;
                for (var p = 0; p < rings; p++)
                {
                    if (p > 0) along += Vector3.Distance(positions[s, p - 1], positions[s, p]);
                    vertices.Add(positions[s, p]);
                    uvs.Add(new Vector2(u, along));
                }
            }

            for (var s = 0; s < WallSegments; s++)
            for (var p = 0; p < rings - 1; p++)
            {
                var a = s * rings + p;
                var b = (s + 1) * rings + p;
                // Faces point inward (towards the pit), the side the player sees.
                triangles.Add(a); triangles.Add(a + 1); triangles.Add(b);
                triangles.Add(b); triangles.Add(a + 1); triangles.Add(b + 1);
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();

            // The first and last segment share positions but are separate vertices (the UV seam): give both the same
            // normal and tangent, otherwise the lighting shows a vertical line where the ring closes.
            var normals = mesh.normals;
            var tangents = mesh.tangents;
            var last = WallSegments * rings;
            for (var p = 0; p < rings; p++)
            {
                var normal = (normals[p] + normals[last + p]).normalized;
                normals[p] = normals[last + p] = normal;
                var tangent = ((Vector3)tangents[p] + (Vector3)tangents[last + p]).normalized;
                tangents[p] = tangents[last + p] = new Vector4(tangent.x, tangent.y, tangent.z, tangents[p].w);
            }
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Distance from the centre to the foot of the wall in a direction (smooth noise around the pit).</summary>
        private static float BaseRadius(float angle) =>
            WallStartRadius + (Mathf.PerlinNoise(Mathf.Cos(angle) * 1.5f + 3f, Mathf.Sin(angle) * 1.5f + 3f) - 0.5f) * 14f;

        // ---------- Boulders ----------

        // Each boulder is dropped onto the real surface (a ray from above against the floor and wall colliders),
        // so none float in the air or hang in front of a ledge.
        private static void BuildBoulders(GameObject root, Material rock)
        {
            var random = new System.Random(Seed);
            var variants = new Mesh[4];
            for (var i = 0; i < variants.Length; i++) variants[i] = SaveMesh(BoulderMesh(Seed + i, $"Env_Boulder_{i}"));

            var holder = new GameObject("Boulders");
            holder.transform.SetParent(root.transform, false);
            Physics.SyncTransforms();

            for (var i = 0; i < BoulderCount; i++)
            {
                var angle = (float)random.NextDouble() * Mathf.PI * 2f;
                var foot = BaseRadius(angle);
                // Mostly at the foot of the walls, some on the first ledge, a few scattered on the floor.
                var place = random.NextDouble();
                float radius;
                if (place < 0.6) radius = foot - 2.5f + (float)random.NextDouble() * 2f;
                else if (place < 0.85) radius = foot + BenchSlopeRun + 2.5f + (float)random.NextDouble() * (LedgeDepth - 4.5f);
                else radius = 28f + (float)random.NextDouble() * Mathf.Max(1f, foot - 34f);

                var position = new Vector3(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);
                if (!Physics.Raycast(position + Vector3.up * 100f, Vector3.down, out var hit, 200f)) continue;
                if (hit.normal.y < 0.6f) continue; // landed on a steep slope: skip rather than stick to a cliff

                var size = 0.8f + (float)random.NextDouble() * (place < 0.85 ? 2.4f : 1.2f);
                var go = Child(holder, "Boulder", variants[random.Next(variants.Length)], rock);
                var scale = new Vector3(size * (0.9f + (float)random.NextDouble() * 0.5f), size * (0.6f + (float)random.NextDouble() * 0.3f), size);
                go.transform.localPosition = hit.point - Vector3.up * scale.y * 0.3f; // sunk a little into the ground
                go.transform.localRotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
                go.transform.localScale = scale;
            }
        }

        // Noise-displaced icosphere, flat shaded, box-projected UVs (no seams to hide).
        private static Mesh BoulderMesh(int seed, string name)
        {
            var random = new System.Random(seed);
            var offset = new Vector3((float)random.NextDouble() * 50f, (float)random.NextDouble() * 50f, (float)random.NextDouble() * 50f);
            var (points, faces) = Icosphere(2);
            for (var i = 0; i < points.Count; i++)
            {
                var p = points[i];
                var n = Mathf.PerlinNoise(p.x * 1.7f + offset.x, p.y * 1.7f + offset.y) * 0.6f
                      + Mathf.PerlinNoise(p.z * 3.1f + offset.z, p.x * 3.1f + offset.x) * 0.25f;
                points[i] = p * (0.75f + n * 0.5f);
            }

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach (var (a, b, c) in faces)
            {
                var pa = points[a];
                var pb = points[b];
                var pc = points[c];
                var normal = Vector3.Cross(pb - pa, pc - pa);
                var ax = Mathf.Abs(normal.x);
                var ay = Mathf.Abs(normal.y);
                var az = Mathf.Abs(normal.z);
                foreach (var p in new[] { pa, pb, pc })
                {
                    triangles.Add(vertices.Count);
                    vertices.Add(p);
                    uvs.Add(ay >= ax && ay >= az ? new Vector2(p.x, p.z) : ax >= az ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Unit icosphere; faces wound so Cross(b - a, c - a) points outward (Unity front faces).
        private static (List<Vector3>, List<(int, int, int)>) Icosphere(int subdivisions)
        {
            var t = (1f + Mathf.Sqrt(5f)) / 2f;
            var points = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (var i = 0; i < points.Count; i++) points[i] = points[i].normalized;
            var faces = new List<(int, int, int)>
            {
                (0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
                (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1),
            };

            for (var s = 0; s < subdivisions; s++)
            {
                var cache = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    var key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out var index)) return index;
                    points.Add(((points[a] + points[b]) * 0.5f).normalized);
                    cache[key] = points.Count - 1;
                    return points.Count - 1;
                }
                var next = new List<(int, int, int)>();
                foreach (var (a, b, c) in faces)
                {
                    var ab = Mid(a, b);
                    var bc = Mid(b, c);
                    var ca = Mid(c, a);
                    next.Add((a, ab, ca)); next.Add((b, bc, ab)); next.Add((c, ca, bc)); next.Add((ab, bc, ca));
                }
                faces = next;
            }

            // Make winding outward for Unity regardless of the source table's convention.
            for (var i = 0; i < faces.Count; i++)
            {
                var (a, b, c) = faces[i];
                if (Vector3.Dot(Vector3.Cross(points[b] - points[a], points[c] - points[a]), points[a] + points[b] + points[c]) < 0f)
                    faces[i] = (a, c, b);
            }
            return (points, faces);
        }

        // ---------- Barriers ----------

        // Concrete road barriers (jersey profile) along three sides of the pad, the near side left open for the view.
        // Solid geometry (no transparency), with colliders so debris bounces off them.
        private static void BuildBarriers(GameObject root, Material concrete)
        {
            const float length = 3f;
            const float gap = 0.4f;
            var holder = new GameObject("Barriers");
            holder.transform.SetParent(root.transform, false);
            var mesh = SaveMesh(BarrierMesh(length, "Env_Barrier"));
            var edge = PadHalfSize + 1.2f;
            var count = Mathf.FloorToInt(edge * 2f / (length + gap));
            var span = count * (length + gap) - gap;

            void Side(Vector3 centre, Vector3 along)
            {
                for (var i = 0; i < count; i++)
                {
                    var offset = -span * 0.5f + length * 0.5f + i * (length + gap);
                    var go = Child(holder, "Barrier", mesh, concrete);
                    go.transform.localPosition = centre + along * offset;
                    // The barrier mesh is long along its local X: turn X onto the side's direction.
                    go.transform.localRotation = Quaternion.FromToRotation(Vector3.right, along);
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 0.4f, 0f);
                    box.size = new Vector3(length, 0.8f, 0.5f);
                }
            }

            Side(new Vector3(0f, 0f, edge), Vector3.right);
            Side(new Vector3(-edge, 0f, 0f), Vector3.forward);
            Side(new Vector3(edge, 0f, 0f), Vector3.forward);
        }

        // Profile in the YZ plane extruded along X; flat-shaded faces, UVs in metres; pivot at the bottom centre.
        private static Mesh BarrierMesh(float length, string name)
        {
            var profile = new[]
            {
                new Vector2(-0.3f, 0f), new Vector2(0.3f, 0f), new Vector2(0.3f, 0.08f), new Vector2(0.12f, 0.3f),
                new Vector2(0.08f, 0.8f), new Vector2(-0.08f, 0.8f), new Vector2(-0.12f, 0.3f), new Vector2(-0.3f, 0.08f),
            }; // (z, y), counter-clockwise seen from +X
            var half = length * 0.5f;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            var along = 0f;
            for (var i = 0; i < profile.Length; i++)
            {
                var a = profile[i];
                var b = profile[(i + 1) % profile.Length];
                var segment = Vector2.Distance(a, b);
                var start = vertices.Count;
                vertices.Add(new Vector3(-half, a.y, a.x)); uvs.Add(new Vector2(0f, along));
                vertices.Add(new Vector3(half, a.y, a.x)); uvs.Add(new Vector2(length, along));
                vertices.Add(new Vector3(half, b.y, b.x)); uvs.Add(new Vector2(length, along + segment));
                vertices.Add(new Vector3(-half, b.y, b.x)); uvs.Add(new Vector2(0f, along + segment));
                along += segment;
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }

            foreach (var side in new[] { -1f, 1f })
            {
                var start = vertices.Count;
                foreach (var p in profile)
                {
                    vertices.Add(new Vector3(side * half, p.y, p.x));
                    uvs.Add(new Vector2(p.x, p.y));
                }
                for (var k = 1; k < profile.Length - 1; k++)
                    triangles.AddRange(side > 0f ? new[] { start, start + k + 1, start + k } : new[] { start, start + k, start + k + 1 });
            }

            // Make every triangle face outward (away from the barrier's centre line), whatever the order above.
            for (var t = 0; t < triangles.Count; t += 3)
            {
                var p0 = vertices[triangles[t]];
                var p1 = vertices[triangles[t + 1]];
                var p2 = vertices[triangles[t + 2]];
                var normal = Vector3.Cross(p1 - p0, p2 - p0);
                var centre = (p0 + p1 + p2) / 3f;
                if (Vector3.Dot(normal, centre - new Vector3(Mathf.Clamp(centre.x, -half * 0.5f, half * 0.5f), 0.35f, 0f)) < 0f)
                {
                    var swap = triangles[t + 1];
                    triangles[t + 1] = triangles[t + 2];
                    triangles[t + 2] = swap;
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------- Sky and lighting ----------

        // HDRI as the skybox and reflection source; ambient light and fog colours sampled from it; the sun is turned
        // towards the HDRI's brightest point so shadows match the sky.
        private static void SetUpSky()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(SkyPath);
            importer.textureShape = TextureImporterShape.TextureCube;
            importer.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            importer.maxTextureSize = 1024;
            importer.mipmapEnabled = true;
            importer.isReadable = false;
            importer.SaveAndReimport();
            var cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(SkyPath);

            var skyPath = $"{MaterialDir}/Env_Sky.mat";
            AssetDatabase.DeleteAsset(skyPath);
            var sky = new Material(Shader.Find("Skybox/Cubemap"));
            sky.SetTexture("_Tex", cubemap);
            sky.SetFloat("_Exposure", 1f);
            AssetDatabase.CreateAsset(sky, skyPath);

            var (sunDirection, zenith, horizon, ground) = AnalyseSky();

            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // The HDRI is bright; full-strength ambient washes the scene out next to the sun.
            const float ambientScale = 0.5f;
            RenderSettings.ambientSkyColor = zenith * ambientScale;
            RenderSettings.ambientEquatorColor = horizon * ambientScale;
            RenderSettings.ambientGroundColor = ground * ambientScale;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cubemap;
            RenderSettings.reflectionIntensity = 0.8f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 260f;
            RenderSettings.fogColor = horizon;

            var sun = GameObject.Find("Directional Light");
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.LookRotation(-sunDirection);
                RenderSettings.sun = sun.GetComponent<Light>();
            }
        }

        // Reads a small copy of the HDRI: the brightest pixel gives the sun direction; average rows give colours.
        private static (Vector3 sun, Color zenith, Color horizon, Color ground) AnalyseSky()
        {
            const string probePath = "Assets/_BlastLab/Art/Sky/_probe.hdr";
            AssetDatabase.CopyAsset(SkyPath, probePath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(probePath);
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.isReadable = true;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 256;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(probePath);
            var pixels = texture.GetPixels();
            var w = texture.width;
            var h = texture.height;

            var best = 0;
            var bestLuminance = 0f;
            for (var i = 0; i < pixels.Length; i++)
            {
                var l = pixels[i].r * 0.2126f + pixels[i].g * 0.7152f + pixels[i].b * 0.0722f;
                if (l > bestLuminance) { bestLuminance = l; best = i; }
            }

            // Unity's cylindrical mapping: u = 0.5 looks along +Z, u grows towards +X... (see EquirectToDirection).
            var u = (best % w + 0.5f) / w;
            var v = (best / w + 0.5f) / h;
            var sun = EquirectToDirection(u, v);

            Color RowAverage(float vRow)
            {
                var row = Mathf.Clamp(Mathf.RoundToInt(vRow * h), 0, h - 1);
                var sum = Color.black;
                for (var x = 0; x < w; x++) sum += pixels[row * w + x];
                var c = sum / w;
                return new Color(Mathf.Min(c.r, 1.5f), Mathf.Min(c.g, 1.5f), Mathf.Min(c.b, 1.5f), 1f);
            }

            var zenith = RowAverage(0.85f);
            var horizon = RowAverage(0.52f);
            var ground = Color.Lerp(new Color(0.35f, 0.31f, 0.27f), horizon, 0.3f); // gravel bounce, the HDRI has no ground

            AssetDatabase.DeleteAsset(probePath);
            return (sun, zenith, horizon, ground);
        }

        /// <summary>Direction for a point of an equirectangular (latitude-longitude) image, v = 1 at the top.</summary>
        public static Vector3 EquirectToDirection(float u, float v)
        {
            var longitude = (u - 0.5f) * Mathf.PI * 2f;
            var latitude = (v - 0.5f) * Mathf.PI;
            return new Vector3(Mathf.Sin(longitude) * Mathf.Cos(latitude), Mathf.Sin(latitude), Mathf.Cos(longitude) * Mathf.Cos(latitude));
        }

        // ---------- Materials and meshes ----------

        private static Material TexturedMaterial(string name, string id, float tiling)
        {
            var dir = $"{TextureDir}/{id}";
            var color = Texture($"{dir}/{id}_Color.jpg", TextureImporterType.Default, true, 1024);
            var normal = Texture($"{dir}/{id}_NormalGL.jpg", TextureImporterType.NormalMap, false, 1024);
            var mask = SmoothnessMap($"{dir}/{id}_Roughness.jpg", $"{dir}/{id}_MetalSmooth.png", null);

            var material = NewLit(name);
            material.SetTexture("_BaseMap", color);
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", mask);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.SetFloat("_Smoothness", 1f);
            material.mainTextureScale = Vector2.one * tiling;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Texture2D Load(string path)
        {
            var texture = new Texture2D(2, 2);
            texture.LoadImage(File.ReadAllBytes(path));
            return texture;
        }

        private static Texture2D SmoothnessMap(string roughnessPath, string outPath, string metalPath)
        {
            var rough = Load(roughnessPath);
            var src = rough.GetPixels32();
            var dst = new Color32[src.Length];
            for (var i = 0; i < src.Length; i++) dst[i] = new Color32(0, 0, 0, (byte)(255 - src[i].r));
            var output = new Texture2D(rough.width, rough.height, TextureFormat.RGBA32, false);
            output.SetPixels32(dst);
            File.WriteAllBytes(outPath, output.EncodeToPNG());
            AssetDatabase.ImportAsset(outPath);
            return Texture(outPath, TextureImporterType.Default, false, 512);
        }

        private static Texture2D Texture(string path, TextureImporterType type, bool sRGB, int maxSize)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = type;
            importer.sRGBTexture = sRGB;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = maxSize;
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = maxSize;
            android.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material NewLit(string name)
        {
            var path = $"{MaterialDir}/{name}.mat";
            AssetDatabase.DeleteAsset(path);
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static GameObject Child(GameObject parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return go;
        }

        private static Mesh SaveMesh(Mesh mesh)
        {
            var path = $"{MeshDir}/{mesh.name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static Mesh DiscMesh(float radius, int segments, string name)
        {
            var vertices = new List<Vector3> { Vector3.zero };
            var uvs = new List<Vector2> { Vector2.zero };
            var triangles = new List<int>();
            for (var i = 0; i <= segments; i++)
            {
                var angle = i / (float)segments * Mathf.PI * 2f;
                var p = new Vector3(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);
                vertices.Add(p);
                uvs.Add(new Vector2(p.x, p.z));
                if (i > 0) { triangles.Add(0); triangles.Add(i); triangles.Add(i + 1); }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Box centred on the origin with UVs in metres.
        private static Mesh BoxMesh(Vector3 size, string name)
        {
            var normals = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var half = size * 0.5f;
            var signs = new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) };
            foreach (var n in normals)
            {
                Vector3 u, v;
                if (Mathf.Abs(n.y) > 0.5f) { u = Vector3.right; v = n.y > 0 ? Vector3.forward : Vector3.back; }
                else { u = Vector3.Cross(n, Vector3.up); v = Vector3.up; }
                var corners = new Vector3[4];
                for (var k = 0; k < 4; k++) corners[k] = Vector3.Scale(n + u * signs[k].x + v * signs[k].y, half);
                foreach (var t in new[] { 0, 1, 2, 0, 2, 3 })
                {
                    triangles.Add(vertices.Count);
                    vertices.Add(corners[t]);
                    uvs.Add(new Vector2(Vector3.Dot(corners[t], u), Vector3.Dot(corners[t], v)));
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            var temp = GameObject.CreatePrimitive(type);
            var mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(temp);
            return mesh;
        }

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{child}")) AssetDatabase.CreateFolder(parent, child);
        }
    }
}
