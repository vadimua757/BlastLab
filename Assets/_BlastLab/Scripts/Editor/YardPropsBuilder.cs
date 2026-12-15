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
    /// It also builds the multi-part objects that are damaged gradually (TASK 014b: sedan, bicycle): a body with dent
    /// stage meshes and break pieces, plus parts on their own child objects (wheels, doors, glass…) with their pool
    /// pieces, all described by an <see cref="AssemblyConfig"/>. TASK 016a: the sedan's geometry and dent stages come
    /// from a Blender export (<see cref="YardSourceModel"/>); everything else about it stays in this file.
    /// TASK 015.2: the shed's set holds single boards and whole wall panels, with four side variants (near wall in boards,
    /// far walls as panels); see <see cref="DescribeShed"/>.
    /// Rerunning updates everything in place (asset GUIDs, ids and catalog order stay). Tune the constants and rerun;
    /// catalog icons are re-rendered automatically when a graphics device is available.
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
            public Func<PropModel> Build;
        }

        /// <summary>
        /// What a yard prop builder makes: the pieces merged into the intact model, the break pieces (often the same list)
        /// and optional side variants over the break pieces (TASK 015.2: the shed).
        /// </summary>
        private sealed class PropModel
        {
            public List<Piece> Intact;
            public List<Piece> Fragments;
            public FractureSet.Variant[] Variants = Array.Empty<FractureSet.Variant>();

            public static PropModel Simple(List<Piece> pieces) => new PropModel { Intact = pieces, Fragments = pieces };
        }

        private static readonly PropSpec[] Specs =
        {
            new PropSpec
            {
                Id = "block_shed_wood", DisplayName = "Wooden Shed", Category = ObjectCategory.Block, Durability = DurabilityTier.Light,
                Cells = new Vector3Int(8, 6, 8), Kind = MaterialKind.Wood, Group = CatalogGroup.Yard,
                MainMaterial = "Wood_Crate", TrimMaterial = "Iron_Dark", Build = () => BuildShed(out _),
            },
            new PropSpec
            {
                Id = "prop_fence_wood", DisplayName = "Wooden Fence", Category = ObjectCategory.Prop, Durability = DurabilityTier.Fragile,
                Cells = new Vector3Int(6, 3, 1), Kind = MaterialKind.Wood, Group = CatalogGroup.Auto,
                MainMaterial = "Wood_Pine", TrimMaterial = "Iron_Dark", Build = () => PropModel.Simple(BuildFence()),
            },
            new PropSpec
            {
                Id = "prop_mailbox", DisplayName = "Mailbox", Category = ObjectCategory.Prop, Durability = DurabilityTier.Fragile,
                Cells = new Vector3Int(1, 3, 1), Kind = MaterialKind.Metal, Group = CatalogGroup.Auto,
                MainMaterial = "Wood_Barrel", TrimMaterial = "SafePaint", Build = () => PropModel.Simple(BuildMailbox()),
            },
        };

        /// <summary>Ids of the objects this tool owns.</summary>
        public static IEnumerable<string> Ids
        {
            get
            {
                foreach (var spec in Specs) yield return spec.Id;
                foreach (var spec in AssemblySpecs) yield return spec.Id;
            }
        }

        [MenuItem("BlastLab/Build Yard Props")]
        public static void BuildAll()
        {
            EnsureFolder("Assets/_BlastLab/Art/Models", "Yard");
            var report = new List<string>();
            foreach (var spec in Specs) report.Add(Build(spec));
            EnsureOwnMaterials();
            foreach (var spec in AssemblySpecs) report.Add(BuildAssembly(spec));
            AssetDatabase.SaveAssets();
            Debug.Log("BlastLab: yard props built.\n" + string.Join("\n", report));
        }

        // ---------- Pipeline ----------

        private static string Build(PropSpec spec)
        {
            var materials = new[] { LoadMaterial(spec.MainMaterial), LoadMaterial(spec.TrimMaterial) };
            var built = spec.Build();
            var footprint = (Vector3)spec.Cells * ObjectAuthoring.CellSize;

            // Pieces: centred meshes with their pose; the intact model is the intact pieces merged (for most props the
            // same pieces as the break pieces).
            var intact = new LowPolyMesh(2);
            foreach (var piece in built.Intact)
            {
                piece.Finish(out var position, out var rotation);
                intact.Append(piece.Mesh, Matrix4x4.TRS(position, rotation, Vector3.one));
            }

            var fragments = new List<FractureSet.Fragment>();
            var pieceMeshes = new List<Mesh>();
            foreach (var piece in built.Fragments)
            {
                piece.Finish(out var position, out var rotation);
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
                    colliderCenter = piece.Collider?.center ?? mesh.bounds.center,
                    colliderSize = Vector3.Max(piece.Collider?.size ?? mesh.bounds.size, Vector3.one * 0.02f),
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
            var set = WriteFractureSet(spec.Id, fragments, pieceMeshes, built.Variants);
            UpdateConfig(config, spec.DisplayName, spec.Category, spec.Durability, spec.Cells, spec.Kind, spec.Group, prefab, set, null);
            ObjectAuthoring.EnsureInCatalog(config);

            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) CatalogIconRenderer.Render(config);
            else Debug.LogWarning($"BlastLab: no graphics device, icon of {spec.Id} not rebuilt. Run BlastLab ▸ Rebuild Catalog Icons.");

            var variants = "";
            if (built.Variants.Length > 0)
            {
                var counts = new List<string>();
                foreach (var variant in built.Variants) counts.Add($"{variant.name} {variant.fragments.Length}");
                variants = $" in {built.Variants.Length} side variants ({string.Join(", ", counts)})";
            }
            return $"- {spec.Id}: {CatalogValidator.CountTriangles(prefab)} triangles, {fragments.Count} pieces{variants}, model {bounds.size}";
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
        private static GameObject SaveModelPrefab(PropSpec spec, Mesh mesh, Material[] materials) =>
            SaveModelPrefab(spec.Id, mesh, materials, $"{ModelDir}/{spec.Id}_Model.prefab");

        private static GameObject SaveModelPrefab(string id, Mesh mesh, Material[] materials, string path)
        {
            var go = new GameObject(id + "_Model");
            try
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = materials;
                return PrefabUtility.SaveAsPrefabAsset(go, path);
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

        private static FractureSet WriteFractureSet(string id, List<FractureSet.Fragment> fragments, List<Mesh> meshes,
            FractureSet.Variant[] variants)
        {
            EnsureFolder("Assets/_BlastLab/ScriptableObjects", "Fracture");
            var path = $"{FractureDir}/{id}_Fracture.asset";
            var set = AssetDatabase.LoadAssetAtPath<FractureSet>(path);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<FractureSet>();
                AssetDatabase.CreateAsset(set, path);
            }
            var stored = SyncSubMeshes(set, meshes); // same file ids on rerun
            var result = fragments.ToArray();
            for (var i = 0; i < result.Length; i++) result[i].mesh = stored[i];
            set.SetFragments(result);
            set.SetVariants(variants);
            EditorUtility.SetDirty(set);
            return set;
        }

        // Id and catalog position never change; the rest follows the spec. Assembly: multi-part objects only (else null).
        private static void UpdateConfig(SandboxObjectConfig config, string displayName, ObjectCategory category, DurabilityTier durability,
            Vector3Int cells, MaterialKind kind, CatalogGroup group, GameObject prefab, FractureSet set, AssemblyConfig assembly)
        {
            var so = new SerializedObject(config);
            so.FindProperty("displayName").stringValue = displayName;
            so.FindProperty("category").intValue = (int)category;
            so.FindProperty("durability").intValue = (int)durability;
            so.FindProperty("sizeInCells").vector3IntValue = cells;
            so.FindProperty("prefab").objectReferenceValue = prefab;
            so.FindProperty("materialKind").intValue = (int)kind;
            so.FindProperty("fractureStyle").intValue = (int)FractureStyle.Prebuilt;
            so.FindProperty("group").intValue = (int)group;
            so.FindProperty("fracture").objectReferenceValue = set;
            so.FindProperty("assembly").objectReferenceValue = assembly;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);
        }

        // ---------- Wooden shed (8 x 6 x 8 cells = 4 x 3 x 4 m) ----------

        // Board walls on corner posts with rails inside, a plank door with a Z brace on the front (-Z), gable ends on
        // ±X and a metal roof with standing seams. The intact model is the 18 panels of TASK 014a, unchanged: front 4
        // (left, door, header, right), back 3, sides 3 + 3, roof 4 (two halves per slope), ridge cap 1.
        //
        // Break pieces (TASK 015.2, owner decision 6) depend on the side that was hit. The set holds every piece once:
        //  - per wall, its boards one by one ("near" pieces): the rails, posts, trims and header of that wall go with one
        //    board group (front: the short header boards; back and gables: the three middle boards), and
        //  - per wall, the whole wall as one panel ("far" piece);
        //  - the door, the front roof slope (with the ridge cap) and the back roof slope.
        // Four variants (facing -Z front, +Z back, -X left, +X right) take the near pieces of the facing wall and the
        // panels of the other three, plus door and roof: every part exactly once, 21–22 pieces.
        private const float ShedWall = 1.875f;      // outer half-size of the walls
        private const float ShedWallHeight = 2.0f;
        private const float ShedBoard = 0.025f;     // board thickness
        private const float ShedPitch = 0.2f;       // board spacing; boards are 1 cm narrower (dark gaps)
        private const float ShedRoofRise = 0.8f;    // ridge above the wall top
        private const float ShedRoofReach = 1.97f;  // eaves and gable overhang (half-size)
        private const float ShedRoofSheet = 0.035f;

        private const string WallFront = "front";
        private const string WallBack = "back";
        private const string WallLeft = "left";
        private const string WallRight = "right";
        private const string ShedDoor = "door";
        private const string RoofFront = "roof_front";
        private const string RoofBack = "roof_back";

        // Board indices (0..17 along the wall) that carry the rails and posts of the back and gable walls when they are near.
        private static readonly int[] ShedCarrierBoards = { 8, 9, 10 };

        // Variants in order: index 0 is also what a hit from straight above (no side) gets.
        private static readonly (string Wall, Vector3 Facing)[] ShedSides =
        {
            (WallFront, new Vector3(0f, 0f, -1f)),
            (WallBack, new Vector3(0f, 0f, 1f)),
            (WallLeft, new Vector3(-1f, 0f, 0f)),
            (WallRight, new Vector3(1f, 0f, 0f)),
        };

        /// <summary>
        /// The shed's break layout (fragments, the parts and boards in each, variants) as BlastLab ▸ Build Yard Props would
        /// write it, without creating or changing any asset. Deterministic: two calls give the same layout. Throws when a
        /// variant does not cover every part exactly once or has more pieces than the break piece target.
        /// </summary>
        public static ShedLayout DescribeShed()
        {
            BuildShed(out var layout);
            return layout;
        }

        private static PropModel BuildShed(out ShedLayout layout)
        {
            var sketch = SketchShed();
            var parts = sketch.Parts;

            // Fragments, each a list of parts in the order they were made.
            var defs = new List<(string Name, string Wall, List<ShedPart> Parts)>();
            List<ShedPart> Of(Func<ShedPart, bool> match)
            {
                var list = new List<ShedPart>();
                foreach (var part in parts) if (match(part)) list.Add(part);
                return list;
            }

            var door = defs.Count;
            defs.Add((ShedDoor, ShedDoor, Of(p => p.Wall == ShedDoor)));
            var roofFront = defs.Count;
            defs.Add((RoofFront, RoofFront, Of(p => p.Wall == RoofFront)));
            var roofBack = defs.Count;
            defs.Add((RoofBack, RoofBack, Of(p => p.Wall == RoofBack)));

            var panels = new Dictionary<string, int>();
            var near = new Dictionary<string, List<int>>();
            foreach (var (wall, _) in ShedSides)
            {
                panels[wall] = defs.Count;
                defs.Add(($"{wall}_panel", wall, Of(p => p.Wall == wall)));

                var nearPieces = new List<int>();
                near[wall] = nearPieces;
                var carriesWithBoards = wall != WallFront; // the front's frame rides on its header boards
                nearPieces.Add(defs.Count);
                defs.Add(($"{wall}_frame", wall, Of(p => p.Wall == wall &&
                    (!p.IsBoard || carriesWithBoards && Array.IndexOf(ShedCarrierBoards, p.BoardIndex) >= 0))));
                foreach (var board in Of(p => p.Wall == wall && p.IsBoard))
                {
                    if (carriesWithBoards && Array.IndexOf(ShedCarrierBoards, board.BoardIndex) >= 0) continue;
                    nearPieces.Add(defs.Count);
                    defs.Add((board.Name, wall, new List<ShedPart> { board }));
                }
            }

            var variants = new FractureSet.Variant[ShedSides.Length];
            for (var v = 0; v < ShedSides.Length; v++)
            {
                var (wall, facing) = ShedSides[v];
                var indices = new List<int>(near[wall]);
                foreach (var (other, _) in ShedSides)
                    if (other != wall) indices.Add(panels[other]);
                indices.Add(door);
                indices.Add(roofFront);
                indices.Add(roofBack);
                variants[v] = new FractureSet.Variant { name = wall, facing = facing, fragments = indices.ToArray() };
            }

            // Pieces: the parts replayed into one piece each (roof slopes keep the slope's frame).
            var fragmentPieces = new List<Piece>(defs.Count);
            var described = new ShedLayout.Fragment[defs.Count];
            for (var f = 0; f < defs.Count; f++)
            {
                var def = defs[f];
                var piece = new Piece(def.Name, def.Parts[0].Frame);
                var names = new List<string>();
                var boards = new List<string>();
                foreach (var part in def.Parts)
                {
                    foreach (var op in part.Ops) op(piece);
                    names.Add(part.Name);
                    if (part.IsBoard) boards.Add(part.Name);
                }
                var centre = piece.Mesh.Bounds.center; // piece frame, before Finish moves the mesh onto its centre
                piece.Finish(out var position, out var frame);
                var collider = ShedCollider(def.Name, def.Wall, def.Parts);
                if (collider.HasValue)
                {
                    var box = collider.Value;
                    box.center -= centre;
                    piece.Collider = box;
                }
                var colliderBox = piece.Collider ?? new Bounds(Vector3.zero, piece.Mesh.Bounds.size);
                fragmentPieces.Add(piece);
                described[f] = new ShedLayout.Fragment(def.Name, def.Wall, names.ToArray(), boards.ToArray(), piece.Volume,
                    piece.Mesh.Bounds.size, position, piece.Mesh.TriangleCount, frame, colliderBox.center, colliderBox.size);
            }

            var allParts = new string[parts.Count];
            var allBoards = new List<string>();
            for (var i = 0; i < parts.Count; i++)
            {
                allParts[i] = parts[i].Name;
                if (parts[i].IsBoard) allBoards.Add(parts[i].Name);
            }
            var intactTriangles = 0;
            foreach (var panel in sketch.Panels) intactTriangles += panel.Mesh.TriangleCount;

            var target = YardBudgets.BreakPieceTarget(YardBudgets.LoadDestructionSettings());
            var describedVariants = new ShedLayout.Variant[variants.Length];
            for (var v = 0; v < variants.Length; v++)
                describedVariants[v] = new ShedLayout.Variant(variants[v].name, variants[v].facing, (int[])variants[v].fragments.Clone());
            layout = new ShedLayout(allParts, allBoards.ToArray(), described, describedVariants, door, intactTriangles, target);
            CheckShedLayout(layout);

            return new PropModel { Intact = sketch.Panels, Fragments = fragmentPieces, Variants = variants };
        }

        // Box collider of a shed piece, in the piece's own (not yet centred) frame; null = the mesh bounds.
        // The debris pool has one box per piece, so a piece whose members surround other pieces must not get its full
        // bounds, or the near-wall boards spawn inside it and are pushed out (and later rest on invisible planes):
        //  - a near wall's frame: only its rails and posts, cut to the rails' length and to the inner face of the boards;
        //  - a whole gable panel: its boards and rails, without the corner posts (they overlap the front and back boards);
        //  - the door sits in the front wall's board layer, inside the whole front panel's outline: the door's box is its
        //    outer layer (ledges, brace, straps) and the front panel's box stops at the outer face of the boards.
        // Members outside the box (the frame's few boards, trims, header; the gable posts; the door boards; the front
        // trims and lintel) may dip up to ~2.5 cm into the ground.
        private static Bounds? ShedCollider(string name, string wall, List<ShedPart> parts)
        {
            var isFrame = name == $"{wall}_frame";
            var isGablePanel = name == $"{wall}_panel" && (wall == WallLeft || wall == WallRight);
            var isDoor = name == ShedDoor;
            var isFrontPanel = name == $"{WallFront}_panel";
            if (!isFrame && !isGablePanel && !isDoor && !isFrontPanel) return null;

            Bounds? Of(Func<ShedPart, bool> match)
            {
                var probe = new Piece("collider");
                var any = false;
                foreach (var part in parts)
                {
                    if (!match(part)) continue;
                    foreach (var op in part.Ops) op(probe);
                    any = true;
                }
                return any ? probe.Mesh.Bounds : (Bounds?)null;
            }

            bool IsRail(ShedPart p) => p.Name.Contains("_rails_");
            bool IsPost(ShedPart p) => p.Name.Contains("_post_");
            if (isGablePanel) return Of(p => !IsPost(p));
            if (isDoor || isFrontPanel)
            {
                var all = Of(p => true);
                if (!all.HasValue) return null;
                var lo = all.Value.min;
                var hi = all.Value.max;
                if (isDoor) hi.z = Mathf.Min(hi.z, -ShedWall); // outside the boards' outer face
                else lo.z = Mathf.Max(lo.z, -ShedWall);        // boards and rails, not the trims and lintel outside
                var cut = new Bounds();
                cut.SetMinMax(lo, hi);
                return cut;
            }

            var rails = Of(IsRail);
            var frame = Of(p => IsRail(p) || IsPost(p));
            if (!rails.HasValue || !frame.HasValue) return null;
            var min = frame.Value.min;
            var max = frame.Value.max;
            var gable = wall == WallLeft || wall == WallRight;
            var along = gable ? 2 : 0;  // the wall runs along Z (gables) or X (front, back)
            var normal = gable ? 0 : 2;
            min[along] = Mathf.Max(min[along], rails.Value.min[along]);
            max[along] = Mathf.Min(max[along], rails.Value.max[along]);
            var inner = ShedWall - ShedBoard; // inner face of the boards
            min[normal] = Mathf.Max(min[normal], -inner);
            max[normal] = Mathf.Min(max[normal], inner);
            var box = new Bounds();
            box.SetMinMax(min, max);
            return box;
        }

        // Every variant covers every part exactly once (so all variants have the same volume), stays within the piece
        // target (limit minus chip reserve), keeps the door whole and has its near wall as at least 14 single boards.
        private static void CheckShedLayout(ShedLayout layout)
        {
            var problems = new List<string>();
            foreach (var variant in layout.Variants)
            {
                if (variant.Fragments.Length > layout.PieceTarget)
                    problems.Add($"variant {variant.Name}: {variant.Fragments.Length} pieces, target {layout.PieceTarget}");
                if (Array.IndexOf(variant.Fragments, layout.DoorFragment) < 0)
                    problems.Add($"variant {variant.Name}: no door piece");

                var seen = new Dictionary<string, int>();
                var singles = 0;
                foreach (var index in variant.Fragments)
                {
                    var fragment = layout.Fragments[index];
                    if (fragment.Parts.Length == 1 && fragment.Boards.Length == 1 && fragment.Wall == variant.Name) singles++;
                    foreach (var part in fragment.Parts) seen[part] = seen.TryGetValue(part, out var n) ? n + 1 : 1;
                }
                foreach (var part in layout.Parts)
                {
                    seen.TryGetValue(part, out var n);
                    if (n != 1) problems.Add($"variant {variant.Name}: part {part} used {n} times");
                }
                if (seen.Count != layout.Parts.Length) problems.Add($"variant {variant.Name}: unknown parts");
                if (singles < 14) problems.Add($"variant {variant.Name}: only {singles} single boards on the near wall");
            }
            if (layout.Fragments[layout.DoorFragment].Parts.Length != 1) problems.Add("the door is not one part");
            if (problems.Count > 0)
                throw new InvalidOperationException($"YardPropsBuilder: shed layout is invalid:\n- {string.Join("\n- ", problems)}");
        }

        // The shed exactly as in TASK 014a (same primitives, same order, same random numbers), recorded twice: into the
        // 18 intact panels and as parts (one board, one rail set, one post…) tagged with their wall.
        private static ShedSketch SketchShed()
        {
            var random = new System.Random(20261212);
            var s = new ShedSketch();
            var boardWidth = ShedPitch - 0.01f;
            var inner = ShedWall - ShedBoard;
            var railInset = inner - 0.02f;
            float BoardX(int i) => -1.8f + ShedPitch * (i + 0.5f);

            // Front wall (z = -ShedWall): boards 0..6 | door over boards 7..10 | 11..17.
            var frontZ = -ShedWall + ShedBoard * 0.5f;
            const float doorTop = 1.85f;
            void FrontPanel(string name, string side, int from, int to, float trimX)
            {
                s.Panel(name);
                for (var i = from; i <= to; i++)
                {
                    s.Board(WallFront, i);
                    WallBoard(s, BoardX(i), frontZ, boardWidth, random);
                }
                var x0 = BoardX(from) - ShedPitch * 0.5f;
                var x1 = BoardX(to) + ShedPitch * 0.5f;
                s.Part($"{WallFront}_rails_{side}", WallFront);
                Rails(s, new Vector3((x0 + x1) * 0.5f, 0f, -railInset), new Vector3(x1 - x0, 0f, 0f), random);
                s.Part($"{WallFront}_trim_{side}", WallFront);
                s.Plank(new Vector3(trimX, doorTop * 0.5f + 0.02f, -ShedWall - 0.0125f), Quaternion.identity, new Vector3(0.08f, doorTop + 0.04f, 0.025f), Main, Uv(random));
            }
            FrontPanel("front_left", "left", 0, 6, -0.44f);
            FrontPanel("front_right", "right", 11, 17, 0.44f);

            // Header: four short boards over the door, the lintel outside and the top rail inside (one part).
            s.Panel("front_header");
            s.Part($"{WallFront}_header", WallFront);
            for (var i = 7; i <= 10; i++)
                s.Plank(new Vector3(BoardX(i), (doorTop + ShedWallHeight) * 0.5f, frontZ), Quaternion.identity,
                    new Vector3(boardWidth, ShedWallHeight - doorTop, ShedBoard), Main, Uv(random));
            s.Plank(new Vector3(0f, doorTop + 0.04f, -ShedWall - 0.0125f), Quaternion.identity, new Vector3(0.96f, 0.08f, 0.025f), Main, Uv(random));
            s.Plank(new Vector3(0f, ShedWallHeight - 0.05f, -railInset), Quaternion.identity, new Vector3(0.8f, 0.09f, 0.04f), Main, Uv(random));

            s.Panel(ShedDoor);
            s.Part(ShedDoor, ShedDoor);
            var doorZ = -ShedWall + ShedBoard * 0.5f;
            for (var i = 0; i < 4; i++)
                s.Plank(new Vector3(-0.3f + i * 0.2f, doorTop * 0.5f + 0.01f, doorZ), Quaternion.identity, new Vector3(0.195f, doorTop - 0.03f, ShedBoard), Main, Uv(random));
            var ledgeZ = -ShedWall - 0.0125f;
            s.Plank(new Vector3(0f, 0.3f, ledgeZ), Quaternion.identity, new Vector3(0.74f, 0.11f, 0.025f), Main, Uv(random));
            s.Plank(new Vector3(0f, 1.55f, ledgeZ), Quaternion.identity, new Vector3(0.74f, 0.11f, 0.025f), Main, Uv(random));
            var braceFrom = new Vector3(-0.3f, 0.36f, ledgeZ);
            var braceTo = new Vector3(0.3f, 1.49f, ledgeZ);
            var brace = braceTo - braceFrom;
            s.Plank((braceFrom + braceTo) * 0.5f, Quaternion.FromToRotation(Vector3.up, brace.normalized), new Vector3(0.1f, brace.magnitude, 0.025f), Main, Uv(random));
            foreach (var y in new[] { 0.3f, 1.55f })
                s.Plank(new Vector3(-0.26f, y, ledgeZ - 0.018f), Quaternion.identity, new Vector3(0.3f, 0.035f, 0.008f), Trim, default); // hinge straps
            s.Plank(new Vector3(0.3f, 0.95f, ledgeZ - 0.02f), Quaternion.identity, new Vector3(0.03f, 0.14f, 0.02f), Trim, default); // handle

            // Back wall (z = +ShedWall): three panels of six boards.
            var backZ = ShedWall - ShedBoard * 0.5f;
            for (var p = 0; p < 3; p++)
            {
                s.Panel($"back_{p}");
                for (var i = p * 6; i < p * 6 + 6; i++)
                {
                    s.Board(WallBack, i);
                    WallBoard(s, BoardX(i), backZ, boardWidth, random);
                }
                var x0 = BoardX(p * 6) - ShedPitch * 0.5f;
                s.Part($"{WallBack}_rails_{p}", WallBack);
                Rails(s, new Vector3(x0 + 0.6f, 0f, railInset), new Vector3(1.2f, 0f, 0f), random);
            }

            // Gable ends (x = ±ShedWall): boards run up to the roof line; the end panels carry the corner posts.
            var underside = ShedWallHeight + 0.02f;
            float Top(float z) => underside + ShedRoofRise * (1f - Mathf.Abs(z) / ShedWall) - 0.005f;
            foreach (var side in new[] { -1f, 1f })
            for (var p = 0; p < 3; p++)
            {
                var wall = side < 0 ? WallLeft : WallRight;
                s.Panel($"{wall}_{p}");
                var x = side * (ShedWall - ShedBoard * 0.5f);
                var pose = Quaternion.Euler(0f, -90f, 0f); // profile X -> world Z, extrusion -> world X
                for (var j = p * 6; j < p * 6 + 6; j++)
                {
                    s.Board(wall, j);
                    var z0 = -1.8f + ShedPitch * j;
                    var z1 = z0 + boardWidth;
                    var bottom = Mathf.Abs(Jitter(random, 0.01f));
                    s.Prism(new Vector3(x, 0f, 0f), pose, new[]
                    {
                        new Vector2(z0, bottom), new Vector2(z1, bottom), new Vector2(z1, Top(z1)), new Vector2(z0, Top(z0)),
                    }, ShedBoard, Main, Uv(random));
                }
                var z0Panel = -1.8f + ShedPitch * p * 6;
                s.Part($"{wall}_rails_{p}", wall);
                Rails(s, new Vector3(side * railInset, 0f, z0Panel + 0.6f), new Vector3(0f, 0f, 1.2f), random);
                if (p != 1)
                {
                    var corner = p == 0 ? -1f : 1f;
                    var postCenter = ShedWall - 0.05f;
                    s.Part($"{wall}_post_{(p == 0 ? 0 : 1)}", wall);
                    s.BevelledBox(new Vector3(side * postCenter, ShedWallHeight * 0.5f, corner * postCenter), Quaternion.identity,
                        new Vector3(0.1f, ShedWallHeight, 0.1f), 0.012f, Main, Uv(random));
                }
            }

            // Roof: two slopes from the ridge (along X) down to the eaves, each split at x = 0 in the intact model.
            var theta = Mathf.Atan2(ShedRoofRise, ShedWall);
            var slopeLength = ShedRoofReach / Mathf.Cos(theta);
            var ridgeY = underside + ShedRoofRise;
            foreach (var zSide in new[] { -1f, 1f })
            foreach (var xSide in new[] { -1f, 1f })
            {
                var down = new Vector3(0f, -Mathf.Sin(theta), zSide * Mathf.Cos(theta));
                var normal = new Vector3(0f, Mathf.Cos(theta), zSide * Mathf.Sin(theta));
                var rotation = Quaternion.LookRotation(down, normal);
                var name = $"roof_{(zSide < 0 ? "front" : "back")}_{(xSide < 0 ? "left" : "right")}";
                s.Panel(name, rotation);
                s.Part(name, zSide < 0 ? RoofFront : RoofBack, rotation);
                var halfLength = ShedRoofReach - 0.003f;
                var start = new Vector3(xSide * ShedRoofReach * 0.5f, ridgeY, 0f);
                var sheetCenter = start + down * (slopeLength * 0.5f) + normal * (ShedRoofSheet * 0.5f);
                s.Plank(sheetCenter, rotation, new Vector3(halfLength, ShedRoofSheet, slopeLength), Trim, default);
                for (var r = 0; r < 5; r++)
                {
                    var x = xSide * (0.2f + r * 0.4f);
                    var seam = new Vector3(x, sheetCenter.y, sheetCenter.z) + normal * (ShedRoofSheet * 0.5f + 0.0125f);
                    s.Plank(seam, rotation, new Vector3(0.03f, 0.025f, slopeLength - 0.02f), Trim, default);
                }
                var barge = new Vector3(xSide * (ShedRoofReach - 0.0125f), sheetCenter.y, sheetCenter.z) - normal * 0.045f;
                s.Plank(barge, rotation, new Vector3(0.025f, 0.12f, slopeLength), Main, Uv(random));
                var eave = start + down * (slopeLength - 0.0125f) - normal * 0.045f;
                s.Plank(eave, rotation, new Vector3(halfLength - 0.03f, 0.12f, 0.025f), Main, Uv(random));
            }

            // The ridge cap rides on the front slope when the roof breaks.
            s.Panel("ridge_cap");
            s.Part("ridge_cap", RoofFront);
            var ridgeTop = ridgeY + ShedRoofSheet / Mathf.Cos(theta);
            s.Prism(new Vector3(0f, ridgeTop + 0.03f, 0f), Quaternion.Euler(0f, -90f, 0f), new[]
            {
                new Vector2(-0.14f, -0.03f), new Vector2(0.14f, -0.03f), new Vector2(0.14f, -0.005f), new Vector2(0f, 0.045f), new Vector2(-0.14f, -0.005f),
            }, ShedRoofReach * 2f - 0.02f, Trim, default);
            return s;
        }

        // A vertical wall board standing on the ground; tops differ by up to 1.5 cm.
        private static void WallBoard(ShedSketch sketch, float x, float z, float width, System.Random random)
        {
            var height = ShedWallHeight - Mathf.Abs(Jitter(random, 0.015f));
            sketch.Plank(new Vector3(x, height * 0.5f, z), Quaternion.identity, new Vector3(width, height, ShedBoard), Main, Uv(random));
        }

        // Three horizontal rails behind a wall panel (bottom, middle, top plate).
        private static void Rails(ShedSketch sketch, Vector3 center, Vector3 span, System.Random random)
        {
            var alongX = Mathf.Abs(span.x) > Mathf.Abs(span.z);
            var length = alongX ? span.x : span.z;
            var size = alongX ? new Vector3(length, 0.09f, 0.04f) : new Vector3(0.04f, 0.09f, length);
            foreach (var y in new[] { 0.25f, 1.05f, ShedWallHeight - 0.05f })
                sketch.Plank(new Vector3(center.x, y, center.z), Quaternion.identity, size, Main, Uv(random));
        }

        /// <summary>One shed part (a board, a rail set, a post, the door…): its wall and its primitives, replayable into any piece.</summary>
        private sealed class ShedPart
        {
            public readonly string Name;
            public readonly string Wall;
            public readonly int BoardIndex; // 0..17 along the wall for a board, -1 otherwise
            public readonly Quaternion Frame; // rotation of a piece made of this part (roof slopes)
            public readonly List<Action<Piece>> Ops = new List<Action<Piece>>();

            public ShedPart(string name, string wall, int boardIndex, Quaternion frame)
            {
                Name = name;
                Wall = wall;
                BoardIndex = boardIndex;
                Frame = frame;
            }

            public bool IsBoard => BoardIndex >= 0;
        }

        /// <summary>Records every primitive into the current intact panel and the current part at the same time.</summary>
        private sealed class ShedSketch
        {
            public readonly List<Piece> Panels = new List<Piece>();
            public readonly List<ShedPart> Parts = new List<ShedPart>();
            private Piece panel;
            private ShedPart part;

            public void Panel(string name) => Panel(name, Quaternion.identity);

            public void Panel(string name, Quaternion rotation)
            {
                panel = new Piece(name, rotation);
                Panels.Add(panel);
                part = null;
            }

            public void Part(string name, string wall) => Part(name, wall, Quaternion.identity);

            public void Part(string name, string wall, Quaternion frame)
            {
                part = new ShedPart(name, wall, -1, frame);
                Parts.Add(part);
            }

            public void Board(string wall, int index)
            {
                part = new ShedPart($"{wall}_b{index:00}", wall, index, Quaternion.identity);
                Parts.Add(part);
            }

            public void Plank(Vector3 position, Quaternion rotation, Vector3 size, int submesh, Vector2 uv)
            {
                panel.Plank(position, rotation, size, submesh, uv);
                part.Ops.Add(piece => piece.Plank(position, rotation, size, submesh, uv));
            }

            public void BevelledBox(Vector3 position, Quaternion rotation, Vector3 size, float bevel, int submesh, Vector2 uv)
            {
                panel.BevelledBox(position, rotation, size, bevel, submesh, uv);
                part.Ops.Add(piece => piece.BevelledBox(position, rotation, size, bevel, submesh, uv));
            }

            public void Prism(Vector3 position, Quaternion rotation, IList<Vector2> profile, float depth, int submesh, Vector2 uv)
            {
                var copy = new Vector2[profile.Count];
                profile.CopyTo(copy, 0);
                panel.Prism(position, rotation, copy, depth, submesh, uv);
                part.Ops.Add(piece => piece.Prism(position, rotation, copy, depth, submesh, uv));
            }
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

        // ---------- Multi-part objects (TASK 014b) ----------

        private const string AssemblyDir = "Assets/_BlastLab/ScriptableObjects/Assembly";

        // Sub-mesh slots of multi-part objects: 0 = paint, 1 = rubber / dark trim, 2 = glass (sedan) or chrome (bicycle).
        private const int Paint = 0;
        private const int Rubber = 1;
        private const int Accent = 2;

        /// <summary>Materials this tool owns (URP Lit, no textures): created when missing, updated on every run.</summary>
        private static readonly (string Name, Color Color, float Metallic, float Smoothness)[] OwnMaterials =
        {
            ("Car_Paint", new Color(0.42f, 0.47f, 0.52f), 0.55f, 0.66f),     // one neutral blue-grey for every car body
            ("Rubber_Dark", new Color(0.055f, 0.055f, 0.06f), 0f, 0.22f),    // tyres, bumpers, trim
            ("Glass_Tinted", new Color(0.07f, 0.095f, 0.115f), 0.2f, 0.93f), // intact windows: opaque, glossy, tinted
        };

        /// <summary>Description of one multi-part object and the code that builds its body and parts.</summary>
        private sealed class AssemblySpec
        {
            public string Id;
            public string DisplayName;
            public ObjectCategory Category;
            public DurabilityTier Durability;
            public Vector3Int Cells;
            public MaterialKind Kind;
            public CatalogGroup Group;
            public string[] Materials; // per sub-mesh slot: Paint, Rubber, Accent
            public float BodyIntegrityScale;
            public float[] StageFractions;
            public float DentDepth;     // deepest dent at the last stage, metres; 0 = no stage meshes
            public float DentMinHeight; // vertices below this (underbody) never move
            public DentSource DentSource; // where the dent stage meshes come from (DentDepth > 0)
            public Func<AssemblyModel> Build;
        }

        /// <summary>Where a multi-part object's dent stage meshes come from.</summary>
        private enum DentSource
        {
            /// <summary>Baked here from the body mesh by <see cref="DentBaker"/>.</summary>
            Baker,
            /// <summary>The model's own stage meshes (Blender shape keys, <see cref="AssemblyModel.BodyStages"/>), checked, never replaced.</summary>
            ShapeKeyStages,
        }

        private sealed class PartModel
        {
            public string Name;
            public AssemblyPartKind Kind;
            public MaterialKind Material;
            public float IntegrityScale;
            public int DetachAtBodyStage;
            public readonly List<Piece> Pieces = new List<Piece>();
        }

        private sealed class AssemblyModel
        {
            public readonly List<Piece> Body = new List<Piece>();
            /// <summary>Dent stage k + 1: one piece per <see cref="Body"/> piece, same order (DentSource.ShapeKeyStages).</summary>
            public readonly List<List<Piece>> BodyStages = new List<List<Piece>>();
            public readonly List<PartModel> Parts = new List<PartModel>();

            public PartModel Part(string name, AssemblyPartKind kind, MaterialKind material, float integrityScale, int detachAtBodyStage)
            {
                var part = new PartModel
                {
                    Name = name, Kind = kind, Material = material, IntegrityScale = integrityScale, DetachAtBodyStage = detachAtBodyStage,
                };
                Parts.Add(part);
                return part;
            }
        }

        // Integrity (abstract game points) = durability-tier integrity × scale; Medium = 70, Fragile = 20
        // (DestructionSettings). Tuned against the catalog charges (AssemblyBalancePlayModeTests): Lv1 close by dents and
        // breaks glass, Lv3 close by knocks parts off, Lv5 close by breaks the body.
        private const float SedanBodyScale = 2.5f;
        private const float SedanGlassScale = 0.2f;
        private const float SedanPanelScale = 0.9f; // wheels, doors: just above what Lv1 does at point blank (60)
        private const float SedanHoodScale = 0.8f;
        private const float BicycleBodyScale = 3f;
        private const float BicyclePartScale = 0.6f;

        private static readonly AssemblySpec[] AssemblySpecs =
        {
            new AssemblySpec
            {
                Id = SedanId, DisplayName = "Sedan", Category = ObjectCategory.Prop, Durability = DurabilityTier.Medium,
                Cells = new Vector3Int(9, 3, 4), Kind = MaterialKind.Metal, Group = CatalogGroup.Auto,
                Materials = new[] { "Car_Paint", "Rubber_Dark", "Glass_Tinted" },
                BodyIntegrityScale = SedanBodyScale, StageFractions = new[] { 0.75f, 0.4f },
                DentDepth = 0.1f, DentMinHeight = 0.32f, DentSource = DentSource.ShapeKeyStages, Build = BuildSedan,
            },
            new AssemblySpec
            {
                Id = "prop_bicycle", DisplayName = "Bicycle", Category = ObjectCategory.Prop, Durability = DurabilityTier.Fragile,
                Cells = new Vector3Int(4, 2, 1), Kind = MaterialKind.Metal, Group = CatalogGroup.Auto,
                Materials = new[] { "Car_Paint", "Rubber_Dark", "SafeChrome" },
                BodyIntegrityScale = BicycleBodyScale, StageFractions = new[] { 0.75f, 0.4f },
                DentDepth = 0f, DentSource = DentSource.Baker, Build = BuildBicycle,
            },
        };

        private static void EnsureOwnMaterials()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var (name, color, metallic, smoothness) in OwnMaterials)
            {
                var path = $"{ItemMaterials}/{name}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                var created = material == null;
                if (created) material = new Material(shader) { name = name };
                material.SetColor("_BaseColor", color);
                material.SetColor("_Color", color);
                material.SetFloat("_Metallic", metallic);
                material.SetFloat("_Smoothness", smoothness);
                if (created) AssetDatabase.CreateAsset(material, path);
                else EditorUtility.SetDirty(material);
            }
        }

        private static string BuildAssembly(AssemblySpec spec)
        {
            var materials = new Material[spec.Materials.Length];
            for (var i = 0; i < materials.Length; i++) materials[i] = LoadMaterial(spec.Materials[i]);
            var shardMaterial = AssetDatabase.LoadAssetAtPath<Material>(GlassAssetsBuilder.ShardMaterialPath);
            if (shardMaterial == null) throw new InvalidOperationException("YardPropsBuilder: run BlastLab ▸ Build Glass Assets first.");

            var model = spec.Build();
            var footprint = (Vector3)spec.Cells * ObjectAuthoring.CellSize;
            EnsureFolder(ModelDir, spec.Id);
            var dir = $"{ModelDir}/{spec.Id}";
            var everything = new LowPolyMesh(3); // the whole object as one mesh: the "model" New Object… would take

            // Body: its break pieces merged into one mesh (root space; child "Body" sits at the pivot).
            var bodyBuilder = new LowPolyMesh(3);
            var bodyFragments = new List<FractureSet.Fragment>();
            var bodyPieceMeshes = new List<Mesh>();
            foreach (var piece in model.Body)
            {
                piece.Finish(out var position, out var rotation);
                bodyBuilder.Append(piece.Mesh, Matrix4x4.TRS(position, rotation, Vector3.one));
                bodyFragments.Add(MakeFragment(spec.Id, piece, materials, null, bodyPieceMeshes));
            }
            everything.Append(bodyBuilder, Matrix4x4.identity);
            var bodyMesh = SaveMesh(bodyBuilder.ToMesh($"{spec.Id}_body", true, out var bodyUsed), $"{dir}/Body.asset");
            var bodyMaterials = Pick(materials, bodyUsed);

            // Parts: one child each, centred on the part's box. Glass shows tinted panes and breaks into see-through shards.
            var configParts = new List<AssemblyConfig.Part>();
            var partMeshes = new List<Mesh>();
            var visuals = new List<(string Name, Mesh Mesh, Material[] Materials, Vector3 Position)>();
            var partPieces = 0;
            foreach (var part in model.Parts)
            {
                var posed = new LowPolyMesh(3);
                foreach (var piece in part.Pieces)
                {
                    piece.Finish(out var position, out var rotation);
                    posed.Append(piece.Mesh, Matrix4x4.TRS(position, rotation, Vector3.one));
                }
                var bounds = posed.Bounds;
                var visual = new LowPolyMesh(3);
                visual.Append(posed, Matrix4x4.Translate(-bounds.center));
                everything.Append(posed, Matrix4x4.identity);

                var glass = part.Kind == AssemblyPartKind.Glass;
                var fragments = new FractureSet.Fragment[part.Pieces.Count];
                for (var p = 0; p < fragments.Length; p++)
                    fragments[p] = MakeFragment(spec.Id, part.Pieces[p], materials, glass ? shardMaterial : null, partMeshes);
                partPieces += fragments.Length;

                var visualMesh = SaveMesh(visual.ToMesh($"{spec.Id}_{part.Name}", true, out var used), $"{dir}/{part.Name}.asset");
                visuals.Add((part.Name, visualMesh, Pick(materials, used), bounds.center));
                configParts.Add(new AssemblyConfig.Part
                {
                    name = part.Name,
                    kind = part.Kind,
                    material = part.Material,
                    integrityScale = part.IntegrityScale,
                    detachAtBodyStage = part.DetachAtBodyStage,
                    localCenter = bounds.center,
                    localExtents = bounds.extents + Vector3.one * 0.02f,
                    pieces = fragments,
                });
            }

            var size = everything.Bounds;
            if (size.min.y < -1e-3f || size.max.y > footprint.y + 1e-3f ||
                Mathf.Abs(size.center.x) + size.extents.x > footprint.x * 0.5f + 1e-3f ||
                Mathf.Abs(size.center.z) + size.extents.z > footprint.z * 0.5f + 1e-3f)
                Debug.LogWarning($"BlastLab: {spec.Id} model {size.size} sticks out of its footprint {footprint}.");

            var modelMesh = SaveMesh(everything.ToMesh($"{spec.Id}_model", true, out var modelUsed), $"{dir}/Model.asset");
            var modelPrefab = SaveModelPrefab(spec.Id, modelMesh, Pick(materials, modelUsed), $"{dir}/{spec.Id}_Model.prefab");

            var config = AssetDatabase.LoadAssetAtPath<SandboxObjectConfig>($"{ObjectAuthoring.CatalogDir}/{spec.Id}.asset");
            if (config == null)
            {
                if (ObjectAuthoring.IdExists(spec.Id))
                    throw new InvalidOperationException($"{spec.Id}: a prefab or catalog entry exists without its config; remove it and rerun.");
                config = ObjectAuthoring.Create(new ObjectRequest
                {
                    Model = modelPrefab,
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

            // Dent stages: same vertices as the body, pushed in a little more at each stage.
            var stageMeshes = Array.Empty<Mesh>();
            if (spec.DentDepth > 0f)
                stageMeshes = spec.DentSource == DentSource.ShapeKeyStages
                    ? ShapeKeyStageMeshes(spec, model, bodyMesh, bodyUsed)
                    : DentBaker.Bake(bodyMesh, spec.Id, spec.StageFractions.Length, spec.DentDepth, spec.DentMinHeight);
            else if (model.BodyStages.Count > 0)
                throw new InvalidOperationException($"{spec.Id}: the model has dent stages but DentDepth is 0.");

            var prefab = WriteAssemblyPrefab(spec.Id, footprint, bodyMesh, bodyMaterials, visuals);
            var set = WriteBodyFractureSet(spec.Id, bodyFragments, bodyPieceMeshes);
            var assembly = WriteAssemblyConfig(spec, stageMeshes, configParts, partMeshes);
            UpdateConfig(config, spec.DisplayName, spec.Category, spec.Durability, spec.Cells, spec.Kind, spec.Group, prefab, set, assembly);
            ObjectAuthoring.EnsureInCatalog(config);

            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) CatalogIconRenderer.Render(config);
            else Debug.LogWarning($"BlastLab: no graphics device, icon of {spec.Id} not rebuilt. Run BlastLab ▸ Rebuild Catalog Icons.");

            var pieces = bodyFragments.Count + partPieces;
            if (pieces > YardBudgets.PieceLimit(spec.Id))
                Debug.LogWarning($"BlastLab: {spec.Id} has {pieces} pieces, budget {YardBudgets.PieceLimit(spec.Id)}.");
            return $"- {spec.Id}: {CatalogValidator.CountTriangles(prefab)} triangles, {bodyFragments.Count} body + {partPieces} part pieces " +
                   $"({model.Parts.Count} parts, {stageMeshes.Length} dent stages), model {size.size}";
        }

        private static FractureSet.Fragment MakeFragment(string id, Piece piece, Material[] materials, Material overrideMaterial, List<Mesh> meshes)
        {
            piece.Finish(out var position, out var rotation);
            var mesh = piece.Mesh.ToMesh($"{id}_{piece.Name}", true, out var used);
            meshes.Add(mesh);
            var pieceMaterials = new Material[used.Length];
            for (var i = 0; i < used.Length; i++) pieceMaterials[i] = overrideMaterial != null ? overrideMaterial : materials[used[i]];
            return new FractureSet.Fragment
            {
                mesh = mesh,
                materials = pieceMaterials,
                localPosition = position,
                localRotation = rotation,
                localScale = Vector3.one,
                colliderCenter = mesh.bounds.center,
                colliderSize = Vector3.Max(mesh.bounds.size, Vector3.one * 0.02f),
                volume = Mathf.Max(piece.Volume, 1e-4f),
            };
        }

        private static Material[] Pick(Material[] materials, int[] used)
        {
            var picked = new Material[used.Length];
            for (var i = 0; i < used.Length; i++) picked[i] = materials[used[i]];
            return picked;
        }

        // Root: one BoxCollider = footprint, PartAssembly. Children: "Body" (dent stages swap its mesh) and one
        // "Part_<name>" per part (hidden when the part goes). No child colliders. Existing children are reused by name.
        private static GameObject WriteAssemblyPrefab(string id, Vector3 footprint, Mesh bodyMesh, Material[] bodyMaterials,
            List<(string Name, Mesh Mesh, Material[] Materials, Vector3 Position)> parts)
        {
            var path = $"{ObjectAuthoring.PrefabDir}/{id}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var names = new List<string> { "Body" };
                foreach (var part in parts) names.Add("Part_" + part.Name);

                var kept = new Dictionary<string, GameObject>();
                for (var i = root.transform.childCount - 1; i >= 0; i--)
                {
                    var child = root.transform.GetChild(i).gameObject;
                    if (names.Contains(child.name) && !kept.ContainsKey(child.name) && child.transform.childCount == 0) kept.Add(child.name, child);
                    else Object.DestroyImmediate(child);
                }

                root.transform.localScale = Vector3.one;
                foreach (var collider in root.GetComponents<Collider>())
                    if (!(collider is BoxCollider)) Object.DestroyImmediate(collider);
                var boxes = root.GetComponents<BoxCollider>();
                for (var i = 1; i < boxes.Length; i++) Object.DestroyImmediate(boxes[i]);
                var box = boxes.Length > 0 ? boxes[0] : root.AddComponent<BoxCollider>();
                box.size = footprint;
                box.center = new Vector3(0f, footprint.y * 0.5f, 0f);

                GameObject Child(string name, int index, Vector3 position, Mesh mesh, Material[] materials)
                {
                    if (!kept.TryGetValue(name, out var go))
                    {
                        go = new GameObject(name);
                        go.transform.SetParent(root.transform, false);
                    }
                    go.transform.SetSiblingIndex(index);
                    go.transform.localPosition = position;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = Vector3.one;
                    go.SetActive(true);
                    foreach (var collider in go.GetComponents<Collider>()) Object.DestroyImmediate(collider);
                    var filter = go.GetComponent<MeshFilter>();
                    if (filter == null) filter = go.AddComponent<MeshFilter>();
                    var renderer = go.GetComponent<MeshRenderer>();
                    if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
                    filter.sharedMesh = mesh;
                    renderer.sharedMaterials = materials;
                    return go;
                }

                var body = Child("Body", 0, Vector3.zero, bodyMesh, bodyMaterials);
                var renderers = new Renderer[parts.Count];
                for (var i = 0; i < parts.Count; i++)
                    renderers[i] = Child("Part_" + parts[i].Name, i + 1, parts[i].Position, parts[i].Mesh, parts[i].Materials).GetComponent<MeshRenderer>();

                var assembly = root.GetComponent<PartAssembly>();
                if (assembly == null) assembly = root.AddComponent<PartAssembly>();
                assembly.Bind(renderers, body.GetComponent<MeshFilter>());
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static FractureSet WriteBodyFractureSet(string id, List<FractureSet.Fragment> fragments, List<Mesh> meshes)
        {
            EnsureFolder("Assets/_BlastLab/ScriptableObjects", "Fracture");
            var path = $"{FractureDir}/{id}_Fracture.asset";
            var set = AssetDatabase.LoadAssetAtPath<FractureSet>(path);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<FractureSet>();
                AssetDatabase.CreateAsset(set, path);
            }
            var stored = SyncSubMeshes(set, meshes);
            var result = fragments.ToArray();
            for (var i = 0; i < result.Length; i++) result[i].mesh = stored[i];
            set.SetFragments(result);
            EditorUtility.SetDirty(set);
            return set;
        }

        private static AssemblyConfig WriteAssemblyConfig(AssemblySpec spec, Mesh[] stageMeshes, List<AssemblyConfig.Part> parts, List<Mesh> pieceMeshes)
        {
            EnsureFolder("Assets/_BlastLab/ScriptableObjects", "Assembly");
            var path = $"{AssemblyDir}/{spec.Id}_Assembly.asset";
            var config = AssetDatabase.LoadAssetAtPath<AssemblyConfig>(path);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<AssemblyConfig>();
                AssetDatabase.CreateAsset(config, path);
            }

            var all = new List<Mesh>(stageMeshes);
            all.AddRange(pieceMeshes);
            var stored = SyncSubMeshes(config, all);
            var stages = new Mesh[stageMeshes.Length];
            for (var i = 0; i < stages.Length; i++) stages[i] = stored[i];
            var next = stages.Length;
            foreach (var part in parts)
                for (var p = 0; p < part.pieces.Length; p++)
                    part.pieces[p].mesh = stored[next++];

            config.SetContent(spec.BodyIntegrityScale, (float[])spec.StageFractions.Clone(), stages, parts.ToArray());
            EditorUtility.SetDirty(config);
            return config;
        }

        // Keeps sub-asset meshes stable across reruns: a mesh with the same name is overwritten in place (same file id),
        // new names are added, leftovers removed. Returns the stored meshes in the order given.
        private static List<Mesh> SyncSubMeshes(Object asset, List<Mesh> meshes)
        {
            var path = AssetDatabase.GetAssetPath(asset);
            var existing = new Dictionary<string, Mesh>();
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(sub is Mesh mesh)) continue;
                if (existing.ContainsKey(mesh.name)) Object.DestroyImmediate(mesh, true);
                else existing.Add(mesh.name, mesh);
            }

            var stored = new List<Mesh>(meshes.Count);
            foreach (var mesh in meshes)
            {
                if (existing.TryGetValue(mesh.name, out var target))
                {
                    existing.Remove(mesh.name);
                    EditorUtility.CopySerialized(mesh, target);
                    Object.DestroyImmediate(mesh);
                    EditorUtility.SetDirty(target);
                    stored.Add(target);
                }
                else
                {
                    AssetDatabase.AddObjectToAsset(mesh, asset);
                    stored.Add(mesh);
                }
            }
            foreach (var leftover in existing.Values) Object.DestroyImmediate(leftover, true);
            return stored;
        }

        // ---------- Sedan (9 x 3 x 4 cells = 4.5 x 1.5 x 2 m) ----------

        // A generic four-door saloon, front at +X, left side at +Z, modelled in Blender (TASK 016a, Tools/Blender/
        // prop_car_sedan.py) and read from Art/Models/Yard/Source/prop_car_sedan.fbx + .parts.json. The FBX is the geometry
        // only; names, order, kinds, integrity and detach stages stay here. Body = 5 break pieces with two dent stages
        // each (<piece>__dent1/__dent2); parts: 4 wheels, 2 front doors, hood, trunk, windshield (4 shards), rear glass (3),
        // side glass 2 × 2. Pieces: 5 + 8 + 11 = 24, the object budget. Nothing falls back to procedural geometry: a missing
        // or mismatching export stops the build.
        private const string SedanId = "prop_car_sedan";
        private static readonly string[] SedanSlots = { "Paint", "Rubber", "Accent" }; // FBX material names, in slot order

        private static readonly string[] SedanBody = { "body_front", "body_middle", "body_rear", "body_cabin_front", "body_cabin_rear" };

        /// <summary>One AssemblyConfig part of the sedan: game data here, pieces (by name) from the Blender export.</summary>
        private sealed class SedanPartSpec
        {
            public string Name;
            public AssemblyPartKind Kind;
            public MaterialKind Material;
            public float IntegrityScale;
            public int DetachAtBodyStage;
            public string[] Pieces;

            public SedanPartSpec(string name, AssemblyPartKind kind, MaterialKind material, float integrityScale, int detachAtBodyStage,
                params string[] pieces)
            {
                Name = name;
                Kind = kind;
                Material = material;
                IntegrityScale = integrityScale;
                DetachAtBodyStage = detachAtBodyStage;
                Pieces = pieces.Length > 0 ? pieces : new[] { name };
            }
        }

        // AssemblyConfig.Parts in this order (index = PartAssembly renderer index); front doors come off at body stage 2.
        private static readonly SedanPartSpec[] SedanParts =
        {
            new SedanPartSpec("wheel_fl", AssemblyPartKind.Detachable, MaterialKind.Metal, SedanPanelScale, 0),
            new SedanPartSpec("wheel_fr", AssemblyPartKind.Detachable, MaterialKind.Metal, SedanPanelScale, 0),
            new SedanPartSpec("wheel_rl", AssemblyPartKind.Detachable, MaterialKind.Metal, SedanPanelScale, 0),
            new SedanPartSpec("wheel_rr", AssemblyPartKind.Detachable, MaterialKind.Metal, SedanPanelScale, 0),
            new SedanPartSpec("door_left", AssemblyPartKind.Detachable, MaterialKind.Metal, SedanPanelScale, 2),
            new SedanPartSpec("door_right", AssemblyPartKind.Detachable, MaterialKind.Metal, SedanPanelScale, 2),
            new SedanPartSpec("hood", AssemblyPartKind.Detachable, MaterialKind.Metal, SedanHoodScale, 0),
            new SedanPartSpec("trunk", AssemblyPartKind.Detachable, MaterialKind.Metal, SedanHoodScale, 0),
            new SedanPartSpec("glass_windshield", AssemblyPartKind.Glass, MaterialKind.Glass, SedanGlassScale, 0,
                "windshield_0", "windshield_1", "windshield_2", "windshield_3"),
            new SedanPartSpec("glass_rear", AssemblyPartKind.Glass, MaterialKind.Glass, SedanGlassScale, 0,
                "rear_glass_0", "rear_glass_1", "rear_glass_2"),
            new SedanPartSpec("glass_side_left", AssemblyPartKind.Glass, MaterialKind.Glass, SedanGlassScale, 0,
                "glass_side_left_front", "glass_side_left_rear"),
            new SedanPartSpec("glass_side_right", AssemblyPartKind.Glass, MaterialKind.Glass, SedanGlassScale, 0,
                "glass_side_right_front", "glass_side_right_rear"),
        };

        private static AssemblyModel BuildSedan()
        {
            var source = LoadSource(SedanId, SedanSlots);
            const int stageCount = 2; // = AssemblySpec.StageFractions of the sedan
            var model = new AssemblyModel();
            var used = new HashSet<string>(StringComparer.Ordinal);

            YardSourcePart Take(string name, string group)
            {
                var part = source.Get(name);
                if (part.IsStage) throw new InvalidOperationException($"{source.Source}: '{name}' is a dent stage, expected a piece.");
                if (part.Group != group)
                    throw new InvalidOperationException($"{source.Source}: '{name}' has group '{part.Group}', expected '{group}'.");
                used.Add(name);
                return part;
            }

            foreach (var name in SedanBody) model.Body.Add(Piece.FromMesh(Take(name, "body")));

            // Dent stage k = the body pieces' __dentk meshes, in body piece order.
            for (var k = 1; k <= stageCount; k++) model.BodyStages.Add(new List<Piece>());
            foreach (var name in SedanBody)
            {
                var stages = source.StagesOf(name);
                if (stages.Count != stageCount)
                    throw new InvalidOperationException($"{source.Source}: '{name}' has {stages.Count} dent stages, expected {stageCount}.");
                for (var k = 0; k < stageCount; k++)
                {
                    if (stages[k].Stage != k + 1)
                        throw new InvalidOperationException($"{source.Source}: '{name}' dent stages are not 1..{stageCount}.");
                    used.Add(stages[k].Name);
                    model.BodyStages[k].Add(Piece.FromMesh(stages[k]));
                }
            }

            foreach (var spec in SedanParts)
            {
                var part = model.Part(spec.Name, spec.Kind, spec.Material, spec.IntegrityScale, spec.DetachAtBodyStage);
                foreach (var name in spec.Pieces) part.Pieces.Add(Piece.FromMesh(Take(name, spec.Name)));
            }

            foreach (var part in source.Parts)
                if (!used.Contains(part.Name))
                    throw new InvalidOperationException($"{source.Source}: '{part.Name}' (group '{part.Group}') is not used by the sedan.");

            // Orientation: front at +X, left side at +Z. A mirrored export (axis conversion) fails here, not in the game.
            var hood = source.Get("hood").Mesh.bounds.center;
            var doorLeft = source.Get("door_left").Mesh.bounds.center;
            if (hood.x <= 0f || doorLeft.z <= 0f)
                throw new InvalidOperationException(
                    $"{source.Source}: mirrored or turned export (hood centre {hood:F3}, door_left centre {doorLeft:F3}; expected hood.x > 0, door_left.z > 0).");
            return model;
        }

        // A Blender yard model with its import settings checked (the rules come from YardModelImportPostprocessor).
        private static YardSourceModel LoadSource(string id, IReadOnlyList<string> slots)
        {
            var path = $"{YardModelImportRules.SourceFolder}{id}.fbx";
            var problems = new List<string>();
            YardModelImportRules.Check(AssetImporter.GetAtPath(path) as ModelImporter, problems);
            if (problems.Count > 0)
                throw new InvalidOperationException($"YardPropsBuilder: {path} import settings are wrong (reimport it):\n- {string.Join("\n- ", problems)}");
            return YardSourceModel.Load(path, slots);
        }

        // Dent stage meshes from the Blender shape keys: stage k = the k-th stage piece of every body piece, placed exactly
        // like its basis, so unchanged vertices are bit-identical and PartAssembly can swap sharedMesh.
        private static Mesh[] ShapeKeyStageMeshes(AssemblySpec spec, AssemblyModel model, Mesh body, int[] bodyUsed)
        {
            if (model.BodyStages.Count != spec.StageFractions.Length)
                throw new InvalidOperationException(
                    $"{spec.Id}: {model.BodyStages.Count} dent stages from the model, {spec.StageFractions.Length} stage fractions.");
            var result = new Mesh[model.BodyStages.Count];
            for (var k = 0; k < result.Length; k++)
            {
                var pieces = model.BodyStages[k];
                if (pieces.Count != model.Body.Count)
                    throw new InvalidOperationException($"{spec.Id}: dent stage {k + 1} has {pieces.Count} pieces, the body {model.Body.Count}.");
                var builder = new LowPolyMesh(3);
                for (var i = 0; i < pieces.Count; i++)
                {
                    var basis = model.Body[i];
                    basis.Finish(out var position, out var rotation);
                    pieces[i].FinishLike(basis);
                    builder.Append(pieces[i].Mesh, Matrix4x4.TRS(position, rotation, Vector3.one));
                }
                var mesh = builder.ToMesh($"{spec.Id}_body_stage{k + 1}", true, out var used);
                if (!SameSlots(used, bodyUsed))
                    throw new InvalidOperationException($"{spec.Id}: dent stage {k + 1} uses other materials than the body.");
                result[k] = mesh;
            }
            CheckDentStages(spec, body, result);
            return result;
        }

        private static bool SameSlots(int[] a, int[] b)
        {
            if (a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        // Dent stages: same vertices and triangles as the body; vertices below DentMinHeight bit-identical; no vertex
        // further than DentDepth + 1 mm from the body; each stage at least as deep as the one before (vertex by vertex).
        private static void CheckDentStages(AssemblySpec spec, Mesh body, Mesh[] stages)
        {
            const float depthSlack = 0.001f;
            const float orderSlack = 1e-4f;
            var problems = new List<string>();
            void Problem(string text)
            {
                if (problems.Count < 12) problems.Add(text);
            }

            var basis = body.vertices;
            var previous = new float[basis.Length];
            for (var k = 0; k < stages.Length; k++)
            {
                var stage = stages[k];
                var moved = stage.vertices;
                if (moved.Length != basis.Length)
                {
                    Problem($"{stage.name}: {moved.Length} vertices, body {basis.Length}");
                    continue;
                }
                if (stage.subMeshCount != body.subMeshCount) Problem($"{stage.name}: {stage.subMeshCount} sub-meshes, body {body.subMeshCount}");
                else
                    for (var s = 0; s < body.subMeshCount; s++)
                    {
                        var a = body.GetTriangles(s);
                        var b = stage.GetTriangles(s);
                        var same = a.Length == b.Length;
                        for (var t = 0; same && t < a.Length; t++) same = a[t] == b[t];
                        if (!same) Problem($"{stage.name}: sub-mesh {s} triangles differ from the body");
                    }

                for (var i = 0; i < basis.Length; i++)
                {
                    var p = basis[i];
                    var q = moved[i];
                    var offset = (q - p).magnitude;
                    if (p.y < spec.DentMinHeight && (p.x != q.x || p.y != q.y || p.z != q.z))
                        Problem($"{stage.name}: vertex {i} at {p:F4} is below {spec.DentMinHeight} m but moved {offset * 1000f:F3} mm");
                    if (offset > spec.DentDepth + depthSlack)
                        Problem($"{stage.name}: vertex {i} at {p:F4} moved {offset:F4} m, more than {spec.DentDepth} + {depthSlack} m");
                    if (k > 0 && offset < previous[i] - orderSlack)
                        Problem($"{stage.name}: vertex {i} at {p:F4} moved {offset:F4} m, less than stage {k} ({previous[i]:F4} m)");
                    previous[i] = offset;
                }
            }
            if (problems.Count > 0)
                throw new InvalidOperationException($"YardPropsBuilder: {spec.Id} dent stages are invalid:\n- {string.Join("\n- ", problems)}");
        }

        // ---------- Bicycle (4 x 2 x 1 cells = 2 x 1 x 0.5 m) ----------

        // A plain diamond-frame bicycle, front at +X. Body = frame in 3 break pieces (front: head tube, fork, down tube;
        // main: seat and top tubes, saddle, cranks; rear: stays). Parts: 2 wheels, handlebar (comes off at stage 2).
        private static AssemblyModel BuildBicycle()
        {
            var model = new AssemblyModel();
            const float wheelY = 0.35f;
            const float wheelX = 0.53f;
            var rearAxle = new Vector3(-wheelX, wheelY, 0f);
            var frontAxle = new Vector3(wheelX, wheelY, 0f);
            var bracket = new Vector3(-0.05f, 0.30f, 0f);
            var seatTop = new Vector3(-0.17f, 0.80f, 0f);
            var headTop = new Vector3(0.36f, 0.84f, 0f);
            var headBottom = new Vector3(0.40f, 0.66f, 0f);
            var across = Quaternion.Euler(90f, 0f, 0f); // cylinder Y -> Z

            var front = new Piece("frame_front");
            Tube(front, headBottom, headTop, 0.024f, Paint);
            Tube(front, bracket, headBottom, 0.02f, Paint);
            front.Plank(new Vector3(0.405f, 0.645f, 0f), Quaternion.identity, new Vector3(0.045f, 0.03f, 0.12f), Paint, default); // fork crown
            foreach (var z in new[] { -0.045f, 0.045f })
                Tube(front, new Vector3(0.41f, 0.64f, z), frontAxle + new Vector3(0f, 0f, z), 0.012f, Paint);

            var main = new Piece("frame_main");
            Tube(main, bracket, seatTop, 0.018f, Paint);
            Tube(main, new Vector3(-0.16f, 0.77f, 0f), new Vector3(0.37f, 0.80f, 0f), 0.017f, Paint);
            Tube(main, seatTop, new Vector3(-0.19f, 0.88f, 0f), 0.012f, Accent);
            main.Plank(new Vector3(-0.20f, 0.905f, 0f), Quaternion.identity, new Vector3(0.24f, 0.045f, 0.11f), Rubber, default); // saddle
            main.Cylinder(bracket, across, 0.03f, 0.09f, 8, Paint, true);
            main.Cylinder(bracket + new Vector3(0f, 0f, 0.06f), across, 0.1f, 0.008f, 16, Accent, false); // chainring
            foreach (var (z, down) in new[] { (0.075f, 1f), (-0.075f, -1f) })
            {
                var pedal = bracket + new Vector3(0.06f * down, -0.15f * down, z);
                Tube(main, bracket + new Vector3(0f, 0f, z), pedal, 0.01f, Accent);
                main.Plank(pedal + new Vector3(0f, 0f, 0.04f * Mathf.Sign(z)), Quaternion.identity, new Vector3(0.09f, 0.02f, 0.07f), Rubber, default);
            }

            var rear = new Piece("frame_rear");
            foreach (var z in new[] { -0.04f, 0.04f })
            {
                Tube(rear, bracket + new Vector3(0f, 0f, z), rearAxle + new Vector3(0f, 0f, z), 0.011f, Paint);
                Tube(rear, new Vector3(-0.165f, 0.76f, z), rearAxle + new Vector3(0f, 0f, z), 0.01f, Paint);
            }
            model.Body.AddRange(new[] { front, main, rear });

            foreach (var (name, center) in new[] { ("wheel_front", frontAxle), ("wheel_rear", rearAxle) })
            {
                var part = model.Part(name, AssemblyPartKind.Detachable, MaterialKind.Metal, BicyclePartScale, 0);
                var wheel = new Piece(name);
                Ring(wheel, center, 0.3175f, 0.045f, 0.038f, 18, Rubber); // tyre
                Ring(wheel, center, 0.28f, 0.02f, 0.022f, 18, Accent);    // rim
                for (var k = 0; k < 6; k++)
                    wheel.Plank(center, Quaternion.Euler(0f, 0f, k * 30f), new Vector3(0.54f, 0.006f, 0.006f), Accent, default); // spokes
                wheel.Cylinder(center, across, 0.025f, 0.08f, 8, Accent, true);
                part.Pieces.Add(wheel);
            }

            var bar = model.Part("handlebar", AssemblyPartKind.Detachable, MaterialKind.Metal, BicyclePartScale, 2);
            var handlebar = new Piece("handlebar");
            Tube(handlebar, headTop, new Vector3(0.34f, 0.94f, 0f), 0.014f, Accent);
            handlebar.Cylinder(new Vector3(0.33f, 0.95f, 0f), across, 0.012f, 0.46f, 8, Accent, true);
            foreach (var z in new[] { -0.2f, 0.2f })
                handlebar.Cylinder(new Vector3(0.33f, 0.95f, z), across, 0.017f, 0.09f, 8, Rubber, true);
            bar.Pieces.Add(handlebar);
            return model;
        }

        // Round tube from a to b.
        private static void Tube(Piece piece, Vector3 a, Vector3 b, float radius, int submesh) =>
            piece.Cylinder((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, b - a), radius, (b - a).magnitude, 8, submesh, true);

        // A ring of short boxes around the Z axis (tyre, rim).
        private static void Ring(Piece piece, Vector3 center, float radius, float thickness, float width, int segments, int submesh)
        {
            var length = 2f * Mathf.PI * radius / segments * 1.04f;
            for (var i = 0; i < segments; i++)
            {
                var rotation = Quaternion.Euler(0f, 0f, (i + 0.5f) / segments * 360f);
                piece.Plank(center + rotation * Vector3.right * radius, rotation, new Vector3(thickness, length, width), submesh, default);
            }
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
            public readonly LowPolyMesh Mesh = new LowPolyMesh(3);
            public float Volume;

            /// <summary>Box collider in the centred piece frame when it is not the mesh bounds (null = mesh bounds).</summary>
            public Bounds? Collider;
            private readonly Quaternion inverse;
            private bool finished;

            /// <summary>Pose of the centred mesh (prefab space), valid after <see cref="Finish"/>.</summary>
            public Vector3 Position { get; private set; }

            // Offset Finish took off the mesh (piece frame).
            private Vector3 center;

            public Piece(string name) : this(name, Quaternion.identity) { }

            /// <summary>
            /// A piece from a Blender export part (TASK 016): its mesh in the part's frame, volume from the closed mesh.
            /// </summary>
            public static Piece FromMesh(YardSourcePart part)
            {
                var piece = new Piece(part.Name, part.Frame);
                piece.Mesh.AppendMesh(part.Mesh, part.SubmeshToSlot, Matrix4x4.Rotate(piece.inverse));
                piece.Volume = MeshVolume.Of(part.Mesh);
                if (!(piece.Volume > 0f))
                    throw new InvalidOperationException($"YardPropsBuilder: '{part.Name}' encloses no volume ({piece.Volume}); the mesh is open or inside out.");
                return piece;
            }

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

            public void Cylinder(Vector3 position, Quaternion rotation, float radius, float length, int segments, int submesh, bool smooth)
            {
                Mesh.AddCylinder(Local(position, rotation), radius, length, segments, submesh, smooth);
                Volume += Mathf.PI * radius * radius * length;
            }

            /// <summary>Centres the mesh on its bounds once; later calls return the same pose.</summary>
            public void Finish(out Vector3 position, out Quaternion rotation)
            {
                if (!finished)
                {
                    center = Mesh.Bounds.center;
                    Mesh.Translate(-center);
                    Position = Rotation * center;
                    finished = true;
                }
                position = Position;
                rotation = Rotation;
            }

            /// <summary>Moves the mesh exactly like <paramref name="basis"/> (a dent stage of it) and takes its pose.</summary>
            public void FinishLike(Piece basis)
            {
                if (finished) throw new InvalidOperationException($"YardPropsBuilder: '{Name}' is already placed.");
                if (Rotation != basis.Rotation) throw new InvalidOperationException($"YardPropsBuilder: '{Name}' has another frame than '{basis.Name}'.");
                basis.Finish(out _, out _);
                center = basis.center;
                Mesh.Translate(-center);
                Position = basis.Position;
                finished = true;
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
