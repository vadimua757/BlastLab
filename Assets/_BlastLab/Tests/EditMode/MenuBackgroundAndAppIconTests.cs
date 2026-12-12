using System.IO;
using BlastLab.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BlastLab.Tests
{
    /// <summary>
    /// TASK 013 steps 3 and 10: the pre-rendered menu background and the app icon exist with the agreed sizes and
    /// import settings, are wired into MainMenu / Player Settings, and stay within the texture budget. Read-only.
    /// </summary>
    public class MenuBackgroundAndAppIconTests
    {
        /// <summary>Budget for the menu background on Android (TASK 013: about 1.5 MB).</summary>
        private const long MenuBackgroundBudgetBytes = 1536 * 1024;

        [Test]
        public void MenuBackground_CompositionHasCatalogObjectsAndNoCharges()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<BlastLab.Presentation.ObjectCatalogConfig>(ObjectAuthoring.CatalogPath);
            Assert.IsNotNull(catalog, "object catalog");
            CollectionAssert.IsNotEmpty(MenuBackgroundCapture.CompositionIds);
            CollectionAssert.IsEmpty(MenuBackgroundCapture.ValidateComposition(catalog));
        }

        [Test]
        public void MenuBackground_Is1920x1080Sprite_WithoutMipsClamped()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(MenuBackgroundCapture.OutputPath);
            Assert.IsNotNull(importer, "MenuBackground.png exists");
            Assert.AreEqual(TextureImporterType.Sprite, importer.textureType);
            Assert.AreEqual(SpriteImportMode.Single, importer.spriteImportMode);
            Assert.IsFalse(importer.mipmapEnabled, "no mips");
            Assert.AreEqual(TextureWrapMode.Clamp, importer.wrapMode);
            Assert.LessOrEqual(importer.maxTextureSize, 2048);

            var size = PngSize(MenuBackgroundCapture.OutputPath);
            Assert.AreEqual(new Vector2Int(MenuBackgroundCapture.Width, MenuBackgroundCapture.Height), size);
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(MenuBackgroundCapture.OutputPath);
            Assert.IsNotNull(sprite);
            Assert.AreEqual(MenuBackgroundCapture.Width, sprite.rect.width);
        }

        [Test]
        public void MenuBackground_UsesAstcOnAndroid_WithinBudget()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(MenuBackgroundCapture.OutputPath);
            var android = importer.GetPlatformTextureSettings("Android");
            Assert.IsTrue(android.overridden, "Android override set");
            var block = AstcBlock(android.format);
            Assert.Greater(block, 0, $"Android format {android.format} is ASTC");

            var bytes = (long)Mathf.CeilToInt(MenuBackgroundCapture.Width / (float)block)
                        * Mathf.CeilToInt(MenuBackgroundCapture.Height / (float)block) * 16;
            Assert.LessOrEqual(bytes, MenuBackgroundBudgetBytes, $"{bytes / 1024f / 1024f:0.00} MB on Android");
        }

        [Test]
        public void MainMenu_Background_ShowsTheCapturedFrame_UnderTheScrim()
        {
            var scene = SceneManager.GetSceneByPath(UiKitSceneStyler.MainMenuScenePath);
            var opened = false;
            if (!scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(UiKitSceneStyler.MainMenuScenePath, OpenSceneMode.Additive);
                opened = true;
            }
            try
            {
                var background = MenuBackgroundCapture.FindBackground(scene);
                var image = background.GetComponent<Image>();
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(MenuBackgroundCapture.OutputPath);
                Assert.AreSame(sprite, image.sprite, "Background shows MenuBackground.png");
                Assert.AreEqual(Color.white, image.color, "untinted");
                Assert.IsFalse(image.raycastTarget, "decor does not catch taps");

                var fitter = background.GetComponent<AspectRatioFitter>();
                Assert.IsNotNull(fitter, "covers any screen aspect");
                Assert.AreEqual(AspectRatioFitter.AspectMode.EnvelopeParent, fitter.aspectMode);
                Assert.AreEqual(16f / 9f, fitter.aspectRatio, 1e-3f);

                var scrim = background.parent.Find("Scrim");
                Assert.IsNotNull(scrim, "scrim keeps the buttons readable");
                Assert.Greater(scrim.GetSiblingIndex(), background.GetSiblingIndex(), "scrim draws over the background");
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void AppIcon_Layers_HaveAndroidAndStandaloneSizes()
        {
            Assert.AreEqual(new Vector2Int(432, 432), PngSize(AppIconGenerator.AdaptiveBackgroundPath));
            Assert.AreEqual(new Vector2Int(432, 432), PngSize(AppIconGenerator.AdaptiveForegroundPath));
            Assert.AreEqual(new Vector2Int(432, 432), PngSize(AppIconGenerator.MonochromePath));
            Assert.AreEqual(new Vector2Int(1024, 1024), PngSize(AppIconGenerator.MasterPath));
            Assert.AreEqual(new Vector2Int(1024, 1024), PngSize(AppIconGenerator.StandalonePath));
        }

        [Test]
        public void AppIcon_AdaptiveForeground_StaysInsideTheSafeZone()
        {
            var foreground = ReadPng(AppIconGenerator.AdaptiveForegroundPath);
            try
            {
                var size = foreground.width;
                var center = (size - 1) * 0.5f;
                var limit = AppIconGenerator.SafeZoneRadius * size;
                var outside = 0;
                var inside = 0;
                var pixels = foreground.GetPixels32();
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var alpha = pixels[y * size + x].a;
                    var distance = new Vector2(x - center, y - center).magnitude;
                    if (distance > limit && alpha > 8) outside++;
                    if (distance < limit * 0.5f && alpha > 200) inside++;
                }
                Assert.AreEqual(0, outside, "no motif pixels outside the 66 dp safe zone (any launcher mask keeps them)");
                Assert.Greater(inside, 1000, "the motif fills the middle of the layer");
            }
            finally
            {
                Object.DestroyImmediate(foreground);
            }
        }

        [Test]
        public void AppIcon_AdaptiveBackground_IsOpaque()
        {
            var background = ReadPng(AppIconGenerator.AdaptiveBackgroundPath);
            try
            {
                foreach (var pixel in background.GetPixels32()) Assert.AreEqual(255, pixel.a);
            }
            finally
            {
                Object.DestroyImmediate(background);
            }
        }

        [Test]
        public void PlayerSettings_AndroidAdaptiveSlots_UseBackgroundAndForeground()
        {
            var background = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconGenerator.AdaptiveBackgroundPath);
            var foreground = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconGenerator.AdaptiveForegroundPath);
            var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, AndroidPlatformIconKind.Adaptive);
            Assert.IsNotEmpty(icons);
            foreach (var icon in icons)
            {
                var textures = icon.GetTextures();
                Assert.AreEqual(2, textures.Length, $"{icon.width}px has two layers");
                Assert.AreSame(background, textures[0], $"{icon.width}px layer 0 = background");
                Assert.AreSame(foreground, textures[1], $"{icon.width}px layer 1 = foreground");
            }
        }

        [Test]
        public void PlayerSettings_StandaloneSlots_AreFilled()
        {
            var expected = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconGenerator.StandalonePath);
            var icons = PlayerSettings.GetIcons(NamedBuildTarget.Standalone, IconKind.Application);
            Assert.IsNotEmpty(icons);
            foreach (var icon in icons) Assert.AreSame(expected, icon);
        }

        private static int AstcBlock(TextureImporterFormat format)
        {
            switch (format)
            {
                case TextureImporterFormat.ASTC_4x4: return 4;
                case TextureImporterFormat.ASTC_5x5: return 5;
                case TextureImporterFormat.ASTC_6x6: return 6;
                case TextureImporterFormat.ASTC_8x8: return 8;
                case TextureImporterFormat.ASTC_10x10: return 10;
                case TextureImporterFormat.ASTC_12x12: return 12;
                default: return 0;
            }
        }

        private static Vector2Int PngSize(string path)
        {
            var texture = ReadPng(path);
            var size = new Vector2Int(texture.width, texture.height);
            Object.DestroyImmediate(texture);
            return size;
        }

        /// <summary>The PNG as written by the tool (readable, independent of import settings).</summary>
        private static Texture2D ReadPng(string path)
        {
            Assert.IsTrue(File.Exists(path), $"{path} exists");
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(path)), $"{path} is a PNG");
            return texture;
        }
    }
}
