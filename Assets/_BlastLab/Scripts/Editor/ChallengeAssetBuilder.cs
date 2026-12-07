using System.Collections.Generic;
using System.IO;
using BlastLab.Domain;
using BlastLab.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlastLab.Editor
{
    /// <summary>
    /// Creates the challenge assets that are missing: <see cref="ChallengeSettings"/>, the four levels, the
    /// level catalog and the target marker (ring mesh, unlit accent material, prefab). Existing assets are never
    /// overwritten, so levels polished by hand survive. Headless: -executeMethod BlastLab.Editor.ChallengeAssetBuilder.EnsureAssets
    /// </summary>
    public static class ChallengeAssetBuilder
    {
        public const string ChallengeDir = "Assets/_BlastLab/ScriptableObjects/Challenges";
        public const string CatalogPath = ChallengeDir + "/ChallengeCatalog.asset";
        public const string SettingsPath = ChallengeDir + "/ChallengeSettings.asset";
        public const string MarkerPrefabPath = "Assets/_BlastLab/Prefabs/Challenge/TargetMarker.prefab";
        public const string MarkerMaterialPath = "Assets/_BlastLab/Art/Materials/TargetMarker.mat";
        public const string MarkerMeshPath = "Assets/_BlastLab/Art/Meshes/TargetRing.asset";

        private const string ChargeDir = ObjectAuthoring.CatalogDir;
        private const string UnlitShader = "Universal Render Pipeline/Unlit";
        private const int IgnoreRaycastLayer = 2;
        private const float RingInner = 0.26f;
        private const float RingOuter = 0.4f;
        private const int RingSegments = 32;

        // Accent orange of the UI theme, so the marker reads as part of the game's UI.
        private static readonly Color MarkerColor = new Color(0.949f, 0.549f, 0.149f, 1f);

        private const string Cube = "block_cube";
        private const string Brick = "block_brick";
        private const string Plank = "block_plank";
        private const string Box = "prop_cardboard_box";
        private const string Pillar = "block_pillar";
        private const string Slab = "block_slab";

        [MenuItem("BlastLab/Challenges/Create Missing Assets")]
        public static void EnsureAssets()
        {
            EnsureFolder(ChallengeDir);
            EnsureSettings();
            var levels = EnsureLevels();
            EnsureCatalog(levels);
            EnsureMarker();
            AssetDatabase.SaveAssets();
        }

        /// <summary>The levels in play order (created when missing).</summary>
        public static IReadOnlyList<string> LevelIds { get; } = new[]
        {
            "challenge_01_tower", "challenge_02_wall", "challenge_03_two_towers", "challenge_04_card_house"
        };

        public static string LevelPath(string id) => $"{ChallengeDir}/{id}.asset";

        private static void EnsureSettings()
        {
            if (AssetDatabase.LoadAssetAtPath<ChallengeSettings>(SettingsPath) != null) return;
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ChallengeSettings>(), SettingsPath);
        }

        private static List<ChallengeConfig> EnsureLevels()
        {
            var levels = new List<ChallengeConfig>();
            foreach (var id in LevelIds)
            {
                var path = LevelPath(id);
                var level = AssetDatabase.LoadAssetAtPath<ChallengeConfig>(path);
                if (level == null)
                {
                    level = BuildLevel(id);
                    AssetDatabase.CreateAsset(level, path);
                }
                levels.Add(level);
            }
            return levels;
        }

        private static void EnsureCatalog(List<ChallengeConfig> levels)
        {
            if (AssetDatabase.LoadAssetAtPath<ChallengeCatalogConfig>(CatalogPath) != null) return;
            var catalog = ScriptableObject.CreateInstance<ChallengeCatalogConfig>();
            catalog.EditorSetLevels(levels);
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }

        // ------------------------------------------------------------ Level layouts (cells; 1 cell = 0.5 units)
        // The shipped levels as balanced by hand (ChallengeBalanceTests holds their 3-star solutions). Only used to
        // re-create a level asset that is missing; ChallengeAssetTests checks these match the assets, so update both.

        /// <summary>A new, unsaved level with the shipped data of <paramref name="id"/> (one of <see cref="LevelIds"/>).</summary>
        public static ChallengeConfig BuildLevel(string id)
        {
            var level = ScriptableObject.CreateInstance<ChallengeConfig>();
            level.name = id;
            Fill(level, id);
            return level;
        }

        private static void Fill(ChallengeConfig level, string id)
        {
            var objects = new List<ChallengeObjectEntry>();
            switch (id)
            {
                case "challenge_01_tower":
                    // Three barrels; the top one is the target. A gas canister beside the base is enough.
                    Add(objects, Cube, 0, 0, 0);
                    Add(objects, Cube, 0, 2, 0);
                    Add(objects, Cube, 0, 4, 0, target: true);
                    level.EditorSetup(id, "Tower", objects, 3, 1f, 2, 1,
                        Charges("charge_dynamite", "charge_dynamite_bundle", "charge_gas_canister"));
                    break;

                case "challenge_02_wall":
                    // A crate wall, 6 wide and 3 high; the 4 middle crates of the top row are targets, 3 must break.
                    Add(objects, Brick, -6, 0, 0);
                    Add(objects, Brick, -4, 0, 0);
                    Add(objects, Brick, -2, 0, 0);
                    Add(objects, Brick, 0, 0, 0);
                    Add(objects, Brick, 2, 0, 0);
                    Add(objects, Brick, 4, 0, 0);
                    Add(objects, Brick, -6, 1, 0);
                    Add(objects, Brick, -4, 1, 0);
                    Add(objects, Brick, -2, 1, 0);
                    Add(objects, Brick, 0, 1, 0);
                    Add(objects, Brick, 2, 1, 0);
                    Add(objects, Brick, 4, 1, 0);
                    Add(objects, Brick, -6, 2, 0);
                    Add(objects, Brick, -4, 2, 0, target: true);
                    Add(objects, Brick, -2, 2, 0, target: true);
                    Add(objects, Brick, 0, 2, 0, target: true);
                    Add(objects, Brick, 2, 2, 0, target: true);
                    Add(objects, Brick, 4, 2, 0);
                    level.EditorSetup(id, "Wall", objects, 3, 0.75f, 2, 1,
                        Charges("charge_dynamite_bundle", "charge_gas_canister", "charge_tnt_crate"));
                    break;

                case "challenge_03_two_towers":
                    // A barrel stack (left) and a concrete watchtower (right) too far apart for one charge.
                    Add(objects, Cube, -10, 0, 0);
                    Add(objects, Cube, -10, 2, 0);
                    Add(objects, Cube, -10, 4, 0, target: true);
                    Add(objects, Cube, -8, 0, 0);
                    Add(objects, Cube, -8, 2, 0, target: true);
                    Add(objects, Pillar, 5, 0, 0);
                    Add(objects, Pillar, 8, 0, 0);
                    Add(objects, Pillar, 5, 0, 3);
                    Add(objects, Pillar, 8, 0, 3);
                    Add(objects, Slab, 5, 4, 0);
                    Add(objects, Cube, 5, 5, 2, target: true);
                    Add(objects, Cube, 7, 5, 0, target: true);
                    level.EditorSetup(id, "Two Towers", objects, 4, 1f, 3, 2,
                        Charges("charge_dynamite", "charge_gas_canister", "charge_tnt_crate"));
                    break;

                case "challenge_04_card_house":
                    // Boxes and planks stacked like a house of cards; 66 % of the 6 targets must break.
                    Add(objects, Box, -7, 0, 0);
                    Add(objects, Box, -7, 0, 1);
                    Add(objects, Box, -4, 0, 0);
                    Add(objects, Box, -4, 0, 1);
                    Add(objects, Box, -2, 0, 0);
                    Add(objects, Box, -2, 0, 1);
                    Add(objects, Box, 1, 0, 0);
                    Add(objects, Box, 1, 0, 1);
                    Add(objects, Box, 3, 0, 0);
                    Add(objects, Box, 3, 0, 1);
                    Add(objects, Box, 6, 0, 0);
                    Add(objects, Box, 6, 0, 1);
                    Add(objects, Plank, -7, 1, 0);
                    Add(objects, Plank, -2, 1, 0);
                    Add(objects, Plank, 3, 1, 0);
                    Add(objects, Box, -7, 2, 0, target: true);
                    Add(objects, Box, -4, 2, 0);
                    Add(objects, Box, -4, 2, 1);
                    Add(objects, Box, -2, 2, 0);
                    Add(objects, Box, -2, 2, 1);
                    Add(objects, Box, 1, 2, 0);
                    Add(objects, Box, 1, 2, 1);
                    Add(objects, Box, 3, 2, 0);
                    Add(objects, Box, 3, 2, 1);
                    Add(objects, Box, 6, 2, 1, target: true);
                    Add(objects, Plank, -5, 3, 0);
                    Add(objects, Plank, 1, 3, 0);
                    Add(objects, Box, -5, 4, 0, target: true);
                    Add(objects, Box, -2, 4, 0);
                    Add(objects, Box, -2, 4, 1);
                    Add(objects, Box, 1, 4, 0);
                    Add(objects, Box, 1, 4, 1);
                    Add(objects, Box, 4, 4, 1, target: true);
                    Add(objects, Plank, -2, 5, 0);
                    Add(objects, Box, -2, 6, 0, target: true);
                    Add(objects, Box, 1, 6, 1, target: true);
                    level.EditorSetup(id, "Card House", objects, 5, 0.66f, 3, 2,
                        Charges("charge_dynamite", "charge_dynamite_bundle"));
                    break;

                default:
                    throw new System.ArgumentException($"No layout for '{id}'.");
            }
        }

        private static void Add(List<ChallengeObjectEntry> objects, string objectId, int x, int y, int z, bool target = false) =>
            objects.Add(new ChallengeObjectEntry(objectId, new Vector3Int(x, y, z), GridRotation.Deg0, target));

        private static List<SandboxObjectConfig> Charges(params string[] ids)
        {
            var charges = new List<SandboxObjectConfig>();
            foreach (var id in ids)
            {
                var config = AssetDatabase.LoadAssetAtPath<SandboxObjectConfig>($"{ChargeDir}/{id}.asset");
                if (config == null) throw new FileNotFoundException($"Charge config '{id}' not found in {ChargeDir}.");
                charges.Add(config);
            }
            return charges;
        }

        // ------------------------------------------------------------ Target marker

        private static void EnsureMarker()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(MarkerPrefabPath) != null) return;
            EnsureFolder(Path.GetDirectoryName(MarkerPrefabPath).Replace('\\', '/'));

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MarkerMeshPath);
            if (mesh == null)
            {
                mesh = BuildRingMesh();
                AssetDatabase.CreateAsset(mesh, MarkerMeshPath);
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(MarkerMaterialPath);
            if (material == null)
            {
                var shader = Shader.Find(UnlitShader);
                if (shader == null) throw new System.InvalidOperationException($"Shader '{UnlitShader}' not found.");
                material = new Material(shader) { name = "TargetMarker", enableInstancing = true };
                material.SetColor("_BaseColor", MarkerColor);
                material.SetFloat("_Cull", (float)CullMode.Off); // seen from below too
                AssetDatabase.CreateAsset(material, MarkerMaterialPath);
            }

            var go = new GameObject("TargetMarker") { layer = IgnoreRaycastLayer };
            try
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                PrefabUtility.SaveAsPrefabAsset(go, MarkerPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>Flat ring in the XZ plane around the origin (64 triangles).</summary>
        private static Mesh BuildRingMesh()
        {
            var vertices = new Vector3[RingSegments * 2];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[RingSegments * 6];
            for (var i = 0; i < RingSegments; i++)
            {
                var angle = i * Mathf.PI * 2f / RingSegments;
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[i * 2] = dir * RingInner;
                vertices[i * 2 + 1] = dir * RingOuter;
                normals[i * 2] = Vector3.up;
                normals[i * 2 + 1] = Vector3.up;

                var next = (i + 1) % RingSegments;
                var t = i * 6;
                // Clockwise seen from above = front face up (Unity).
                triangles[t] = i * 2;
                triangles[t + 1] = next * 2;
                triangles[t + 2] = i * 2 + 1;
                triangles[t + 3] = i * 2 + 1;
                triangles[t + 4] = next * 2;
                triangles[t + 5] = next * 2 + 1;
            }
            var mesh = new Mesh { name = "TargetRing", vertices = vertices, normals = normals, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
