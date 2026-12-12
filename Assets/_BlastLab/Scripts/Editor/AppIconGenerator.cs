using System;
using System.Collections.Generic;
using BlastLab.Presentation;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace BlastLab.Editor
{
    /// <summary>
    /// BlastLab ▸ Generate App Icon: renders the icon motif (the Wooden Crate prefab with an abstract glowing charge orb
    /// on top — no realistic explosives, no text) in a hidden preview scene, draws a quarry-and-accent background,
    /// writes every icon layer into <see cref="Dir"/> and assigns them in Player Settings:
    /// Android Adaptive (background + foreground, motif inside the 66 dp safe zone) and Standalone.
    /// Android Round/Legacy kinds are obsolete in this Unity version (minSdk 26: every launcher uses the adaptive icon),
    /// so there are no separate round/legacy files.
    /// Only the icon slots of ProjectSettings change. Needs a GPU (no -nographics).
    /// Headless: -executeMethod BlastLab.Editor.AppIconGenerator.Generate
    /// </summary>
    public static class AppIconGenerator
    {
        public const string Dir = "Assets/_BlastLab/Art/AppIcon";
        /// <summary>1024, full-bleed square (store listing / source for other sizes).</summary>
        public const string MasterPath = Dir + "/AppIcon_Master.png";
        /// <summary>1024, rounded square on transparent corners (Windows/macOS/Linux player icon).</summary>
        public const string StandalonePath = Dir + "/AppIcon_Standalone.png";
        public const string AdaptiveBackgroundPath = Dir + "/AppIcon_AdaptiveBackground.png";
        public const string AdaptiveForegroundPath = Dir + "/AppIcon_AdaptiveForeground.png";
        /// <summary>Android 13 themed icon layer. Player Settings have no slot for it; <see cref="AndroidMonochromeIconPostprocessor"/> adds it to the Gradle project.</summary>
        public const string MonochromePath = Dir + "/AppIcon_Monochrome.png";

        public const int MasterSize = 1024;
        /// <summary>Adaptive layers: 108 dp at xxxhdpi (4x) = 432 px.</summary>
        public const int AdaptiveSize = 432;
        /// <summary>Android's safe zone: a 66 dp circle in the 108 dp layer = radius 0.3056 of the layer.</summary>
        public const float SafeZoneRadius = 66f / 108f * 0.5f;

        private const int RenderSize = 2048;           // rendered, then box-filtered down to the motif image
        private const float MotifImageRadius = 0.47f;   // motif's enclosing circle in the motif image (fraction of side)
        private const float AdaptiveMotifRadius = 0.285f; // a little inside the safe zone
        private const float MasterMotifRadius = 0.40f;
        private const float SquareInset = 0.04f;        // transparent margin around the standalone rounded square
        private const float CornerRadius = 0.2f;        // of the rounded square's side

        private const string CrateId = "block_brick";
        private const float OrbRadius = 0.27f;          // metres; the crate is 1 x 0.5 x 0.5 m

        [MenuItem("BlastLab/Generate App Icon")]
        public static void Generate()
        {
            OffscreenRender.EnsureFolder(Dir);
            var motif = RenderMotif(); // premultiplied, MasterSize², motif inside a circle of MotifImageRadius

            var background = Background(AdaptiveSize);
            var foreground = Motif(motif, AdaptiveSize, AdaptiveMotifRadius);
            Save(AdaptiveBackgroundPath, background, AdaptiveSize, false);
            Save(AdaptiveForegroundPath, foreground, AdaptiveSize, true);
            Save(MonochromePath, Monochrome(foreground), AdaptiveSize, true);

            Save(MasterPath, Composite(MasterSize, motif, MasterMotifRadius, null), MasterSize, false);
            Save(StandalonePath, Composite(MasterSize, motif, MasterMotifRadius, RoundedSquare), MasterSize, true);

            AssignPlayerSettings();
            AssetDatabase.SaveAssets();
            Debug.Log($"BlastLab: app icon generated in {Dir} and assigned in Player Settings.");
        }

        // ---------------------------------------------------------------- Player Settings

        /// <summary>Assigns the icon textures to every Android adaptive slot (all densities) and every Standalone size.</summary>
        public static void AssignPlayerSettings()
        {
            var android = NamedBuildTarget.Android;
            SetPlatformIcons(android, AndroidPlatformIconKind.Adaptive, Load(AdaptiveBackgroundPath), Load(AdaptiveForegroundPath));

            var standalone = NamedBuildTarget.Standalone;
            var sizes = PlayerSettings.GetIconSizes(standalone, IconKind.Application);
            var icons = new Texture2D[sizes.Length];
            for (var i = 0; i < icons.Length; i++) icons[i] = Load(StandalonePath);
            PlayerSettings.SetIcons(standalone, icons, IconKind.Application);
        }

        private static void SetPlatformIcons(NamedBuildTarget target, PlatformIconKind kind, params Texture2D[] layers)
        {
            var icons = PlayerSettings.GetPlatformIcons(target, kind);
            foreach (var icon in icons)
            {
                if (icon.maxLayerCount != layers.Length)
                    Debug.LogWarning($"BlastLab: {kind} icon {icon.width}px has {icon.maxLayerCount} layers, {layers.Length} given");
                icon.SetTextures(layers); // Adaptive: layer 0 = background, 1 = foreground
            }
            PlayerSettings.SetPlatformIcons(target, kind, icons);
        }

        private static Texture2D Load(string path) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>(path) ?? throw new InvalidOperationException($"Missing icon texture {path}");

        private static void Save(string path, Color[] premultiplied, int size, bool alpha)
        {
            OffscreenRender.SavePng(path, premultiplied, size, size, alpha);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            // Editor-only sources: Unity resizes them into the build's icon files; never used as runtime textures.
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = alpha;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = MasterSize;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        // ---------------------------------------------------------------- Layers

        /// <summary>The motif image scaled so its enclosing circle has <paramref name="radius"/> (fraction of side).</summary>
        private static Color[] Motif(Color[] motif, int size, float radius)
        {
            var side = Mathf.RoundToInt(size * radius / MotifImageRadius);
            if (side % 2 != size % 2) side++; // keep it exactly centred
            var scaled = OffscreenRender.Resample(motif, MasterSize, MasterSize, side, side);
            return OffscreenRender.Centered(scaled, side, size);
        }

        /// <summary>Background + motif, clipped by <paramref name="mask"/> (coverage 0..1 at u, v, pixel size) when set.</summary>
        private static Color[] Composite(int size, Color[] motif, float radius, Func<float, float, float, float> mask)
        {
            var image = Background(size);
            OffscreenRender.Over(image, Motif(motif, size, radius));
            if (mask == null) return image;
            var pixel = 1f / size;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                image[y * size + x] *= mask((x + 0.5f) / size, (y + 0.5f) / size, pixel);
            return image;
        }

        private static float RoundedSquare(float u, float v, float pixel)
        {
            var half = 0.5f - SquareInset;
            var r = CornerRadius * half * 2f;
            var qx = Mathf.Abs(u - 0.5f) - (half - r);
            var qy = Mathf.Abs(v - 0.5f) - (half - r);
            var outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            var d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
            return Mathf.Clamp01(0.5f - d / pixel);
        }

        /// <summary>
        /// Opaque background, premultiplied: dark sky gradient, a stepped quarry pit in the lower part and the theme's
        /// orange glow behind the motif. Full bleed (launchers mask it themselves).
        /// </summary>
        public static Color[] Background(int size)
        {
            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(UiKitSpriteGenerator.ThemePath);
            var accent = theme != null ? theme.Get(UiColorRole.Accent) : new Color(0.95f, 0.55f, 0.15f);
            var skyTop = new Color(0.10f, 0.12f, 0.16f);
            var skyLow = new Color(0.20f, 0.23f, 0.29f);
            var rockLight = new Color(0.30f, 0.27f, 0.25f);
            var rockDark = new Color(0.12f, 0.11f, 0.11f);
            var edgeColor = new Color(0.55f, 0.42f, 0.30f);

            var pixels = new Color[size * size];
            var pixel = 1f / size;
            for (var y = 0; y < size; y++)
            {
                var v = (y + 0.5f) / size; // 0 = bottom
                var sky = Color.Lerp(skyLow, skyTop, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, v)));
                for (var x = 0; x < size; x++)
                {
                    var u = (x + 0.5f) / size;
                    var color = sky;

                    // Quarry pit: three benches stepping down towards the middle (flat ledges, sloped walls), each
                    // nearer one darker, with a thin warm edge where the sun catches the ledge.
                    var d = Mathf.Abs(u - 0.5f);
                    for (var bench = 0; bench < 3; bench++)
                    {
                        var ledge = 0.44f - bench * 0.085f;
                        var top = ledge + Mathf.Max(0f, d - (0.16f + bench * 0.1f)) * 0.9f;
                        var cover = Mathf.Clamp01((top - v) / pixel + 0.5f);
                        var shade = Color.Lerp(rockLight, rockDark, bench / 2f);
                        var edge = Mathf.Clamp01(1f - Mathf.Abs(top - pixel * 2f - v) / (pixel * 1.5f + 0.004f));
                        shade = Color.Lerp(shade, edgeColor, edge * 0.6f);
                        color = Color.Lerp(color, shade, cover);
                    }

                    // Accent glow centred a little above the middle (behind the orb).
                    var gx = u - 0.5f;
                    var gy = v - 0.54f;
                    var glow = Mathf.Clamp01(1f - Mathf.Sqrt(gx * gx + gy * gy) / 0.42f);
                    color += accent * (glow * glow * 0.75f);

                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }
            return pixels;
        }

        /// <summary>
        /// Themed icon layer: white, alpha from the foreground's coverage times its brightness (so the crate's planks
        /// and the orb stay readable once the launcher tints it with one colour).
        /// </summary>
        private static Color[] Monochrome(Color[] foreground)
        {
            var result = new Color[foreground.Length];
            for (var i = 0; i < foreground.Length; i++)
            {
                var c = foreground[i];
                if (c.a <= 1e-4f) continue;
                var luminance = (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / c.a;
                var a = c.a * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(luminance * 1.6f));
                result[i] = new Color(a, a, a, a); // premultiplied white
            }
            return result;
        }

        // ---------------------------------------------------------------- Motif render

        /// <summary>
        /// Renders the crate + orb at <see cref="RenderSize"/> with a transparent background, framed so that the
        /// motif's silhouette fits a circle of <see cref="MotifImageRadius"/>, and box-filters it to MasterSize.
        /// </summary>
        private static Color[] RenderMotif()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(ObjectAuthoring.CatalogPath);
            SandboxObjectConfig crate = null;
            foreach (var config in catalog.Objects)
                if (config != null && config.Id == CrateId) crate = config;
            if (crate == null || crate.Prefab == null) throw new InvalidOperationException($"App icon: no prefab for {CrateId}");

            var scene = EditorSceneManager.NewPreviewScene();
            var temporary = new List<Object>();
            try
            {
                AddLight(scene, "Key", new Color(1f, 0.95f, 0.88f), 1.35f, Quaternion.Euler(40f, -35f, 0f));
                AddLight(scene, "Fill", new Color(0.70f, 0.78f, 0.95f), 0.45f, Quaternion.Euler(20f, 120f, 0f));
                AddLight(scene, "Rim", new Color(1f, 0.75f, 0.45f), 0.9f, Quaternion.Euler(25f, 170f, 0f));

                var motif = new GameObject("Motif");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(motif, scene);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(crate.Prefab, scene);
                instance.transform.SetParent(motif.transform, false);
                var crateBounds = Bounds(instance);
                instance.transform.position -= new Vector3(crateBounds.center.x, crateBounds.min.y, crateBounds.center.z);
                crateBounds = Bounds(instance);

                // Abstract charge: a glowing orb resting on the crate lid, a little to the right.
                var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(orb.GetComponent<Collider>());
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(orb, scene);
                orb.transform.SetParent(motif.transform, false);
                orb.transform.localScale = Vector3.one * (OrbRadius * 2f);
                orb.transform.localPosition = new Vector3(0.18f, crateBounds.max.y + OrbRadius * 0.92f, 0f);
                var core = OrbMaterial();
                temporary.Add(core);
                orb.GetComponent<MeshRenderer>().sharedMaterial = core;

                // A dark band round the orb's equator, slightly tilted: reads as a game "charge", not a ball or a sun.
                var band = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(band.GetComponent<Collider>());
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(band, scene);
                band.transform.SetParent(orb.transform, false);
                band.transform.localScale = new Vector3(1.06f, 0.22f, 1.06f);
                band.transform.localRotation = Quaternion.Euler(0f, 0f, -14f);
                var bandMaterial = BandMaterial();
                temporary.Add(bandMaterial);
                band.GetComponent<MeshRenderer>().sharedMaterial = bandMaterial;

                motif.transform.rotation = Quaternion.Euler(0f, -30f, 0f);

                var cameraGo = new GameObject("IconCamera");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraGo, scene);
                var camera = cameraGo.AddComponent<Camera>();
                camera.scene = scene;
                camera.orthographic = true;
                camera.allowHDR = false; // LDR like the rest of the icon pipeline (ARGB32 target)
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 50f;
                var data = cameraGo.AddComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = false; // keeps the alpha channel
                cameraGo.transform.rotation = Quaternion.Euler(24f, 0f, 0f);
                Frame(camera, motif);

                var pixels = OffscreenRender.Premultiply(OffscreenRender.Render(camera, RenderSize, RenderSize, msaa: 4));
                return OffscreenRender.Resample(pixels, RenderSize, RenderSize, MasterSize, MasterSize);
            }
            finally
            {
                foreach (var item in temporary) Object.DestroyImmediate(item);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static void AddLight(UnityEngine.SceneManagement.Scene scene, string name, Color color, float intensity, Quaternion rotation)
        {
            var go = new GameObject(name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            go.transform.rotation = rotation;
        }

        private static Material OrbMaterial()
        {
            var material = NewLit();
            material.SetColor("_BaseColor", new Color(0.95f, 0.38f, 0.06f));
            material.SetFloat("_Smoothness", 0.8f);
            material.SetFloat("_Metallic", 0f);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", new Color(0.85f, 0.3f, 0.03f) * 0.55f);
            return material;
        }

        private static Material BandMaterial()
        {
            var material = NewLit();
            material.SetColor("_BaseColor", new Color(0.16f, 0.17f, 0.19f));
            material.SetFloat("_Smoothness", 0.6f);
            material.SetFloat("_Metallic", 0.8f);
            return material;
        }

        private static Material NewLit() =>
            new Material(Shader.Find("Universal Render Pipeline/Lit"))
            {
                hideFlags = HideFlags.DontSave,
                globalIlluminationFlags = MaterialGlobalIlluminationFlags.None,
            };

        private static Bounds Bounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            var bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(root.transform.position, Vector3.zero);
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        /// <summary>Tight framing: the smallest circle (around the 2D box centre) holding every projected vertex.</summary>
        private static void Frame(Camera camera, GameObject motif)
        {
            var center = Bounds(motif).center;
            var transform = camera.transform;
            transform.position = center - transform.forward * 20f;

            var points = new List<Vector2>();
            foreach (var filter in motif.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                foreach (var vertex in mesh.vertices)
                    points.Add(transform.InverseTransformPoint(filter.transform.TransformPoint(vertex)));
            }
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in points)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            var mid = (min + max) * 0.5f;
            var radius = 0f;
            foreach (var p in points) radius = Mathf.Max(radius, (p - mid).magnitude);

            transform.position += transform.right * mid.x + transform.up * mid.y;
            camera.orthographicSize = radius / (MotifImageRadius * 2f);
        }
    }
}
