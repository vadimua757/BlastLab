using System;
using System.Collections.Generic;
using BlastLab.Presentation;
using BlastLab.Simulation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlastLab.Editor
{
    /// <summary>
    /// BlastLab ▸ Build Splinter Assets (TASK 015): everything wood needs for splinters and chips, made in the Editor
    /// without third-party assets or new textures — two tiny splinter meshes (thin tapered prisms, 8 and 12 triangles),
    /// the splinter particle material (URP Particles/Simple Lit, opaque, GPU instancing, the Wood092 colour map the crate
    /// already uses), the wood chip set (3 small chips knocked off by strong hits), the splinter emitter template
    /// (<see cref="SplinterBurstView.TemplatePath"/>) and the Wood entry of MaterialKindSettings (splinters + chip set).
    /// It also re-saves DestructionSettings and VfxSettings so fields added in code are written with their defaults.
    /// Other material kinds get no splinters in v1. Repeatable: assets are updated in place and keep their GUIDs.
    /// Then run BlastLab ▸ Set Up Splinter Bursts to wire the template into the Sandbox scene.
    /// Headless: <c>-executeMethod BlastLab.Editor.SplinterAssetsBuilder.BuildAll</c>.
    /// </summary>
    public static class SplinterAssetsBuilder
    {
        public const string MeshDir = "Assets/_BlastLab/Art/Meshes/Splinters";
        public const string SplinterMeshAPath = MeshDir + "/Splinter_A.asset";
        public const string SplinterMeshBPath = MeshDir + "/Splinter_B.asset";
        public const string MaterialDir = "Assets/_BlastLab/Art/Materials/VFX";
        public const string SplinterMaterialPath = MaterialDir + "/Splinter_Wood.mat";
        public const string WoodChipsPath = "Assets/_BlastLab/ScriptableObjects/Fracture/Chips_Wood.asset";
        public const string WoodTexturePath = "Assets/_BlastLab/Art/Textures/Wood092/Wood092_Color.jpg";
        public const string WoodChipMaterialPath = "Assets/_BlastLab/Art/Materials/Items/Wood_Crate.mat";

        /// <summary>Smallest collider side of a chip (thinner chips tunnel through the ground).</summary>
        public const float MinChipCollider = 0.04f;

        // Splinter meshes are 1 unit long (the particle start size is the splinter's length in metres); their UVs cover
        // a strip this many texture units long, about the grain of a few centimetres of board.
        private const float SplinterUvLength = 0.06f;

        // Wood splinter look (game numbers for the look; see SplinterLook).
        public const int BreakBase = 20;
        public const float BreakPerCubicMetre = 30f;
        public const int BreakMax = 120;
        public const int HitMin = 6;
        public const int HitMax = 30;
        public static readonly Vector2 Size = new Vector2(0.04f, 0.1f);
        public const float Lifetime = 1.5f;
        public const float Speed = 3f;
        public const int MaxLive = 150;

        [MenuItem("BlastLab/Build Splinter Assets")]
        public static void BuildAll()
        {
            OffscreenRender.EnsureFolder(MeshDir);
            OffscreenRender.EnsureFolder(MaterialDir);

            var meshA = SaveMesh(SplinterMeshAPath, SplinterA());
            var meshB = SaveMesh(SplinterMeshBPath, SplinterB());
            var material = BuildSplinterMaterial();
            var chips = BuildWoodChips();
            BuildEmitterTemplate(new[] { meshA, meshB }, material);
            UpdateWoodKind(new[] { meshA, meshB }, material, chips);
            ResaveSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("BlastLab: splinter assets built.");
        }

        // ---------- Meshes ----------

        // Triangular sliver tapering to a third at the far end: 8 triangles.
        private static Mesh SplinterA()
        {
            var near = new[] { new Vector3(-0.13f, -0.04f, -0.5f), new Vector3(0.13f, -0.05f, -0.5f), new Vector3(0.02f, 0.06f, -0.5f) };
            var far = new[] { new Vector3(-0.04f, -0.02f, 0.5f), new Vector3(0.06f, -0.025f, 0.5f), new Vector3(0.015f, 0.02f, 0.5f) };
            return Prism("Splinter_A", near, far, SplinterUvLength);
        }

        // Flat, slightly twisted strip narrowing towards a cut end: 12 triangles.
        private static Mesh SplinterB()
        {
            var near = new[]
            {
                new Vector3(-0.16f, -0.03f, -0.5f), new Vector3(0.16f, -0.022f, -0.5f),
                new Vector3(0.16f, 0.03f, -0.5f), new Vector3(-0.16f, 0.022f, -0.5f),
            };
            var far = new[]
            {
                new Vector3(-0.03f, -0.01f, 0.4f), new Vector3(0.07f, -0.02f, 0.5f),
                new Vector3(0.07f, 0.01f, 0.5f), new Vector3(-0.03f, 0.02f, 0.4f),
            };
            return Prism("Splinter_B", near, far, SplinterUvLength);
        }

        /// <summary>
        /// A closed prism between two rings of the same point count (flat-shaded, both ends capped), centred on its bounds.
        /// UVs are box-mapped by face direction and scaled by <paramref name="uvPerUnit"/> (1 = texture units in metres).
        /// </summary>
        public static Mesh Prism(string name, Vector3[] near, Vector3[] far, float uvPerUnit)
        {
            var center = Vector3.zero;
            foreach (var p in near) center += p;
            foreach (var p in far) center += p;
            center /= near.Length + far.Length;

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var n = near.Length;
            for (var i = 0; i < n; i++)
            {
                var j = (i + 1) % n;
                AddFace(new[] { near[i], near[j], far[j], far[i] }, center, uvPerUnit, vertices, normals, uvs, triangles);
            }
            var nearCap = new Vector3[n];
            var farCap = new Vector3[n];
            for (var i = 0; i < n; i++)
            {
                nearCap[i] = near[n - 1 - i];
                farCap[i] = far[i];
            }
            AddFace(nearCap, center, uvPerUnit, vertices, normals, uvs, triangles);
            AddFace(farCap, center, uvPerUnit, vertices, normals, uvs, triangles);

            var mesh = new Mesh { name = name };
            for (var i = 0; i < vertices.Count; i++) vertices[i] -= center;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(false);
            return mesh;
        }

        // One flat polygon (a fan), turned to face away from the centre.
        private static void AddFace(Vector3[] points, Vector3 center, float uvPerUnit, List<Vector3> vertices,
            List<Vector3> normals, List<Vector2> uvs, List<int> triangles)
        {
            var normal = Vector3.zero;
            for (var k = 1; k < points.Length - 1; k++) normal += Vector3.Cross(points[k] - points[0], points[k + 1] - points[0]);
            var faceCenter = Vector3.zero;
            foreach (var p in points) faceCenter += p;
            faceCenter /= points.Length;
            var outward = Vector3.Dot(normal, faceCenter - center) >= 0f;
            normal = (outward ? normal : -normal).normalized;

            // Box mapping: project on the plane of the dominant axis, grain (z) along u where possible.
            var a = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            var start = vertices.Count;
            foreach (var p in points)
            {
                Vector2 uv;
                if (a.z >= a.x && a.z >= a.y) uv = new Vector2(p.x, p.y);
                else if (a.y >= a.x) uv = new Vector2(p.z, p.x);
                else uv = new Vector2(p.z, p.y);
                vertices.Add(p);
                normals.Add(normal);
                uvs.Add(uv * uvPerUnit);
            }
            // Unity front faces: Cross(b - a, c - a) points along the outward normal for (a, b, c).
            for (var k = 1; k < points.Length - 1; k++)
            {
                triangles.Add(start);
                if (outward)
                {
                    triangles.Add(start + k);
                    triangles.Add(start + k + 1);
                }
                else
                {
                    triangles.Add(start + k + 1);
                    triangles.Add(start + k);
                }
            }
        }

        private static Mesh SaveMesh(string path, Mesh mesh)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            existing.Clear();
            existing.name = mesh.name;
            existing.SetVertices(mesh.vertices);
            existing.SetNormals(mesh.normals);
            existing.SetUVs(0, mesh.uv);
            existing.SetTriangles(mesh.triangles, 0);
            existing.RecalculateBounds();
            existing.RecalculateTangents();
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(mesh);
            return existing;
        }

        // ---------- Material ----------

        // URP Particles/Simple Lit, opaque, back faces culled, no shadows received, GPU instancing on. The wood colour map
        // is the one the crate uses, so no new texture memory.
        private static Material BuildSplinterMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Simple Lit");
            if (shader == null) throw new InvalidOperationException("URP Particles/Simple Lit shader not found.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(SplinterMaterialPath);
            var created = material == null;
            if (created) material = new Material(shader) { name = "Splinter_Wood" };
            else material.shader = shader;

            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(WoodTexturePath);
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", Vector2.one);
            material.SetColor("_BaseColor", new Color(1f, 0.93f, 0.82f, 1f)); // fresh, paler inside wood
            material.SetFloat("_Smoothness", 0.15f);
            material.SetColor("_SpecColor", new Color(0.1f, 0.1f, 0.1f, 1f));

            material.SetFloat("_Surface", 0f); // Opaque
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_AlphaClip", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.One);
            material.SetFloat("_DstBlend", (float)BlendMode.Zero);
            material.SetFloat("_ZWrite", 1f);
            material.SetFloat("_Cull", (float)CullMode.Back);
            material.SetFloat("_ReceiveShadows", 0f);
            material.SetFloat("_SoftParticlesEnabled", 0f);
            material.SetFloat("_CameraFadingEnabled", 0f);
            material.SetFloat("_DistortionEnabled", 0f);
            material.SetFloat("_FlipbookBlending", 0f);
            material.SetFloat("_ColorMode", 0f); // multiply by the particle colour
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.DisableKeyword("_SOFTPARTICLES_ON");
            material.DisableKeyword("_FADING_ON");
            material.DisableKeyword("_DISTORTION_ON");
            material.DisableKeyword("_FLIPBOOKBLENDING_ON");
            material.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            material.SetOverrideTag("RenderType", "Opaque");
            material.renderQueue = (int)RenderQueue.Geometry;
            material.enableInstancing = true;

            if (created) AssetDatabase.CreateAsset(material, SplinterMaterialPath);
            else EditorUtility.SetDirty(material);
            return material;
        }

        // ---------- Chips ----------

        private struct ChipShape
        {
            public string Name;
            public Vector3 Size;      // length (z), width (x), thickness (y) in metres
            public float SlantNear;   // how far the near end's top edge is cut back (m)
            public float SlantFar;
        }

        // Three chips 0.06–0.15 m: a long sliver, a flat flake and a short chunk. Ends are cut at an angle.
        private static readonly ChipShape[] Chips =
        {
            new ChipShape { Name = "Chip_Wood_Sliver", Size = new Vector3(0.035f, 0.025f, 0.15f), SlantNear = 0.03f, SlantFar = 0.04f },
            new ChipShape { Name = "Chip_Wood_Flake", Size = new Vector3(0.05f, 0.03f, 0.1f), SlantNear = 0.02f, SlantFar = -0.025f },
            new ChipShape { Name = "Chip_Wood_Chunk", Size = new Vector3(0.045f, 0.035f, 0.06f), SlantNear = 0.012f, SlantFar = 0.015f },
        };

        private static Mesh ChipMesh(ChipShape shape)
        {
            var hx = shape.Size.x * 0.5f;
            var hy = shape.Size.y * 0.5f;
            var hz = shape.Size.z * 0.5f;
            // Top edges of each end moved along z: an angled break instead of a sawn end.
            var near = new[]
            {
                new Vector3(-hx, -hy, -hz), new Vector3(hx, -hy, -hz),
                new Vector3(hx * 0.85f, hy, -hz + shape.SlantNear), new Vector3(-hx, hy, -hz + shape.SlantNear),
            };
            var far = new[]
            {
                new Vector3(-hx * 0.9f, -hy, hz - Mathf.Max(0f, -shape.SlantFar)), new Vector3(hx, -hy, hz - Mathf.Max(0f, -shape.SlantFar)),
                new Vector3(hx * 0.85f, hy, hz - Mathf.Max(0f, shape.SlantFar)), new Vector3(-hx, hy, hz - Mathf.Max(0f, shape.SlantFar)),
            };
            return Prism(shape.Name, near, far, 1f);
        }

        // Replaces the geometry of target with source's (keeps target's asset identity).
        private static void CopyMesh(Mesh source, Mesh target)
        {
            target.Clear();
            target.indexFormat = source.indexFormat;
            target.vertices = source.vertices;
            target.normals = source.normals;
            target.tangents = source.tangents;
            target.uv = source.uv;
            target.colors = source.colors;
            target.subMeshCount = source.subMeshCount;
            for (var sub = 0; sub < source.subMeshCount; sub++) target.SetTriangles(source.GetTriangles(sub), sub);
            target.RecalculateBounds();
        }

        private static FractureSet BuildWoodChips()
        {
            var set = AssetDatabase.LoadAssetAtPath<FractureSet>(WoodChipsPath);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<FractureSet>();
                set.name = "Chips_Wood";
                AssetDatabase.CreateAsset(set, WoodChipsPath);
            }
            // Meshes already in the asset are rebuilt in place (same sub-asset, same fileID), extra ones removed.
            var existing = new Dictionary<string, Mesh>();
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(WoodChipsPath))
                if (sub is Mesh old) existing[old.name] = old;

            var material = AssetDatabase.LoadAssetAtPath<Material>(WoodChipMaterialPath);
            var fragments = new FractureSet.Fragment[Chips.Length];
            for (var i = 0; i < Chips.Length; i++)
            {
                var mesh = ChipMesh(Chips[i]);
                if (existing.TryGetValue(mesh.name, out var kept))
                {
                    existing.Remove(mesh.name);
                    CopyMesh(mesh, kept);
                    UnityEngine.Object.DestroyImmediate(mesh);
                    mesh = kept;
                    EditorUtility.SetDirty(mesh);
                }
                else AssetDatabase.AddObjectToAsset(mesh, set);
                var size = mesh.bounds.size;
                fragments[i] = new FractureSet.Fragment
                {
                    mesh = mesh,
                    materials = new[] { material },  // fallback; in game chips use the broken object's own material
                    localPosition = Vector3.zero,
                    localRotation = Quaternion.identity,
                    localScale = Vector3.one,
                    colliderCenter = mesh.bounds.center,
                    colliderSize = Vector3.Max(size, Vector3.one * MinChipCollider),
                    volume = size.x * size.y * size.z * 0.8f,
                };
            }
            foreach (var stale in existing.Values) UnityEngine.Object.DestroyImmediate(stale, true);
            set.SetFragments(fragments);
            set.SetVariants(null);
            EditorUtility.SetDirty(set);
            return set;
        }

        // ---------- Emitter template ----------

        // What the template owns (SplinterBurstView sets the rest at runtime): gravity and drag, size to 0 at the end,
        // random 3D start rotation and tumbling, wood colour range, mesh render mode with GPU instancing.
        private static void BuildEmitterTemplate(Mesh[] meshes, Material material)
        {
            var go = new GameObject("SplinterEmitter");
            try
            {
                var system = go.AddComponent<ParticleSystem>();
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                var main = system.main;
                main.duration = 1f;
                main.loop = true;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Local;
                main.maxParticles = MaxLive;
                main.startLifetime = new ParticleSystem.MinMaxCurve(Lifetime * 0.7f, Lifetime);
                main.startSpeed = 1f;
                main.startSize = new ParticleSystem.MinMaxCurve(Size.x, Size.y);
                main.startRotation3D = true;
                main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.97f, 0.9f, 1f), new Color(0.82f, 0.68f, 0.52f, 1f));
                main.gravityModifier = 1.1f;
                main.cullingMode = ParticleSystemCullingMode.Automatic;

                var emission = system.emission;
                emission.enabled = false;

                var shape = system.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = Vector3.one;

                var rotation = system.rotationOverLifetime;
                rotation.enabled = true;
                rotation.separateAxes = true;
                rotation.x = new ParticleSystem.MinMaxCurve(-9f, 9f);
                rotation.y = new ParticleSystem.MinMaxCurve(-9f, 9f);
                rotation.z = new ParticleSystem.MinMaxCurve(-9f, 9f);

                var sizeOverLifetime = system.sizeOverLifetime;
                sizeOverLifetime.enabled = true;
                sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f,
                    new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.65f, 1f), new Keyframe(1f, 0f)));

                // A little air drag: the puff slows down instead of flying off like pellets.
                var limit = system.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.limit = 100f;
                limit.dampen = 0f;
                limit.drag = 1.2f;
                limit.multiplyDragByParticleSize = false;
                limit.multiplyDragByParticleVelocity = false;

                var collision = system.collision;
                collision.enabled = false;

                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.SetMeshes(meshes);
                renderer.sharedMaterial = material;
                renderer.alignment = ParticleSystemRenderSpace.World;
                renderer.enableGPUInstancing = true;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.sortMode = ParticleSystemSortMode.None;

                PrefabUtility.SaveAsPrefabAsset(go, SplinterBurstView.TemplatePath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ---------- Settings ----------

        private static void UpdateWoodKind(Mesh[] meshes, Material material, FractureSet chips)
        {
            var settings = AssetDatabase.LoadAssetAtPath<MaterialKindSettings>(CatalogValidator.MaterialKindSettingsPath);
            if (settings == null) throw new InvalidOperationException($"MaterialKindSettings not found at {CatalogValidator.MaterialKindSettingsPath}.");

            var so = new SerializedObject(settings);
            var kinds = so.FindProperty("kinds");
            SerializedProperty entry = null;
            for (var i = 0; i < kinds.arraySize; i++)
            {
                var element = kinds.GetArrayElementAtIndex(i);
                if (element.FindPropertyRelative("kind").intValue == (int)MaterialKind.Wood) { entry = element; break; }
            }
            if (entry == null) throw new InvalidOperationException("MaterialKindSettings has no Wood entry.");

            var look = entry.FindPropertyRelative("splinters");
            var meshList = look.FindPropertyRelative("meshes");
            meshList.arraySize = meshes.Length;
            for (var i = 0; i < meshes.Length; i++) meshList.GetArrayElementAtIndex(i).objectReferenceValue = meshes[i];
            look.FindPropertyRelative("material").objectReferenceValue = material;
            look.FindPropertyRelative("breakBase").intValue = BreakBase;
            look.FindPropertyRelative("breakPerCubicMetre").floatValue = BreakPerCubicMetre;
            look.FindPropertyRelative("breakMax").intValue = BreakMax;
            look.FindPropertyRelative("hitMin").intValue = HitMin;
            look.FindPropertyRelative("hitMax").intValue = HitMax;
            look.FindPropertyRelative("size").vector2Value = Size;
            look.FindPropertyRelative("lifetime").floatValue = Lifetime;
            look.FindPropertyRelative("speed").floatValue = Speed;
            look.FindPropertyRelative("maxLive").intValue = MaxLive;
            entry.FindPropertyRelative("chipSet").objectReferenceValue = chips;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
        }

        // Fields added in code (TASK 014b impacts, TASK 015 pieces/chips/splinters) are only written to the .asset files
        // when the asset is saved again; the values stay the code defaults unless someone tuned them.
        private static void ResaveSettings()
        {
            var destruction = AssetDatabase.LoadAssetAtPath<DestructionSettings>(YardBudgets.DestructionSettingsPath);
            if (destruction != null) EditorUtility.SetDirty(destruction);
            var vfx = AssetDatabase.LoadAssetAtPath<VfxSettings>(CatalogValidator.VfxSettingsPath);
            if (vfx != null) EditorUtility.SetDirty(vfx);
        }
    }
}
