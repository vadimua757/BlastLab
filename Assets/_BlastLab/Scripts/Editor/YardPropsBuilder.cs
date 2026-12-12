using System;
using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BlastLab.Editor
{
    /// <summary>
    /// BlastLab ▸ Build Yard Props: builds the procedural low-poly yard objects (wooden shed, wooden fence, mailbox).
    /// For each one it makes the break pieces (planks, panels, parts), merges them into the intact model
    /// (one mesh, up to two materials) in Art/Models/Yard, writes the prefab and a Prebuilt FractureSet whose pieces are
    /// exactly those parts, and creates the catalog entry through <see cref="ObjectAuthoring.Create"/> when it is missing.
    /// Rerunning updates everything in place (asset GUIDs, ids and catalog order stay). Tune the constants and rerun,
    /// then BlastLab ▸ Rebuild Catalog Icons is done automatically when a graphics device is available.
    /// </summary>
    public static class YardPropsBuilder
    {
        public const string ModelDir = "Assets/_BlastLab/Art/Models/Yard";
        private const string FractureDir = "Assets/_BlastLab/ScriptableObjects/Fracture";
        private const string ItemMaterials = "Assets/_BlastLab/Art/Materials/Items";

        // Sub-mesh slots of every yard prop: 0 = main material (wood), 1 = trim material (iron / paint).
        private const int Main = 0;
        private const int Trim = 1;

        /// <summary>Description of one yard prop and the code that builds its pieces.</summary>
        private sealed class PropSpec
        {
            public string Id;
            public string DisplayName;
            public ObjectCategory Category;
            public DurabilityTier Durability;
            public Vector3Int Cells;
            public MaterialKind Kind;
            public CatalogGroup Group;
            public string MainMaterial;
            public string TrimMaterial;
            public Func<List<Piece>> Build;
        }

        private static readonly PropSpec[] Specs =
        {
            new PropSpec
            {
                Id = "block_shed_wood", DisplayName = "Wooden Shed", Category = ObjectCategory.Block, Durability = DurabilityTier.Light,
                Cells = new Vector3Int(8, 6, 8), Kind = MaterialKind.Wood, Group = CatalogGroup.Yard,
                MainMaterial = "Wood_Crate", TrimMaterial = "Iron_Dark", Build = BuildShed,
            },
            new PropSpec
            {
                Id = "prop_fence_wood", DisplayName = "Wooden Fence", Category = ObjectCategory.Prop, Durability = DurabilityTier.Fragile,
                Cells = new Vector3Int(6, 3, 1), Kind = MaterialKind.Wood, Group = CatalogGroup.Auto,
                MainMaterial = "Wood_Pine", TrimMaterial = "Iron_Dark", Build = BuildFence,
            },
            new PropSpec
            {
                Id = "prop_mailbox", DisplayName = "Mailbox", Category = ObjectCategory.Prop, Durability = DurabilityTier.Fragile,
                Cells = new Vector3Int(1, 3, 1), Kind = MaterialKind.Metal, Group = CatalogGroup.Auto,
                MainMaterial = "Wood_Barrel", TrimMaterial = "SafePaint", Build = BuildMailbox,
            },
        };

        /// <summary>Ids of the objects this tool owns.</summary>
        public static IEnumerable<string> Ids
        {
            get { foreach (var spec in Specs) yield return spec.Id; }
        }

        [MenuItem("BlastLab/Build Yard Props")]
        public static void BuildAll()
        {
            EnsureFolder("Assets/_BlastLab/Art/Models", "Yard");
            var report = new List<string>();
            foreach (var spec in Specs) report.Add(Build(spec));
            AssetDatabase.SaveAssets();
            Debug.Log("BlastLab: yard props built.\n" + string.Join("\n", report));
        }

        // ---------- Pipeline ----------

        private static string Build(PropSpec spec)
        {
            var materials = new[] { LoadMaterial(spec.MainMaterial), LoadMaterial(spec.TrimMaterial) };
            var pieces = spec.Build();
            var footprint = (Vector3)spec.Cells * ObjectAuthoring.CellSize;

            // Pieces: centred meshes with their pose; the intact model is all of them merged.
            var intact = new LowPolyMesh(2);
            var fragments = new List<FractureSet.Fragment>();
            var pieceMeshes = new List<Mesh>();
            foreach (var piece in pieces)
            {
                piece.Finish(out var position, out var rotation);
                intact.Append(piece.Mesh, Matrix4x4.TRS(position, rotation, Vector3.one));
                var mesh = piece.Mesh.ToMesh($"{spec.Id}_{piece.Name}", true, out var used);
                var pieceMaterials = new Material[used.Length];
                for (var i = 0; i < used.Length; i++) pieceMaterials[i] = materials[used[i]];
                pieceMeshes.Add(mesh);
                fragments.Add(new FractureSet.Fragment
                {
                    mesh = mesh,
                    materials = pieceMaterials,
                    localPosition = position,
                    localRotation = rotation,
                    localScale = Vector3.one,
                    colliderCenter = mesh.bounds.center,
                    colliderSize = Vector3.Max(mesh.bounds.size, Vector3.one * 0.02f),
                    volume = Mathf.Max(piece.Volume, 1e-4f),
                });
            }

            var bounds = intact.Bounds;
            if (bounds.min.y < -1e-3f || bounds.max.y > footprint.y + 1e-3f ||
                Mathf.Abs(bounds.center.x) + bounds.extents.x > footprint.x * 0.5f + 1e-3f ||
                Mathf.Abs(bounds.center.z) + bounds.extents.z > footprint.z * 0.5f + 1e-3f)
                Debug.LogWarning($"BlastLab: {spec.Id} model {bounds.size} sticks out of its footprint {footprint}.");

            var modelMesh = SaveMesh(intact.ToMesh(spec.Id, false, out _), $"{ModelDir}/{spec.Id}.asset");
            var model = SaveModelPrefab(spec, modelMesh, materials);

            var config = AssetDatabase.LoadAssetAtPath<SandboxObjectConfig>($"{ObjectAuthoring.CatalogDir}/{spec.Id}.asset");
            if (config == null)
            {
                if (ObjectAuthoring.IdExists(spec.Id))
                    throw new InvalidOperationException($"{spec.Id}: a prefab or catalog entry exists without its config; remove it and rerun.");
                config = ObjectAuthoring.Create(new ObjectRequest
                {
                    Model = model,
                    Id = spec.Id,
                    DisplayName = spec.DisplayName,
                    Category = spec.Category,
                    Durability = spec.Durability,
                    SizeInCells = spec.Cells,
                    MaterialKind = spec.Kind,
                    FractureStyle = FractureStyle.Prebuilt,
                    Group = spec.Group,
                    KeepProportions = true,
                });
            }

            var prefab = WritePrefab(spec, footprint, modelMesh, materials);
            var set = WriteFractureSet(spec.Id, fragments, pieceMeshes);
            UpdateConfig(config, spec, prefab, set);
            ObjectAuthoring.EnsureInCatalog(config);

            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) CatalogIconRenderer.Render(config);
            else Debug.LogWarning($"BlastLab: no graphics device, icon of {spec.Id} not rebuilt. Run BlastLab ▸ Rebuild Catalog Icons.");

            return $"- {spec.Id}: {CatalogValidator.CountTriangles(prefab)} triangles, {fragments.Count} pieces, model {bounds.size}";
        }

        private static Mesh SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            // Same asset and file id, so prefabs that use it stay linked.
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        // A plain model prefab (mesh + materials) next to the mesh: the "model" New Object… would take.
        private static GameObject SaveModelPrefab(PropSpec spec, Mesh mesh, Material[] materials)
        {
            var go = new GameObject(spec.Id + "_Model");
            try
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = materials;
                return PrefabUtility.SaveAsPrefabAsset(go, $"{ModelDir}/{spec.Id}_Model.prefab");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // Root: one BoxCollider = footprint (pivot at the bottom centre). Child "Visual": the merged model, no collider.
        private static GameObject WritePrefab(PropSpec spec, Vector3 footprint, Mesh mesh, Material[] materials)
        {
            var path = $"{ObjectAuthoring.PrefabDir}/{spec.Id}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                // Keep an existing "Visual" child (stable file ids, small diffs on rerun); anything else goes.
                GameObject visual = null;
                for (var i = root.transform.childCount - 1; i >= 0; i--)
                {
                    var child = root.transform.GetChild(i).gameObject;
                    if (visual == null && child.name == "Visual" && child.transform.childCount == 0 &&
                        child.GetComponent<MeshFilter>() != null && child.GetComponent<MeshRenderer>() != null &&
                        child.GetComponents<Component>().Length == 3)
                        visual = child;
                    else Object.DestroyImmediate(child);
                }
                foreach (var collider in root.GetComponents<Collider>())
                    if (!(collider is BoxCollider)) Object.DestroyImmediate(collider);
                var boxes = root.GetComponents<BoxCollider>();
                for (var i = 1; i < boxes.Length; i++) Object.DestroyImmediate(boxes[i]);
                var box = boxes.Length > 0 ? boxes[0] : root.AddComponent<BoxCollider>();
                box.size = footprint;
                box.center = new Vector3(0f, footprint.y * 0.5f, 0f);

                if (visual == null)
                {
                    visual = new GameObject("Visual");
                    visual.transform.SetParent(root.transform, false);
                    visual.AddComponent<MeshFilter>();
                    visual.AddComponent<MeshRenderer>();
                }
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;
                visual.GetComponent<MeshFilter>().sharedMesh = mesh;
                visual.GetComponent<MeshRenderer>().sharedMaterials = materials;

                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static FractureSet WriteFractureSet(string id, List<FractureSet.Fragment> fragments, List<Mesh> meshes)
        {
            EnsureFolder("Assets/_BlastLab/ScriptableObjects", "Fracture");
            var path = $"{FractureDir}/{id}_Fracture.asset";
            var set = AssetDatabase.LoadAssetAtPath<FractureSet>(path);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<FractureSet>();
                AssetDatabase.CreateAsset(set, path);
            }
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(path))
                if (sub is Mesh) Object.DestroyImmediate(sub, true);
            foreach (var mesh in meshes) AssetDatabase.AddObjectToAsset(mesh, set);
            set.SetFragments(fragments.ToArray());
            EditorUtility.SetDirty(set);
            return set;
        }

        // Id and catalog position never change; the rest follows the spec.
        private static void UpdateConfig(SandboxObjectConfig config, PropSpec spec, GameObject prefab, FractureSet set)
        {
            var so = new SerializedObject(config);
            so.FindProperty("displayName").stringValue = spec.DisplayName;
            so.FindProperty("category").intValue = (int)spec.Category;
            so.FindProperty("durability").intValue = (int)spec.Durability;
            so.FindProperty("sizeInCells").vector3IntValue = spec.Cells;
            so.FindProperty("prefab").objectReferenceValue = prefab;
            so.FindProperty("materialKind").intValue = (int)spec.Kind;
            so.FindProperty("fractureStyle").intValue = (int)FractureStyle.Prebuilt;
            so.FindProperty("group").intValue = (int)spec.Group;
            so.FindProperty("fracture").objectReferenceValue = set;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);
        }

        // ---------- Wooden shed (8 x 6 x 8 cells = 4 x 3 x 4 m) ----------

        // Board walls on corner posts with rails inside, a plank door with a Z brace on the front (-Z), gable ends on
        // ±X and a metal roof with standing seams. 18 pieces: front 4 (left, door, header, right), back 3, sides 3 + 3,
        // roof 4 (two halves per slope), ridge cap 1.
        private const float ShedWall = 1.875f;      // outer half-size of the walls
        private const float ShedWallHeight = 2.0f;
        private const float ShedBoard = 0.025f;     // board thickness
        private const float ShedPitch = 0.2f;       // board spacing; boards are 1 cm narrower (dark gaps)
        private const float ShedRoofRise = 0.8f;    // ridge above the wall top
        private const float ShedRoofReach = 1.97f;  // eaves and gable overhang (half-size)
        private const float ShedRoofSheet = 0.035f;

        private static List<Piece> BuildShed()
        {
            var random = new System.Random(20261212);
            var pieces = new List<Piece>();
            var boardWidth = ShedPitch - 0.01f;
            var inner = ShedWall - ShedBoard;
            var railInset = inner - 0.02f;
            float BoardX(int i) => -1.8f + ShedPitch * (i + 0.5f);

            // Front wall (z = -ShedWall): boards 0..6 | door over boards 7..10 | 11..17.
            var frontZ = -ShedWall + ShedBoard * 0.5f;
            const float doorTop = 1.85f;
            Piece FrontPanel(string name, int from, int to, float trimX)
            {
                var piece = new Piece(name);
                for (var i = from; i <= to; i++) WallBoard(piece, BoardX(i), frontZ, boardWidth, random);
                var x0 = BoardX(from) - ShedPitch * 0.5f;
                var x1 = BoardX(to) + ShedPitch * 0.5f;
                Rails(piece, new Vector3((x0 + x1) * 0.5f, 0f, -railInset), new Vector3(x1 - x0, 0f, 0f), random);
                piece.Plank(new Vector3(trimX, doorTop * 0.5f + 0.02f, -ShedWall - 0.0125f), Quaternion.identity, new Vector3(0.08f, doorTop + 0.04f, 0.025f), Main, Uv(random));
                return piece;
            }
            pieces.Add(FrontPanel("front_left", 0, 6, -0.44f));
            pieces.Add(FrontPanel("front_right", 11, 17, 0.44f));

            var header = new Piece("front_header");
            for (var i = 7; i <= 10; i++)
                header.Plank(new Vector3(BoardX(i), (doorTop + ShedWallHeight) * 0.5f, frontZ), Quaternion.identity,
                    new Vector3(boardWidth, ShedWallHeight - doorTop, ShedBoard), Main, Uv(random));
            header.Plank(new Vector3(0f, doorTop + 0.04f, -ShedWall - 0.0125f), Quaternion.identity, new Vector3(0.96f, 0.08f, 0.025f), Main, Uv(random));
            header.Plank(new Vector3(0f, ShedWallHeight - 0.05f, -railInset), Quaternion.identity, new Vector3(0.8f, 0.09f, 0.04f), Main, Uv(random));
            pieces.Add(header);

            var door = new Piece("door");
            var doorZ = -ShedWall + ShedBoard * 0.5f;
            for (var i = 0; i < 4; i++)
                door.Plank(new Vector3(-0.3f + i * 0.2f, doorTop * 0.5f + 0.01f, doorZ), Quaternion.identity, new Vector3(0.195f, doorTop - 0.03f, ShedBoard), Main, Uv(random));
            var ledgeZ = -ShedWall - 0.0125f;
            door.Plank(new Vector3(0f, 0.3f, ledgeZ), Quaternion.identity, new Vector3(0.74f, 0.11f, 0.025f), Main, Uv(random));
            door.Plank(new Vector3(0f, 1.55f, ledgeZ), Quaternion.identity, new Vector3(0.74f, 0.11f, 0.025f), Main, Uv(random));
            var braceFrom = new Vector3(-0.3f, 0.36f, ledgeZ);
            var braceTo = new Vector3(0.3f, 1.49f, ledgeZ);
            var brace = braceTo - braceFrom;
            door.Plank((braceFrom + braceTo) * 0.5f, Quaternion.FromToRotation(Vector3.up, brace.normalized), new Vector3(0.1f, brace.magnitude, 0.025f), Main, Uv(random));
            foreach (var y in new[] { 0.3f, 1.55f })
                door.Plank(new Vector3(-0.26f, y, ledgeZ - 0.018f), Quaternion.identity, new Vector3(0.3f, 0.035f, 0.008f), Trim, default); // hinge straps
            door.Plank(new Vector3(0.3f, 0.95f, ledgeZ - 0.02f), Quaternion.identity, new Vector3(0.03f, 0.14f, 0.02f), Trim, default); // handle
            pieces.Add(door);

            // Back wall (z = +ShedWall): three panels of six boards.
            var backZ = ShedWall - ShedBoard * 0.5f;
            for (var p = 0; p < 3; p++)
            {
                var piece = new Piece($"back_{p}");
                for (var i = p * 6; i < p * 6 + 6; i++) WallBoard(piece, BoardX(i), backZ, boardWidth, random);
                var x0 = BoardX(p * 6) - ShedPitch * 0.5f;
                Rails(piece, new Vector3(x0 + 0.6f, 0f, railInset), new Vector3(1.2f, 0f, 0f), random);
                pieces.Add(piece);
            }

            // Gable ends (x = ±ShedWall): boards run up to the roof line; the end panels carry the corner posts.
            var underside = ShedWallHeight + 0.02f;
            float Top(float z) => underside + ShedRoofRise * (1f - Mathf.Abs(z) / ShedWall) - 0.005f;
            foreach (var side in new[] { -1f, 1f })
            for (var p = 0; p < 3; p++)
            {
                var piece = new Piece($"{(side < 0 ? "left" : "right")}_{p}");
                var x = side * (ShedWall - ShedBoard * 0.5f);
                var pose = Quaternion.Euler(0f, -90f, 0f); // profile X -> world Z, extrusion -> world X
                for (var j = p * 6; j < p * 6 + 6; j++)
                {
                    var z0 = -1.8f + ShedPitch * j;
                    var z1 = z0 + boardWidth;
                    var bottom = Mathf.Abs(Jitter(random, 0.01f));
                    piece.Prism(new Vector3(x, 0f, 0f), pose, new[]
                    {
                        new Vector2(z0, bottom), new Vector2(z1, bottom), new Vector2(z1, Top(z1)), new Vector2(z0, Top(z0)),
                    }, ShedBoard, Main, Uv(random));
                }
                var z0Panel = -1.8f + ShedPitch * p * 6;
                Rails(piece, new Vector3(side * railInset, 0f, z0Panel + 0.6f), new Vector3(0f, 0f, 1.2f), random);
                if (p != 1)
                {
                    var corner = p == 0 ? -1f : 1f;
                    var postCenter = ShedWall - 0.05f;
                    piece.BevelledBox(new Vector3(side * postCenter, ShedWallHeight * 0.5f, corner * postCenter), Quaternion.identity,
                        new Vector3(0.1f, ShedWallHeight, 0.1f), 0.012f, Main, Uv(random));
                }
                pieces.Add(piece);
            }

            // Roof: two slopes from the ridge (along X) down to the eaves, each split at x = 0.
            var theta = Mathf.Atan2(ShedRoofRise, ShedWall);
            var slopeLength = ShedRoofReach / Mathf.Cos(theta);
            var ridgeY = underside + ShedRoofRise;
            foreach (var zSide in new[] { -1f, 1f })
            foreach (var xSide in new[] { -1f, 1f })
            {
                var down = new Vector3(0f, -Mathf.Sin(theta), zSide * Mathf.Cos(theta));
                var normal = new Vector3(0f, Mathf.Cos(theta), zSide * Mathf.Sin(theta));
                var rotation = Quaternion.LookRotation(down, normal);
                var piece = new Piece($"roof_{(zSide < 0 ? "front" : "back")}_{(xSide < 0 ? "left" : "right")}", rotation);
                var halfLength = ShedRoofReach - 0.003f;
                var start = new Vector3(xSide * ShedRoofReach * 0.5f, ridgeY, 0f);
                var sheetCenter = start + down * (slopeLength * 0.5f) + normal * (ShedRoofSheet * 0.5f);
                piece.Plank(sheetCenter, rotation, new Vector3(halfLength, ShedRoofSheet, slopeLength), Trim, default);
                for (var r = 0; r < 5; r++)
                {
                    var x = xSide * (0.2f + r * 0.4f);
                    var seam = new Vector3(x, sheetCenter.y, sheetCenter.z) + normal * (ShedRoofSheet * 0.5f + 0.0125f);
                    piece.Plank(seam, rotation, new Vector3(0.03f, 0.025f, slopeLength - 0.02f), Trim, default);
                }
                var barge = new Vector3(xSide * (ShedRoofReach - 0.0125f), sheetCenter.y, sheetCenter.z) - normal * 0.045f;
                piece.Plank(barge, rotation, new Vector3(0.025f, 0.12f, slopeLength), Main, Uv(random));
                var eave = start + down * (slopeLength - 0.0125f) - normal * 0.045f;
                piece.Plank(eave, rotation, new Vector3(halfLength - 0.03f, 0.12f, 0.025f), Main, Uv(random));
                pieces.Add(piece);
            }

            var ridge = new Piece("ridge_cap");
            var ridgeTop = ridgeY + ShedRoofSheet / Mathf.Cos(theta);
            ridge.Prism(new Vector3(0f, ridgeTop + 0.03f, 0f), Quaternion.Euler(0f, -90f, 0f), new[]
            {
                new Vector2(-0.14f, -0.03f), new Vector2(0.14f, -0.03f), new Vector2(0.14f, -0.005f), new Vector2(0f, 0.045f), new Vector2(-0.14f, -0.005f),
            }, ShedRoofReach * 2f - 0.02f, Trim, default);
            pieces.Add(ridge);
            return pieces;
        }

        // A vertical wall board standing on the ground; tops differ by up to 1.5 cm.
        private static void WallBoard(Piece piece, float x, float z, float width, System.Random random)
        {
            var height = ShedWallHeight - Mathf.Abs(Jitter(random, 0.015f));
            piece.Plank(new Vector3(x, height * 0.5f, z), Quaternion.identity, new Vector3(width, height, ShedBoard), Main, Uv(random));
        }

        // Three horizontal rails behind a wall panel (bottom, middle, top plate).
        private static void Rails(Piece piece, Vector3 center, Vector3 span, System.Random random)
        {
            var alongX = Mathf.Abs(span.x) > Mathf.Abs(span.z);
            var length = alongX ? span.x : span.z;
            var size = alongX ? new Vector3(length, 0.09f, 0.04f) : new Vector3(0.04f, 0.09f, length);
            foreach (var y in new[] { 0.25f, 1.05f, ShedWallHeight - 0.05f })
                piece.Plank(new Vector3(center.x, y, center.z), Quaternion.identity, size, Main, Uv(random));
        }

        // ---------- Wooden fence (6 x 3 x 1 cells = 3 x 1.5 x 0.5 m) ----------

        // Picket fence section: two posts with caps, two rails, 16 pointed pickets. 20 pieces.
        private static List<Piece> BuildFence()
        {
            var random = new System.Random(20261213);
            var pieces = new List<Piece>();
            const float postX = 1.4f;
            const float post = 0.09f;
            const float postHeight = 1.42f;
            const float zShift = -0.045f; // centres the fence (pickets in front, rails and posts behind) on the footprint

            const float railZ = 0.0275f + zShift;
            foreach (var y in new[] { 0.32f, 1.02f })
            {
                var rail = new Piece($"rail_{(y < 0.5f ? "low" : "high")}");
                rail.BevelledBox(new Vector3(0f, y, railZ), Quaternion.identity, new Vector3(2f * (postX - post * 0.5f), 0.09f, 0.035f), 0.006f, Main, Uv(random));
                pieces.Add(rail);
            }

            foreach (var side in new[] { -1f, 1f })
            {
                var piece = new Piece(side < 0 ? "post_left" : "post_right");
                var z = 0.055f + zShift;
                piece.BevelledBox(new Vector3(side * postX, postHeight * 0.5f, z), Quaternion.identity, new Vector3(post, postHeight, post), 0.01f, Main, Uv(random));
                piece.Plank(new Vector3(side * postX, postHeight + 0.012f, z), Quaternion.identity, new Vector3(0.13f, 0.024f, 0.13f), Main, Uv(random));
                pieces.Add(piece);
            }

            const int pickets = 16;
            const float span = 2f * (postX - post * 0.5f) - 0.04f;
            const float pitch = span / pickets;
            const float width = 0.11f;
            for (var i = 0; i < pickets; i++)
            {
                var piece = new Piece($"picket_{i:00}");
                var x = -span * 0.5f + pitch * (i + 0.5f);
                var bottom = 0.07f + Jitter(random, 0.01f);
                var height = 1.2f + Jitter(random, 0.012f);
                piece.Prism(new Vector3(x, 0f, zShift), Quaternion.identity, new[]
                {
                    new Vector2(-width * 0.5f, bottom), new Vector2(width * 0.5f, bottom), new Vector2(width * 0.5f, height - 0.07f),
                    new Vector2(0f, height), new Vector2(-width * 0.5f, height - 0.07f),
                }, 0.02f, Main, Uv(random));
                pieces.Add(piece);
            }
            return pieces;
        }

        // ---------- Mailbox (1 x 3 x 1 cells = 0.5 x 1.5 x 0.5 m) ----------

        // A painted metal box with a rounded top and a side flag on a wooden post. Two pieces: post, box.
        private static List<Piece> BuildMailbox()
        {
            var random = new System.Random(20261214);
            var postPiece = new Piece("post");
            postPiece.BevelledBox(new Vector3(0f, 0.53f, 0f), Quaternion.identity, new Vector3(0.09f, 1.06f, 0.09f), 0.012f, Main, Uv(random));
            postPiece.Plank(new Vector3(0f, 1.075f, 0f), Quaternion.identity, new Vector3(0.16f, 0.03f, 0.4f), Main, Uv(random));

            var box = new Piece("box");
            const float bottom = 1.09f;
            const float halfWidth = 0.105f;
            const float wall = 0.13f;
            var profile = new List<Vector2> { new Vector2(-halfWidth, 0f), new Vector2(halfWidth, 0f) };
            const int arc = 8;
            for (var i = 0; i <= arc; i++)
            {
                var a = i / (float)arc * Mathf.PI;
                profile.Add(new Vector2(Mathf.Cos(a) * halfWidth, wall + Mathf.Sin(a) * halfWidth));
            }
            box.Prism(new Vector3(0f, bottom, 0.01f), Quaternion.identity, profile, 0.44f, Trim, default);

            // Door: the same outline, a little larger, on the front (-Z).
            var door = new List<Vector2>();
            foreach (var p in profile) door.Add(new Vector2(p.x * 1.06f, p.y * 1.03f - 0.004f));
            box.Prism(new Vector3(0f, bottom, -0.217f), Quaternion.identity, door, 0.012f, Trim, default);
            box.Plank(new Vector3(0f, bottom + 0.2f, -0.228f), Quaternion.identity, new Vector3(0.05f, 0.015f, 0.012f), Trim, default); // latch

            // Flag on the right side.
            box.Plank(new Vector3(halfWidth + 0.008f, bottom + 0.1f, 0.06f), Quaternion.identity, new Vector3(0.008f, 0.02f, 0.16f), Trim, default);
            box.Plank(new Vector3(halfWidth + 0.008f, bottom + 0.15f, -0.01f), Quaternion.identity, new Vector3(0.008f, 0.09f, 0.06f), Trim, default);
            return new List<Piece> { postPiece, box };
        }

        // ---------- Helpers ----------

        private static float Jitter(System.Random random, float amount) => ((float)random.NextDouble() * 2f - 1f) * amount;

        // Random texture offset so neighbouring boards do not show the same grain.
        private static Vector2 Uv(System.Random random) => new Vector2((float)random.NextDouble() * 4f, (float)random.NextDouble() * 4f);

        private static Material LoadMaterial(string name)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>($"{ItemMaterials}/{name}.mat");
            if (material == null) throw new InvalidOperationException($"YardPropsBuilder: material {ItemMaterials}/{name}.mat is missing.");
            return material;
        }

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{child}")) AssetDatabase.CreateFolder(parent, child);
        }

        /// <summary>
        /// One break piece while it is being built: parts are added in prefab space (pivot at the bottom centre) and stored
        /// in the piece's own frame (<see cref="Rotation"/>); <see cref="Finish"/> centres the mesh and returns its pose.
        /// </summary>
        private sealed class Piece
        {
            public readonly string Name;
            public readonly Quaternion Rotation;
            public readonly LowPolyMesh Mesh = new LowPolyMesh(2);
            public float Volume;
            private readonly Quaternion inverse;

            public Piece(string name) : this(name, Quaternion.identity) { }

            public Piece(string name, Quaternion rotation)
            {
                Name = name;
                Rotation = rotation;
                inverse = Quaternion.Inverse(rotation);
            }

            public void Plank(Vector3 position, Quaternion rotation, Vector3 size, int submesh, Vector2 uv)
            {
                Mesh.AddBox(Local(position, rotation), size, submesh, uv);
                Volume += size.x * size.y * size.z;
            }

            public void BevelledBox(Vector3 position, Quaternion rotation, Vector3 size, float bevel, int submesh, Vector2 uv)
            {
                Mesh.AddBevelledBox(Local(position, rotation), size, bevel, submesh, uv);
                Volume += size.x * size.y * size.z;
            }

            public void Prism(Vector3 position, Quaternion rotation, IList<Vector2> profile, float depth, int submesh, Vector2 uv)
            {
                Mesh.AddPrism(Local(position, rotation), profile, depth, submesh, uv);
                Volume += Mathf.Abs(Area(profile)) * depth;
            }

            public void Finish(out Vector3 position, out Quaternion rotation)
            {
                var center = Mesh.Bounds.center;
                Mesh.Translate(-center);
                position = Rotation * center;
                rotation = Rotation;
            }

            private Matrix4x4 Local(Vector3 position, Quaternion rotation) =>
                Matrix4x4.TRS(inverse * position, inverse * rotation, Vector3.one);

            private static float Area(IList<Vector2> profile)
            {
                var area = 0f;
                for (var i = 0; i < profile.Count; i++)
                {
                    var a = profile[i];
                    var b = profile[(i + 1) % profile.Count];
                    area += a.x * b.y - b.x * a.y;
                }
                return area * 0.5f;
            }
        }
    }
}
