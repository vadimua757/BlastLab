using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlastLab.Editor
{
    /// <summary>
    /// Builds the pre-made break pieces of every catalog object (BlastLab ▸ Generate Fracture Sets).
    /// Run it again after changing an object's prefab. The style comes from each SandboxObjectConfig:
    /// Voronoi (box parts named "Box_*" split into chunks; wood along the grain), Parts (the prefab's own parts,
    /// grouped by name: Bag, Door group, Body group, Visual = imported model; pallets: stringers and bottom boards of each
    /// "Pallet" as one frame piece, deck boards one by one, merged with <see cref="PlankGrouper"/> (lower pallets first)
    /// until the object fits the piece limit minus the chip reserve),
    /// Planks (board box), Staves (wooden barrel), Panels (cardboard). Prebuilt objects are skipped: their pieces are
    /// made together with the model by BlastLab ▸ Build Yard Props.
    /// </summary>
    public static class FractureGenerator
    {
        private const string OutputDir = "Assets/_BlastLab/ScriptableObjects/Fracture";
        private const string ItemMaterials = "Assets/_BlastLab/Art/Materials/Items";
        private const float Cell = 0.5f;

        private static readonly HashSet<string> DoorParts = new HashSet<string>
            { "Door", "Dial", "HandleBar", "HandleTop", "HandleBottom", "HingeTop", "HingeBottom" };

        private static readonly HashSet<string> PalletBoards = new HashSet<string> { "Deck", "Bottom", "Stringer" };

        // Most gap between two pallet boards that may become one piece (deck boards lie about 0.1 m apart).
        private const float PalletBoardGap = 0.25f;

        [MenuItem("BlastLab/Generate Fracture Sets")]
        public static void GenerateAll()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>("Assets/_BlastLab/ScriptableObjects/Catalog/ObjectCatalog.asset");
            foreach (var config in catalog.Objects)
            {
                if (config == null || config.Category == ObjectCategory.Charge) continue;
                if (config.FractureStyle == FractureStyle.Prebuilt) continue;
                Generate(config);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("BlastLab: fracture sets generated.");
        }

        /// <summary>Builds the pieces of one object. A Prebuilt object keeps its own set (returned unchanged, may be null).</summary>
        public static FractureSet Generate(SandboxObjectConfig config)
        {
            if (config.FractureStyle == FractureStyle.Prebuilt) return config.Fracture;
            if (!AssetDatabase.IsValidFolder(OutputDir)) AssetDatabase.CreateFolder("Assets/_BlastLab/ScriptableObjects", "Fracture");
            var path = $"{OutputDir}/{config.Id}_Fracture.asset";
            var set = AssetDatabase.LoadAssetAtPath<FractureSet>(path);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<FractureSet>();
                AssetDatabase.CreateAsset(set, path);
            }
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(path))
                if (sub is Mesh) Object.DestroyImmediate(sub, true);

            var footprint = (Vector3)config.SizeInCells * Cell;
            var meshes = new List<Mesh>();
            var fragments = new List<FractureSet.Fragment>();

            switch (config.FractureStyle)
            {
                case FractureStyle.Voronoi: BuildVoronoi(config, fragments, meshes); break;
                case FractureStyle.Parts: BuildParts(config.Prefab, fragments, meshes); break;
                case FractureStyle.Planks: BuildPlanks(footprint, Load("Wood_Crate"), fragments, meshes); break;
                case FractureStyle.Staves: BuildStaves(footprint, Load("Wood_Barrel"), Load("Iron_Dark"), fragments, meshes); break;
                case FractureStyle.Panels: BuildPanels(footprint, Load("Cardboard"), fragments, meshes); break;
            }

            foreach (var mesh in meshes) AssetDatabase.AddObjectToAsset(mesh, set);
            set.SetFragments(fragments.ToArray());
            EditorUtility.SetDirty(set);

            var so = new SerializedObject(config);
            so.FindProperty("fracture").objectReferenceValue = set;
            so.ApplyModifiedPropertiesWithoutUndo();
            return set;
        }

        // ---------- Voronoi ----------

        private static void BuildVoronoi(SandboxObjectConfig config, List<FractureSet.Fragment> fragments, List<Mesh> meshes)
        {
            var root = config.Prefab.transform;
            var random = new System.Random(config.Id.GetHashCode());
            foreach (var renderer in config.Prefab.GetComponentsInChildren<MeshRenderer>())
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.name.StartsWith("Box_")) continue;

                var toRoot = root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                var center = toRoot.MultiplyPoint(filter.sharedMesh.bounds.center);
                var size = filter.sharedMesh.bounds.size;
                List<FractureCell> cells;
                if (config.MaterialKind == MaterialKind.Wood)
                {
                    var seeds = GrainSeeds(center, size, random.Next(), out var stretch);
                    cells = VoronoiFracture.FractureBox(center, size, seeds, stretch);
                }
                else
                {
                    cells = VoronoiFracture.FractureBox(center, size, ChunkSeeds(center, size, random));
                }

                foreach (var cell in cells)
                {
                    var mesh = CellMesh(cell, center, $"{config.Id}_piece_{fragments.Count}");
                    meshes.Add(mesh);
                    var material = renderer.sharedMaterial;
                    fragments.Add(Fragment(mesh, new[] { material, material }, cell.Centroid, Quaternion.identity, Vector3.one, cell.Volume));
                }
            }
        }

        // Wood: splinters along the longest side (the grain). Distances along the grain count 4x less, one seed per
        // ~1 m of length, two across where the part is thick enough (TASK 015: was 1.4 m, the beam now breaks into 12).
        private static List<Vector3> GrainSeeds(Vector3 center, Vector3 size, int seed, out Vector3 stretch)
        {
            const float grain = 4f;
            int Across(float s) => s >= 0.3f ? 2 : 1;
            int Along(float s) => Mathf.Max(1, Mathf.RoundToInt(s / 1.0f));

            var longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            Vector3Int grid;
            if (Mathf.Approximately(longest, size.x))
            {
                grid = new Vector3Int(Along(size.x), Across(size.y), Across(size.z));
                stretch = new Vector3(grain, 1f, 1f);
            }
            else if (Mathf.Approximately(longest, size.y))
            {
                grid = new Vector3Int(Across(size.x), Along(size.y), Across(size.z));
                stretch = new Vector3(1f, grain, 1f);
            }
            else
            {
                grid = new Vector3Int(Across(size.x), Across(size.y), Along(size.z));
                stretch = new Vector3(1f, 1f, grain);
            }
            return VoronoiFracture.GridSeeds(center, size, grid, 0.7f, seed);
        }

        // Concrete: irregular blocks, roughly one per 0.03 m³ (2 to 10).
        private static List<Vector3> ChunkSeeds(Vector3 center, Vector3 size, System.Random random)
        {
            var count = Mathf.Clamp(Mathf.RoundToInt(size.x * size.y * size.z / 0.03f), 2, 10);
            var seeds = new List<Vector3>(count);
            for (var i = 0; i < count; i++)
                seeds.Add(center + Vector3.Scale(size, new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f)) * 0.9f);
            return seeds;
        }

        // Sub-mesh 0: original outside (box UVs in metres, matching the intact part); sub-mesh 1: broken inside.
        private static Mesh CellMesh(FractureCell cell, Vector3 partCenter, string name)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var outside = new List<int>();
            var inside = new List<int>();

            foreach (var face in cell.Faces)
            {
                var n = face.Normal;
                Vector3 u, v;
                if (!face.IsCut && Mathf.Abs(n.y) > 0.5f) { u = Vector3.right; v = n.y > 0f ? Vector3.forward : Vector3.back; }
                else if (!face.IsCut) { u = Vector3.Cross(n, Vector3.up); v = Vector3.up; }
                else { u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized; v = Vector3.Cross(n, u); }

                var start = vertices.Count;
                foreach (var p in face.Points)
                {
                    vertices.Add(p - cell.Centroid);
                    normals.Add(n);
                    var local = p - partCenter;
                    uvs.Add(new Vector2(Vector3.Dot(local, u), Vector3.Dot(local, v)));
                }

                // Points satisfy Cross(p1 - p0, p2 - p0) · normal > 0, which is Unity's front-face order (same as the block meshes).
                var target = face.IsCut ? inside : outside;
                for (var k = 1; k < face.Points.Count - 1; k++)
                {
                    target.Add(start);
                    target.Add(start + k);
                    target.Add(start + k + 1);
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(outside, 0);
            mesh.SetTriangles(inside, 1);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------- Parts ----------

        private static void BuildParts(GameObject prefab, List<FractureSet.Fragment> fragments, List<Mesh> meshes)
        {
            var root = prefab.transform;
            var groups = new Dictionary<string, List<MeshRenderer>>();
            var order = new List<string>();
            var counter = 0;
            var boards = new List<MeshRenderer>();

            foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>())
            {
                if (IsPalletBoard(renderer.transform))
                {
                    boards.Add(renderer);
                    continue;
                }
                var key = GroupKey(renderer.transform, ref counter);
                if (!groups.TryGetValue(key, out var list))
                {
                    list = new List<MeshRenderer>();
                    groups.Add(key, list);
                    order.Add(key);
                }
                list.Add(renderer);
            }

            foreach (var key in order)
            {
                AddGroup(root, groups[key], $"{prefab.name}_{key}", fragments, meshes);
            }

            if (boards.Count > 0) AddPalletBoards(prefab, boards, fragments, meshes);
        }

        // One piece per part of the group: a single part keeps its own mesh, several are combined.
        private static void AddGroup(Transform root, List<MeshRenderer> group, string name, List<FractureSet.Fragment> fragments,
            List<Mesh> meshes)
        {
            if (group.Count == 1)
            {
                // A single part: reuse its mesh with its own pose instead of storing a copy.
                var part = group[0];
                var partMesh = part.GetComponent<MeshFilter>().sharedMesh;
                var position = root.InverseTransformPoint(part.transform.position);
                var rotation = Quaternion.Inverse(root.rotation) * part.transform.rotation;
                var scale = part.transform.lossyScale;
                var size = Vector3.Scale(partMesh.bounds.size, scale);
                fragments.Add(Fragment(partMesh, part.sharedMaterials, position, rotation, scale, size.x * size.y * size.z * 0.6f));
                return;
            }

            var mesh = CombineGroup(root, group, name, out var materials, out var center, out var volume);
            meshes.Add(mesh);
            fragments.Add(Fragment(mesh, materials, center, Quaternion.identity, Vector3.one, volume));
        }

        // Pallets: the hidden underside of each pallet (its stringers and bottom boards, nailed together) is one "frame"
        // piece, so the budget goes to the deck boards people see. Deck boards are merged side by side (narrowest first,
        // lower pallets first, see PlankGrouper) until the whole object has at most the piece limit minus the chip reserve;
        // with the default 24 - 2 the top deck stays as single boards.
        private static void AddPalletBoards(GameObject prefab, List<MeshRenderer> boards, List<FractureSet.Fragment> fragments,
            List<Mesh> meshes)
        {
            var root = prefab.transform;
            var palletBottom = new Dictionary<Transform, float>();
            var frames = new Dictionary<Transform, List<MeshRenderer>>();
            var frameOrder = new List<Transform>();
            var deck = new List<MeshRenderer>();
            var bounds = new List<Bounds>();
            foreach (var board in boards)
            {
                var b = RootBounds(root, board);
                var pallet = board.transform.parent;
                palletBottom[pallet] = palletBottom.TryGetValue(pallet, out var y) ? Mathf.Min(y, b.min.y) : b.min.y;
                if (board.name == "Deck")
                {
                    deck.Add(board);
                    bounds.Add(b);
                    continue;
                }
                if (!frames.TryGetValue(pallet, out var frame))
                {
                    frame = new List<MeshRenderer>();
                    frames.Add(pallet, frame);
                    frameOrder.Add(pallet);
                }
                frame.Add(board);
            }
            var priority = new List<float>(deck.Count);
            foreach (var board in deck) priority.Add(palletBottom[board.transform.parent]);

            var target = Mathf.Max(1, YardBudgets.BreakPieceTarget(YardBudgets.LoadDestructionSettings()) - fragments.Count - frameOrder.Count);
            var groups = PlankGrouper.Group(bounds, target, priority, PalletBoardGap);
            for (var g = 0; g < groups.Length; g++)
            {
                var members = new List<MeshRenderer>(groups[g].Length);
                foreach (var index in groups[g]) members.Add(deck[index]);
                AddGroup(root, members, $"{prefab.name}_boards_{g}", fragments, meshes);
            }
            for (var f = 0; f < frameOrder.Count; f++)
                AddGroup(root, frames[frameOrder[f]], $"{prefab.name}_frame_{f}", fragments, meshes);
        }

        private static bool IsPalletBoard(Transform part) =>
            PalletBoards.Contains(part.name) && part.parent != null && part.parent.name == "Pallet";

        // Bounds of one renderer's mesh in the prefab's space.
        private static Bounds RootBounds(Transform root, MeshRenderer renderer)
        {
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            var toRoot = root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            var b = mesh.bounds;
            var result = new Bounds(toRoot.MultiplyPoint(b.center), Vector3.zero);
            for (var c = 0; c < 8; c++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                result.Encapsulate(toRoot.MultiplyPoint(corner));
            }
            return result;
        }

        private static string GroupKey(Transform part, ref int counter)
        {
            for (var t = part; t != null; t = t.parent)
                if (t.name == "Visual") return "visual";
            if (DoorParts.Contains(part.name)) return "door";
            if (part.name == "Body" || part.name == "Plinth") return "body";
            return $"part_{counter++}";
        }

        private static Mesh CombineGroup(Transform root, List<MeshRenderer> renderers, string name,
            out Material[] materials, out Vector3 center, out float volume)
        {
            // Bounds of the group in the prefab's space.
            var bounds = new Bounds();
            var first = true;
            foreach (var renderer in renderers)
            {
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                var toRoot = root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                var b = mesh.bounds;
                for (var c = 0; c < 8; c++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    var p = toRoot.MultiplyPoint(corner);
                    if (first) { bounds = new Bounds(p, Vector3.zero); first = false; }
                    else bounds.Encapsulate(p);
                }
            }
            center = bounds.center;
            volume = bounds.size.x * bounds.size.y * bounds.size.z * 0.6f; // pieces are not solid boxes

            var byMaterial = new Dictionary<Material, List<CombineInstance>>();
            var materialOrder = new List<Material>();
            foreach (var renderer in renderers)
            {
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                var matrix = Matrix4x4.Translate(-center) * root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                var shared = renderer.sharedMaterials;
                for (var s = 0; s < mesh.subMeshCount; s++)
                {
                    var material = shared[Mathf.Min(s, shared.Length - 1)];
                    if (!byMaterial.TryGetValue(material, out var list))
                    {
                        list = new List<CombineInstance>();
                        byMaterial.Add(material, list);
                        materialOrder.Add(material);
                    }
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = matrix });
                }
            }

            var perMaterial = new CombineInstance[materialOrder.Count];
            var temporary = new List<Mesh>();
            for (var i = 0; i < materialOrder.Count; i++)
            {
                var part = new Mesh { indexFormat = IndexFormat.UInt32 };
                part.CombineMeshes(byMaterial[materialOrder[i]].ToArray(), true, true);
                perMaterial[i] = new CombineInstance { mesh = part, transform = Matrix4x4.identity };
                temporary.Add(part);
            }

            // Choose the index format before combining: changing it afterwards drops the triangles.
            var vertexTotal = 0;
            foreach (var part in temporary) vertexTotal += part.vertexCount;
            var combined = new Mesh { name = name, indexFormat = vertexTotal < 65000 ? IndexFormat.UInt16 : IndexFormat.UInt32 };
            combined.CombineMeshes(perMaterial, false, true);
            combined.RecalculateBounds();
            foreach (var mesh in temporary) Object.DestroyImmediate(mesh);

            materials = materialOrder.ToArray();
            return combined;
        }

        // ---------- Planks, staves, panels ----------

        // A board box: horizontal boards on the four sides, plus top and bottom.
        private static void BuildPlanks(Vector3 size, Material wood, List<FractureSet.Fragment> fragments, List<Mesh> meshes)
        {
            const float t = 0.03f;
            var rows = Mathf.Max(2, Mathf.RoundToInt(size.y / 0.16f));
            var rowHeight = size.y / rows;
            for (var r = 0; r < rows; r++)
            {
                var y = (r + 0.5f) * rowHeight;
                foreach (var side in new[] { -1f, 1f })
                {
                    Board(new Vector3(0f, y, side * (size.z * 0.5f - t * 0.5f)), new Vector3(size.x, rowHeight * 0.95f, t), Quaternion.identity, wood, fragments, meshes);
                    Board(new Vector3(side * (size.x * 0.5f - t * 0.5f), y, 0f), new Vector3(t, rowHeight * 0.95f, size.z - 2f * t), Quaternion.identity, wood, fragments, meshes);
                }
            }

            var lanes = Mathf.Max(2, Mathf.RoundToInt(size.z / 0.16f));
            var laneWidth = (size.z - 2f * t) / lanes;
            for (var l = 0; l < lanes; l++)
            {
                var z = -size.z * 0.5f + t + (l + 0.5f) * laneWidth;
                Board(new Vector3(0f, size.y - t * 0.5f, z), new Vector3(size.x - 2f * t, t, laneWidth * 0.95f), Quaternion.identity, wood, fragments, meshes);
                Board(new Vector3(0f, t * 0.5f, z), new Vector3(size.x - 2f * t, t, laneWidth * 0.95f), Quaternion.identity, wood, fragments, meshes);
            }
        }

        // A wooden barrel: staves in a ring, two iron hoops (three segments each) and two round lids.
        private static void BuildStaves(Vector3 size, Material wood, Material iron, List<FractureSet.Fragment> fragments, List<Mesh> meshes)
        {
            const int staves = 10;
            const float t = 0.04f;
            var radius = Mathf.Min(size.x, size.z) * 0.5f * 0.9f;
            var width = 2f * Mathf.PI * radius / staves * 0.95f;
            for (var i = 0; i < staves; i++)
            {
                var angle = i * 360f / staves;
                var rotation = Quaternion.Euler(0f, angle, 0f);
                Board(rotation * new Vector3(0f, 0f, radius) + Vector3.up * size.y * 0.5f, new Vector3(width, size.y * 0.96f, t), rotation, wood, fragments, meshes);
            }

            foreach (var height in new[] { 0.25f, 0.75f })
            for (var s = 0; s < 3; s++)
            {
                var angle = s * 120f + 60f;
                var rotation = Quaternion.Euler(0f, angle, 0f);
                var chord = 2f * (radius + t) * Mathf.Sin(Mathf.PI / 3f);
                Board(rotation * new Vector3(0f, 0f, (radius + t) * 0.5f) + Vector3.up * size.y * height, new Vector3(chord, 0.05f, 0.012f), rotation, iron, fragments, meshes);
            }

            var cylinder = PrimitiveMesh(PrimitiveType.Cylinder);
            foreach (var y in new[] { 0.04f, size.y - 0.04f })
            {
                var scale = new Vector3(radius * 2f * 0.92f, 0.015f, radius * 2f * 0.92f);
                var lidVolume = Mathf.PI * radius * radius * 0.03f;
                fragments.Add(Fragment(cylinder, new[] { wood }, new Vector3(0f, y, 0f), Quaternion.identity, scale, lidVolume));
            }
        }

        // A thin-walled box: six panels.
        private static void BuildPanels(Vector3 size, Material cardboard, List<FractureSet.Fragment> fragments, List<Mesh> meshes)
        {
            const float t = 0.012f;
            var mid = size.y * 0.5f;
            Board(new Vector3(0f, mid, -size.z * 0.5f + t * 0.5f), new Vector3(size.x, size.y, t), Quaternion.identity, cardboard, fragments, meshes);
            Board(new Vector3(0f, mid, size.z * 0.5f - t * 0.5f), new Vector3(size.x, size.y, t), Quaternion.identity, cardboard, fragments, meshes);
            Board(new Vector3(-size.x * 0.5f + t * 0.5f, mid, 0f), new Vector3(t, size.y, size.z - 2f * t), Quaternion.identity, cardboard, fragments, meshes);
            Board(new Vector3(size.x * 0.5f - t * 0.5f, mid, 0f), new Vector3(t, size.y, size.z - 2f * t), Quaternion.identity, cardboard, fragments, meshes);
            Board(new Vector3(0f, size.y - t * 0.5f, 0f), new Vector3(size.x - 2f * t, t, size.z - 2f * t), Quaternion.identity, cardboard, fragments, meshes);
            Board(new Vector3(0f, t * 0.5f, 0f), new Vector3(size.x - 2f * t, t, size.z - 2f * t), Quaternion.identity, cardboard, fragments, meshes);
        }

        private static void Board(Vector3 position, Vector3 size, Quaternion rotation, Material material,
            List<FractureSet.Fragment> fragments, List<Mesh> meshes)
        {
            var name = $"Board_{size.x:0.###}x{size.y:0.###}x{size.z:0.###}".Replace(',', '.');
            Mesh mesh = null;
            foreach (var existing in meshes)
                if (existing.name == name) { mesh = existing; break; }
            if (mesh == null)
            {
                mesh = BoxMesh(size, name);
                meshes.Add(mesh);
            }
            fragments.Add(Fragment(mesh, new[] { material }, position, rotation, Vector3.one, size.x * size.y * size.z));
        }

        // ---------- Helpers ----------

        private static FractureSet.Fragment Fragment(Mesh mesh, Material[] materials, Vector3 position, Quaternion rotation, Vector3 scale, float volume) =>
            new FractureSet.Fragment
            {
                mesh = mesh,
                materials = materials,
                localPosition = position,
                localRotation = rotation,
                localScale = scale,
                colliderCenter = mesh.bounds.center,
                colliderSize = Vector3.Max(mesh.bounds.size, Vector3.one * 0.01f),
                volume = volume,
            };

        // Box centred on the origin, UVs in metres (same mapping as the block meshes).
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

        private static Material Load(string name)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>($"{ItemMaterials}/{name}.mat");
            if (material == null) Debug.LogError($"FractureGenerator: material {ItemMaterials}/{name}.mat is missing.");
            return material;
        }

        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            var temp = GameObject.CreatePrimitive(type);
            var mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(temp);
            return mesh;
        }
    }
}
