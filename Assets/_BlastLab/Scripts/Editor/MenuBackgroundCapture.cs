using System;
using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BlastLab.Editor
{
    /// <summary>
    /// BlastLab ▸ Capture Menu Background: opens the Sandbox scene (quarry environment, sky, sun, post-processing),
    /// adds a fixed composition of catalog objects on the pad (a small tower of blocks and props — nothing exploding,
    /// no charges), renders one 1920x1080 frame from a camera with the sun behind it, saves
    /// <see cref="OutputPath"/> (Sprite, ASTC on Android) and puts it into MainMenu ▸ MenuScreen ▸ Background.
    /// Sandbox.unity is never saved: the composition lives only in memory and is dropped when MainMenu opens.
    /// Deterministic: same scene + same prefabs give the same frame. Needs a GPU (no -nographics).
    /// Headless: -executeMethod BlastLab.Editor.MenuBackgroundCapture.Capture
    /// </summary>
    public static class MenuBackgroundCapture
    {
        public const string OutputPath = "Assets/_BlastLab/Art/UI/MenuBackground.png";
        public const int Width = 1920;
        public const int Height = 1080;
        /// <summary>Android: ASTC 6x6 = 16 bytes per 36 px (3.56 bits/px), about 0.9 MB for 1920x1080.</summary>
        public const TextureImporterFormat AndroidFormat = TextureImporterFormat.ASTC_6x6;
        public const int MaxTextureSize = 2048;

        // Everything below is in the composition's own frame: x = screen right, z = away from the camera, y = up;
        // the frame is turned so that the camera looks roughly down-sun (sun behind it, a little to one side: the
        // objects get modelling light, shadows fall away from the camera). The tower stands at the origin (pad centre).
        private const float SunSideAngle = 38f;   // degrees between the view direction and the sun's direction
        private const float FieldOfView = 38f;    // vertical
        // Tower in the right third of the frame; the centre column (title, buttons) shows the calm, blurred quarry.
        private static readonly Vector3 CameraPosition = new Vector3(-3.1f, 1.5f, -12.5f);
        private static readonly Vector3 LookAt = new Vector3(-3.1f, 1.9f, 0f);
        // Depth of field (temporary volume, not saved): the objects stay sharp, the quarry walls go soft.
        private const float Aperture = 1.6f;
        private const float FocalLength = 85f;

        // Darkening baked into the frame (the UI scrim adds more at the bottom): a soft vignette and a darker area
        // behind the title, so white text stays readable over the sunlit rock without another full-screen UI layer.
        private const float Vignette = 0.45f;
        private static readonly Vector2 TitleCenter = new Vector2(0.5f, 0.7f);
        private static readonly Vector2 TitleRadius = new Vector2(0.36f, 0.2f);
        private const float TitleShade = 0.6f;
        private const float BottomShade = 0.2f;
        private const float BottomShadeHeight = 0.4f;

        /// <summary>One object of the composition: catalog id, position (base height = y), yaw.</summary>
        private readonly struct Piece
        {
            public readonly string Id;
            public readonly Vector3 Position;
            public readonly float Yaw;

            public Piece(string id, float x, float baseY, float z, float yaw = 0f)
            {
                Id = id;
                Position = new Vector3(x, baseY, z);
                Yaw = yaw;
            }
        }

        // The tower: cement bags on a pallet, four concrete columns, two timber beams as lintels, a pallet stack and a
        // crate on top; a crate pyramid and cardboard boxes next to it. A small group (drums, barrel, safe) balances
        // the left third. Blocks and props only, nothing broken, no charges.
        private static readonly Piece[] Composition =
        {
            new Piece("block_slab", 0f, 0f, 0f),
            new Piece("block_pillar", -0.75f, 0.5f, -0.75f),
            new Piece("block_pillar", 0.75f, 0.5f, -0.75f),
            new Piece("block_pillar", -0.75f, 0.5f, 0.75f),
            new Piece("block_pillar", 0.75f, 0.5f, 0.75f),
            new Piece("block_beam", 0f, 2.5f, -0.75f),
            new Piece("block_beam", 0f, 2.5f, 0.75f),
            new Piece("block_plank", 0f, 3f, 0f, 90f),
            new Piece("block_brick", 0.1f, 3.5f, -0.1f, 6f),

            new Piece("block_brick", 1.85f, 0f, 1.0f, -4f),
            new Piece("block_brick", 2.9f, 0f, 1.05f, 3f),
            new Piece("block_brick", 2.35f, 0.5f, 1.03f, -2f),
            new Piece("prop_cardboard_box", 1.65f, 0f, -1.45f, 20f),
            new Piece("prop_cardboard_box", 2.25f, 0f, -1.25f, -10f),
            new Piece("prop_cardboard_box", 1.95f, 0.5f, -1.35f, 35f),
            new Piece("prop_barrel", 2.95f, 0f, -0.35f, 0f),

            new Piece("block_heavy", -9.3f, 0f, 1.8f, -25f),
            new Piece("prop_barrel", -8.3f, 0f, 1.2f, 40f),
            new Piece("prop_barrel", -8.6f, 0f, 2.0f, 0f),
            new Piece("block_cube", -7.4f, 0f, 2.3f, 15f),
        };

        [MenuItem("BlastLab/Capture Menu Background")]
        public static void CaptureFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                Capture();
            }
            finally
            {
                if (setup.Length > 0 && Array.TrueForAll(setup, s => !string.IsNullOrEmpty(s.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
        }

        /// <summary>Catalog ids of the composition, in spawn order.</summary>
        public static IReadOnlyList<string> CompositionIds
        {
            get
            {
                var ids = new string[Composition.Length];
                for (var i = 0; i < Composition.Length; i++) ids[i] = Composition[i].Id;
                return ids;
            }
        }

        /// <summary>
        /// Problems of the composition against <paramref name="catalog"/>: ids without a prefab and charges
        /// (the menu shows blocks and props only). Empty when the composition can be rendered.
        /// </summary>
        public static List<string> ValidateComposition(ObjectCatalogConfig catalog)
        {
            var problems = new List<string>();
            foreach (var piece in Composition)
            {
                var config = Find(catalog, piece.Id);
                if (config == null || config.Prefab == null) problems.Add($"no prefab for '{piece.Id}' in the catalog");
                else if (config.Category == ObjectCategory.Charge) problems.Add($"'{piece.Id}' is a charge");
            }
            return problems;
        }

        private static SandboxObjectConfig Find(ObjectCatalogConfig catalog, string id)
        {
            SandboxObjectConfig config = null;
            foreach (var candidate in catalog.Objects)
                if (candidate != null && candidate.Id == id) config = candidate;
            return config;
        }

        public static void Capture()
        {
            var pixels = RenderFrame();
            OffscreenRender.EnsureFolder("Assets/_BlastLab/Art/UI");
            OffscreenRender.SavePng(OutputPath, pixels, Width, Height, alpha: false);
            ConfigureImporter();
            AssignToMainMenu(); // opening MainMenu also drops the unsaved Sandbox composition
            Debug.Log($"BlastLab: menu background captured to {OutputPath}.");
        }

        /// <summary>Puts the captured frame into MainMenu ▸ MenuScreen ▸ Background and saves MainMenu.</summary>
        public static void AssignToMainMenu()
        {
            var scene = EditorSceneManager.OpenScene(UiKitSceneStyler.MainMenuScenePath, OpenSceneMode.Single);
            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(UiKitSpriteGenerator.ThemePath);
            ApplyTo(FindBackground(scene), theme);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// <summary>MainMenu's background image slot (found through ShellView.menuScreen, not by scene path).</summary>
        public static RectTransform FindBackground(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var shell = root.GetComponentInChildren<ShellView>(true);
                if (shell == null) continue;
                var menu = UiKitStyling.GetRef<GameObject>(shell, "menuScreen");
                var background = menu != null ? menu.transform.Find("Background") as RectTransform : null;
                if (background != null) return background;
            }
            throw new InvalidOperationException($"{scene.name}: no ShellView ▸ menuScreen ▸ Background");
        }

        /// <summary>
        /// Idempotent: the background shows the captured sprite untinted and covers the screen at any aspect ratio
        /// (AspectRatioFitter, Envelope Parent: crops the sides or the top/bottom instead of stretching the picture).
        /// Without a captured sprite it stays a plain full-screen Background-coloured image.
        /// </summary>
        public static void ApplyTo(RectTransform background, UiTheme theme)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(OutputPath);
            var image = UiKitStyling.Ensure<Image>(background.gameObject);
            if (image.sprite != sprite) image.sprite = sprite;
            if (image.type != Image.Type.Simple) image.type = Image.Type.Simple;
            if (image.preserveAspect) image.preserveAspect = false;

            var fitter = background.GetComponent<AspectRatioFitter>();
            if (sprite == null)
            {
                if (fitter != null) Object.DestroyImmediate(fitter);
                UiKitStyling.Stretch(background);
            }
            else
            {
                if (fitter == null) fitter = background.gameObject.AddComponent<AspectRatioFitter>();
                if (fitter.aspectMode != AspectRatioFitter.AspectMode.EnvelopeParent)
                    fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                var aspect = sprite.rect.width / sprite.rect.height;
                if (!Mathf.Approximately(fitter.aspectRatio, aspect)) fitter.aspectRatio = aspect;
            }

            UiKitStyling.Decor(background.gameObject, theme, UiColorRole.Background, tintOwnSprite: false);
        }

        private static void ConfigureImporter()
        {
            AssetDatabase.ImportAsset(OutputPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(OutputPath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
            importer.maxTextureSize = MaxTextureSize;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android",
                overridden = true,
                maxTextureSize = MaxTextureSize,
                format = AndroidFormat,
                compressionQuality = 50,
            });
            importer.SaveAndReimport();
        }

        // ---------------------------------------------------------------- Rendering

        private static Color[] RenderFrame()
        {
            var scene = EditorSceneManager.OpenScene(UiKitSceneStyler.SandboxScenePath, OpenSceneMode.Single); // FIRST
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(ObjectAuthoring.CatalogPath);
            var problems = ValidateComposition(catalog);
            if (problems.Count > 0) throw new InvalidOperationException("Menu background: " + string.Join("; ", problems));
            var created = new List<GameObject>();
            VolumeProfile profile = null;
            try
            {
                var root = new GameObject("MenuBackgroundComposition");
                created.Add(root);
                root.transform.rotation = Quaternion.LookRotation(ViewDirection(), Vector3.up); // local z = view direction
                foreach (var piece in Composition) Spawn(catalog, piece, root.transform);

                // Scene cameras/canvases stay as they are; a temporary camera renders the frame.
                var cameraGo = new GameObject("MenuBackgroundCamera");
                created.Add(cameraGo);
                var camera = cameraGo.AddComponent<Camera>();
                camera.fieldOfView = FieldOfView;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 1000f;
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.allowHDR = true;
                var data = cameraGo.AddComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
                data.renderShadows = true;

                cameraGo.transform.position = root.transform.TransformPoint(CameraPosition);
                var lookAt = root.transform.TransformPoint(LookAt);
                cameraGo.transform.rotation = Quaternion.LookRotation(lookAt - cameraGo.transform.position, Vector3.up);

                var volume = DepthOfFieldVolume(Vector3.Distance(cameraGo.transform.position, root.transform.position));
                created.Add(volume.gameObject);
                profile = volume.sharedProfile;

                DynamicGI.UpdateEnvironment();
                var pixels = OffscreenRender.Render(camera, Width, Height, msaa: 4);
                Shade(pixels);
                return OffscreenRender.Premultiply(pixels);
            }
            finally
            {
                // Nothing is saved: Sandbox.unity stays as it is on disk. The caller opens another scene next.
                foreach (var go in created)
                    if (go != null) Object.DestroyImmediate(go);
                if (profile != null)
                {
                    foreach (var component in profile.components)
                        if (component != null) Object.DestroyImmediate(component);
                    Object.DestroyImmediate(profile);
                }
            }
        }

        /// <summary>Horizontal view direction: the sun's direction turned by <see cref="SunSideAngle"/>.</summary>
        private static Vector3 ViewDirection()
        {
            var sun = RenderSettings.sun != null ? RenderSettings.sun : FindSun(SceneManager.GetActiveScene());
            var light = sun != null ? sun.transform.forward : new Vector3(0.5f, -0.7f, 0.5f);
            var flat = new Vector3(light.x, 0f, light.z);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            return Quaternion.Euler(0f, SunSideAngle, 0f) * flat.normalized;
        }

        private static Light FindSun(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            foreach (var light in root.GetComponentsInChildren<Light>())
                if (light.type == LightType.Directional) return light;
            return null;
        }

        private static void Spawn(ObjectCatalogConfig catalog, Piece piece, Transform parent)
        {
            var config = Find(catalog, piece.Id); // checked by ValidateComposition before anything is spawned

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(config.Prefab, parent);
            instance.transform.localPosition = new Vector3(piece.Position.x, 0f, piece.Position.z);
            instance.transform.localRotation = Quaternion.Euler(0f, piece.Yaw, 0f);
            // Rest the object on its base height, whatever the prefab's pivot.
            var bounds = new Bounds();
            var first = true;
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>())
            {
                if (first) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                first = false;
            }
            if (!first) instance.transform.position += Vector3.up * (piece.Position.y - bounds.min.y);
        }

        /// <summary>Vignette, a darker area behind the title and a little at the bottom, in place.</summary>
        private static void Shade(Color[] pixels)
        {
            for (var y = 0; y < Height; y++)
            {
                var v = (y + 0.5f) / Height; // 0 = bottom
                var bottom = BottomShade * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BottomShadeHeight, 0f, v));
                for (var x = 0; x < Width; x++)
                {
                    var u = (x + 0.5f) / Width;
                    var dx = (u - 0.5f) * 2f;
                    var dy = (v - 0.5f) * 2f;
                    var vignette = Vignette * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((dx * dx + dy * dy) * 0.5f));
                    var tx = (u - TitleCenter.x) / TitleRadius.x;
                    var ty = (v - TitleCenter.y) / TitleRadius.y;
                    var title = TitleShade * Mathf.SmoothStep(0f, 1f, 1f - Mathf.Clamp01(Mathf.Sqrt(tx * tx + ty * ty)));
                    var keep = (1f - bottom) * (1f - vignette) * (1f - title);
                    var c = pixels[y * Width + x];
                    pixels[y * Width + x] = new Color(c.r * keep, c.g * keep, c.b * keep, 1f);
                }
            }
        }

        /// <summary>A temporary global volume (in memory, destroyed after the render) with Bokeh depth of field.</summary>
        private static Volume DepthOfFieldVolume(float focusDistance)
        {
            var go = new GameObject("MenuBackgroundDof");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.hideFlags = HideFlags.DontSave;
            var dof = profile.Add<DepthOfField>(true);
            dof.mode.Override(DepthOfFieldMode.Bokeh);
            dof.focusDistance.Override(focusDistance);
            dof.aperture.Override(Aperture);
            dof.focalLength.Override(FocalLength);
            volume.sharedProfile = profile;
            return volume;
        }

        // ---------------------------------------------------------------- Preview (verification only)

        /// <summary>
        /// Renders MainMenu with its UI (canvases switched to a temporary camera) into a PNG outside Assets, to check
        /// readability of the title and buttons over the background. MainMenu is not saved: it is reopened from disk at the end.
        /// -executeMethod BlastLab.Editor.MenuBackgroundCapture.PreviewMainMenu (writes Logs/MainMenuPreview.png, git-ignored)
        /// </summary>
        public static void PreviewMainMenu() => PreviewMainMenu("Logs/MainMenuPreview.png", Width, Height);

        public static void PreviewMainMenu(string path, int width, int height)
        {
            var scene = EditorSceneManager.OpenScene(UiKitSceneStyler.MainMenuScenePath, OpenSceneMode.Single);
            var cameraGo = new GameObject("PreviewCamera");
            try
            {
                var camera = cameraGo.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.orthographic = true;
                var data = cameraGo.AddComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = false;
                var target = new RenderTexture(width, height, 24);
                camera.targetTexture = target; // canvases size themselves to the camera's pixel rect
                foreach (var root in scene.GetRootGameObjects())
                foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
                {
                    if (!canvas.isRootCanvas) continue;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = camera;
                    canvas.planeDistance = 1f;
                }
                var handle = typeof(CanvasScaler).GetMethod("Handle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var scaler in root.GetComponentsInChildren<CanvasScaler>(true)) handle?.Invoke(scaler, null);
                    foreach (var fitter in root.GetComponentsInChildren<AspectRatioFitter>()) fitter.SetLayoutHorizontal();
                }
                Canvas.ForceUpdateCanvases();
                camera.targetTexture = null;
                target.Release();
                Object.DestroyImmediate(target);

                var pixels = OffscreenRender.Render(camera, width, height);
                OffscreenRender.SavePng(path, OffscreenRender.Premultiply(pixels), width, height, alpha: false);
                Debug.Log($"BlastLab: main menu preview saved to {path}.");
            }
            finally
            {
                Object.DestroyImmediate(cameraGo);
                // Drop the in-memory canvas changes: MainMenu is never saved here.
                EditorSceneManager.OpenScene(UiKitSceneStyler.MainMenuScenePath, OpenSceneMode.Single);
            }
        }
    }
}
