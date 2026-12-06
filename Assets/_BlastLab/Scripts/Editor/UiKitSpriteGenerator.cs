using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BlastLab.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace BlastLab.Editor
{
    /// <summary>
    /// Generates the UI kit sprite sheet (white shapes + alpha, tinted by <see cref="UiTheme"/>) procedurally on the
    /// CPU and binds its sprites to the theme asset. Output is deterministic: the same code gives the same bytes, so
    /// regenerating does not touch the PNG unless a shape changed. Works in -batchmode -nographics.
    /// </summary>
    public static class UiKitSpriteGenerator
    {
        public const string SheetPath = "Assets/_BlastLab/Art/UI/UiKit.png";
        public const string ThemePath = "Assets/_BlastLab/ScriptableObjects/UI/UiTheme.asset";
        public const int SheetSize = 1024;
        public const int Padding = 4;

        public const string PanelName = "panel";
        public const string ButtonName = "button";
        public const string ButtonOutlineName = "button_outline";
        public const string CircleName = "circle";
        public const string GradientName = "gradient";
        public const string IconPrefix = "icon_";

        /// <summary>Bump when a shape, size or import setting changes, so <see cref="EnsureGenerated"/> rebuilds.</summary>
        private const int Version = 1;

        private const int PanelSize = 96;
        private const float PanelRadius = 20f;
        private const int PanelBorder = 28;
        private const int ButtonSize = 96;
        private const float ButtonRadius = 16f;
        private const int ButtonBorder = 24;
        private const float OutlineWidth = 4f;
        private const int CircleSize = 128;
        private const int GradientWidth = 8;
        private const int GradientHeight = 128;
        private const int IconSize = UiKitIconShapes.CellSize;
        private const int IconSupersample = 4;
        private const int ShapeSupersample = 4;

        private static readonly UiIcon[] AllIcons = (UiIcon[])Enum.GetValues(typeof(UiIcon));

        [MenuItem("BlastLab/UI/Generate UI Kit")]
        public static void GenerateFromMenu()
        {
            Generate();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<UiTheme>(ThemePath);
        }

        /// <summary>Generates the sheet and binds the theme only when something is missing or outdated.</summary>
        public static void EnsureGenerated()
        {
            if (IsUpToDate()) return;
            Generate();
        }

        /// <summary>
        /// Up to date when the sheet exists with the current signature (generator version + icon list) in its
        /// importer, and the theme exists, validates and points at sprites of this sheet.
        /// </summary>
        public static bool IsUpToDate()
        {
            var importer = AssetImporter.GetAtPath(SheetPath) as TextureImporter;
            if (importer == null || importer.userData != Signature()) return false;

            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(ThemePath);
            if (theme == null || !theme.Validate(new List<string>())) return false;
            return AssetDatabase.GetAssetPath(theme.PanelSprite) == SheetPath
                   && AssetDatabase.GetAssetPath(theme.Icon(UiIcon.Menu)) == SheetPath;
        }

        /// <summary>Always regenerates the sheet (file is rewritten only if the bytes differ) and rebinds the theme.</summary>
        public static void Generate()
        {
            EnsureFolder(Path.GetDirectoryName(SheetPath));
            EnsureFolder(Path.GetDirectoryName(ThemePath));

            var layout = BuildLayout();
            var png = ImageConversion.EncodeArrayToPNG(GeneratePixels(), GraphicsFormat.R8G8B8A8_SRGB, (uint)SheetSize, (uint)SheetSize);
            var fullPath = Path.GetFullPath(SheetPath);
            if (!File.Exists(fullPath) || !BytesEqual(File.ReadAllBytes(fullPath), png))
                File.WriteAllBytes(fullPath, png);
            AssetDatabase.ImportAsset(SheetPath, ImportAssetOptions.ForceSynchronousImport);

            ConfigureImporter(layout);
            BindTheme();
            Debug.Log($"BlastLab: UI kit generated ({layout.Length} sprites) → {SheetPath}, theme {ThemePath}.");
        }

        /// <summary>Name of the sheet sprite of an icon.</summary>
        public static string IconSpriteName(UiIcon icon) => IconPrefix + icon;

        /// <summary>Sprite rects (texture pixels, origin bottom-left), borders and names. Pure, no asset access.</summary>
        public static SpriteMetaData[] BuildLayout()
        {
            var sprites = new List<SpriteMetaData>();
            var top = SheetSize - Padding; // cursor: top edge of the current row
            var x = Padding;

            // Row 1: the shape sprites.
            const int rowHeight = CircleSize;
            AddTopAligned(sprites, PanelName, ref x, top, PanelSize, PanelSize, PanelBorder);
            AddTopAligned(sprites, ButtonName, ref x, top, ButtonSize, ButtonSize, ButtonBorder);
            AddTopAligned(sprites, ButtonOutlineName, ref x, top, ButtonSize, ButtonSize, ButtonBorder);
            AddTopAligned(sprites, CircleName, ref x, top, CircleSize, CircleSize, 0);
            AddTopAligned(sprites, GradientName, ref x, top, GradientWidth, GradientHeight, 0);
            top -= rowHeight + Padding;

            // Icon grid.
            x = Padding;
            for (var i = 1; i < AllIcons.Length; i++)
            {
                if (x + IconSize + Padding > SheetSize)
                {
                    x = Padding;
                    top -= IconSize + Padding;
                }
                if (top - IconSize < Padding)
                    throw new InvalidOperationException($"UI kit sheet {SheetSize}px is too small for {AllIcons.Length - 1} icons.");
                AddTopAligned(sprites, IconSpriteName(AllIcons[i]), ref x, top, IconSize, IconSize, 0);
            }
            return sprites.ToArray();
        }

        /// <summary>RGBA32 pixels of the sheet, bottom row first. White everywhere, the shapes live in alpha. Pure and deterministic.</summary>
        public static byte[] GeneratePixels()
        {
            var layout = BuildLayout();
            var alpha = new byte[SheetSize * SheetSize];
            foreach (var sprite in layout)
            {
                var r = sprite.rect;
                int x = (int)r.x, y = (int)r.y, w = (int)r.width, h = (int)r.height;
                switch (sprite.name)
                {
                    case PanelName:
                        SdfRaster.Fill(alpha, SheetSize, x, y, w, h,
                            (px, py) => SdfRaster.RoundedRect(px, py, w * 0.5f, h * 0.5f, w * 0.5f, h * 0.5f, PanelRadius), ShapeSupersample);
                        break;
                    case ButtonName:
                        SdfRaster.Fill(alpha, SheetSize, x, y, w, h,
                            (px, py) => SdfRaster.RoundedRect(px, py, w * 0.5f, h * 0.5f, w * 0.5f, h * 0.5f, ButtonRadius), ShapeSupersample);
                        break;
                    case ButtonOutlineName:
                        SdfRaster.Fill(alpha, SheetSize, x, y, w, h,
                            (px, py) => SdfRaster.InnerStroke(SdfRaster.RoundedRect(px, py, w * 0.5f, h * 0.5f, w * 0.5f, h * 0.5f, ButtonRadius), OutlineWidth),
                            ShapeSupersample);
                        break;
                    case CircleName:
                        SdfRaster.Fill(alpha, SheetSize, x, y, w, h,
                            (px, py) => SdfRaster.Circle(px, py, w * 0.5f, h * 0.5f, w * 0.5f), ShapeSupersample);
                        break;
                    case GradientName:
                        FillGradient(alpha, x, y, w, h);
                        break;
                    default:
                        var icon = (UiIcon)Enum.Parse(typeof(UiIcon), sprite.name.Substring(IconPrefix.Length));
                        SdfRaster.Fill(alpha, SheetSize, x, y, w, h, UiKitIconShapes.Get(icon), IconSupersample);
                        break;
                }
            }

            var rgba = new byte[SheetSize * SheetSize * 4];
            for (var i = 0; i < alpha.Length; i++)
            {
                var o = i * 4;
                rgba[o] = 255;
                rgba[o + 1] = 255;
                rgba[o + 2] = 255;
                rgba[o + 3] = alpha[i];
            }
            return rgba;
        }

        /// <summary>Importer signature: changes when the generator version or the icon list changes.</summary>
        public static string Signature()
        {
            var builder = new StringBuilder("uikit-v").Append(Version).Append(':');
            for (var i = 1; i < AllIcons.Length; i++) builder.Append(AllIcons[i]).Append(',');
            return builder.ToString();
        }

        private static void AddTopAligned(List<SpriteMetaData> sprites, string name, ref int x, int top, int w, int h, int border)
        {
            sprites.Add(new SpriteMetaData
            {
                name = name,
                rect = new Rect(x, top - h, w, h),
                border = new Vector4(border, border, border, border),
                alignment = (int)SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f)
            });
            x += w + Padding;
        }

        /// <summary>
        /// Vertical alpha ramp: 0 at the top, 1 at the bottom (a bottom scrim as is; flip the Image for a top one).
        /// Edge rows/columns are copied into the padding so bilinear sampling at the sprite edge does not fade
        /// when the 8 px sprite is stretched across the screen.
        /// </summary>
        private static void FillGradient(byte[] alpha, int x, int y, int w, int h)
        {
            const int bleed = Padding / 2;
            for (var row = -bleed; row < h + bleed; row++)
            {
                var clamped = Math.Min(Math.Max(row, 0), h - 1);
                var t = clamped / (float)(h - 1); // 0 at the bottom row
                var value = (byte)MathF.Round((1f - t) * 255f);
                for (var col = -bleed; col < w + bleed; col++)
                    alpha[(y + row) * SheetSize + x + col] = value;
            }
        }

        private static void ConfigureImporter(SpriteMetaData[] layout)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(SheetPath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = 100f;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.sRGBTexture = true;
            importer.isReadable = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = SheetSize;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect; // required for 9-slice
            settings.spriteExtrude = 0;
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);

#pragma warning disable 618, 612 // the 2D Sprite package (ISpriteEditorDataProvider) is not a project dependency
            importer.spritesheet = layout;
#pragma warning restore 618, 612

            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android",
                overridden = true,
                maxTextureSize = SheetSize,
                format = TextureImporterFormat.ASTC_4x4,
                textureCompression = TextureImporterCompression.CompressedHQ,
                compressionQuality = 100
            });

            importer.userData = Signature();
            importer.SaveAndReimport();
        }

        private static void BindTheme()
        {
            var sprites = new Dictionary<string, Sprite>();
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(SheetPath))
                if (asset is Sprite sprite) sprites[sprite.name] = sprite;

            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(ThemePath);
            if (theme == null)
            {
                // A new asset takes the palette defaults of the class; an existing palette is never overwritten.
                theme = ScriptableObject.CreateInstance<UiTheme>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }

            theme.SetAssets(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                Find(sprites, PanelName), Find(sprites, ButtonName), Find(sprites, ButtonOutlineName),
                Find(sprites, CircleName), Find(sprites, GradientName));

            var entries = new IconEntry[AllIcons.Length - 1];
            for (var i = 1; i < AllIcons.Length; i++)
                entries[i - 1] = new IconEntry(AllIcons[i], Find(sprites, IconSpriteName(AllIcons[i])));
            theme.SetIcons(entries);

            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();

            var problems = new List<string>();
            if (!theme.Validate(problems))
                Debug.LogError("BlastLab: UI theme is incomplete after generation:\n" + string.Join("\n", problems));
        }

        private static Sprite Find(Dictionary<string, Sprite> sprites, string name)
        {
            if (sprites.TryGetValue(name, out var sprite)) return sprite;
            Debug.LogError($"BlastLab: sprite '{name}' was not found in {SheetPath}.");
            return null;
        }

        private static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/');
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }
    }
}
