using System.IO;
using BlastLab.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BlastLab.Editor
{
    /// <summary>
    /// Renders catalog icons from prefabs (same angle and light for every object, transparent background) into
    /// Art/Icons and assigns them to the configs. Works in a hidden preview scene, so the open scene is untouched.
    /// </summary>
    public static class CatalogIconRenderer
    {
        public const string IconDir = "Assets/_BlastLab/Art/Icons";
        private const int Size = 256;

        [MenuItem("BlastLab/Rebuild Catalog Icons")]
        public static void RenderAll()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(ObjectAuthoring.CatalogPath);
            foreach (var config in catalog.Objects)
                if (config != null && config.Prefab != null) Render(config);
            AssetDatabase.SaveAssets();
            Debug.Log("BlastLab: catalog icons rebuilt.");
        }

        public static Sprite Render(SandboxObjectConfig config)
        {
            if (!AssetDatabase.IsValidFolder(IconDir)) AssetDatabase.CreateFolder("Assets/_BlastLab/Art", "Icons");

            var scene = EditorSceneManager.NewPreviewScene();
            var srpBatcher = GraphicsSettings.useScriptableRenderPipelineBatching;
            var target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
            try
            {
                // Batch-mode renders can bind one texture for all objects with the SRP Batcher on.
                GraphicsSettings.useScriptableRenderPipelineBatching = false;

                var lightGo = new GameObject("IconLight");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightGo, scene);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.3f;
                light.color = new Color(1f, 0.97f, 0.92f);
                lightGo.transform.rotation = Quaternion.Euler(45f, -40f, 0f);

                var cameraGo = new GameObject("IconCamera");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraGo, scene);
                var camera = cameraGo.AddComponent<Camera>();
                camera.scene = scene;
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                camera.targetTexture = target;
                cameraGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false; // keeps transparency

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(config.Prefab, scene);
                instance.transform.rotation = Quaternion.Euler(0f, -30f, 0f);
                var bounds = new Bounds(instance.transform.position + Vector3.up * 0.1f, Vector3.zero);
                foreach (var renderer in instance.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);

                cameraGo.transform.rotation = Quaternion.Euler(28f, 0f, 0f);
                cameraGo.transform.position = bounds.center - cameraGo.transform.forward * 20f;
                camera.orthographicSize = Mathf.Max(0.1f, bounds.extents.magnitude * 1.05f);
                var image = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                {
                    // No GPU (batch mode with -nographics): keep a transparent placeholder, re-render later.
                    image.SetPixels32(new Color32[Size * Size]);
                    Debug.LogWarning($"BlastLab: no graphics device, placeholder icon for {config.Id}. Run BlastLab ▸ Rebuild Catalog Icons in the Editor.");
                }
                else
                {
                    camera.Render();
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                    RenderTexture.active = null;
                }
                image.Apply();

                var path = $"{IconDir}/{config.Id}.png";
                File.WriteAllBytes(path, image.EncodeToPNG());
                Object.DestroyImmediate(image);
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.maxTextureSize = Size;
                importer.SaveAndReimport();

                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                var so = new SerializedObject(config);
                so.FindProperty("icon").objectReferenceValue = sprite;
                so.ApplyModifiedPropertiesWithoutUndo();
                return sprite;
            }
            finally
            {
                GraphicsSettings.useScriptableRenderPipelineBatching = srpBatcher;
                target.Release();
                Object.DestroyImmediate(target);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
