using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using BlastLab.Editor;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Tests
{
    public class UiKitGeneratorTests
    {
        private static int IconCount => Enum.GetValues(typeof(UiIcon)).Length - 1;

        [Test]
        public void GeneratePixels_IsDeterministic()
        {
            using (var sha = SHA256.Create())
            {
                var first = Convert.ToBase64String(sha.ComputeHash(UiKitSpriteGenerator.GeneratePixels()));
                var second = Convert.ToBase64String(sha.ComputeHash(UiKitSpriteGenerator.GeneratePixels()));
                Assert.AreEqual(first, second);
            }
        }

        [Test]
        public void Layout_HasShapesAndOneSpritePerIcon()
        {
            var layout = UiKitSpriteGenerator.BuildLayout();
            Assert.AreEqual(5 + IconCount, layout.Length);

            var names = layout.Select(s => s.name).ToList();
            CollectionAssert.AllItemsAreUnique(names);
            foreach (UiIcon icon in Enum.GetValues(typeof(UiIcon)))
                if (icon != UiIcon.None) CollectionAssert.Contains(names, UiKitSpriteGenerator.IconSpriteName(icon));
            CollectionAssert.IsSubsetOf(new[] { "panel", "button", "button_outline", "circle", "gradient" }, names);
        }

        [Test]
        public void Layout_RectsFitTheSheetAndDoNotOverlap()
        {
            var layout = UiKitSpriteGenerator.BuildLayout();
            var sheet = new Rect(0, 0, UiKitSpriteGenerator.SheetSize, UiKitSpriteGenerator.SheetSize);
            for (var i = 0; i < layout.Length; i++)
            {
                var a = layout[i].rect;
                Assert.IsTrue(sheet.Contains(a.min) && sheet.Contains(a.max), $"{layout[i].name} {a} is outside the sheet");
                for (var j = i + 1; j < layout.Length; j++)
                    Assert.IsFalse(a.Overlaps(layout[j].rect), $"{layout[i].name} overlaps {layout[j].name}");
            }
        }

        [Test]
        public void Layout_NineSliceBordersFitTheirSprites()
        {
            foreach (var sprite in UiKitSpriteGenerator.BuildLayout())
            {
                var b = sprite.border;
                Assert.LessOrEqual(b.x + b.z, sprite.rect.width, sprite.name);
                Assert.LessOrEqual(b.y + b.w, sprite.rect.height, sprite.name);
            }
        }

        [Test]
        public void EveryIcon_HasAShapeThatDrawsSomething()
        {
            foreach (UiIcon icon in Enum.GetValues(typeof(UiIcon)))
            {
                var shape = UiKitIconShapes.Get(icon);
                if (icon == UiIcon.None)
                {
                    Assert.IsNull(shape);
                    continue;
                }
                Assert.IsNotNull(shape, icon.ToString());
                var alpha = new byte[UiKitIconShapes.CellSize * UiKitIconShapes.CellSize];
                SdfRaster.Fill(alpha, UiKitIconShapes.CellSize, 0, 0, UiKitIconShapes.CellSize, UiKitIconShapes.CellSize, shape, 1);
                Assert.Greater(alpha.Count(a => a > 128), 200, $"{icon} draws almost nothing");
                // Keep a transparent margin so bilinear filtering never bleeds into the neighbour cell.
                for (var i = 0; i < UiKitIconShapes.CellSize; i++)
                {
                    Assert.AreEqual(0, alpha[i], $"{icon} touches the bottom edge");
                    Assert.AreEqual(0, alpha[alpha.Length - 1 - i], $"{icon} touches the top edge");
                }
            }
        }

        [Test]
        public void ThemeAsset_IsUpToDate_HasEveryIconAndValidates()
        {
            // Read-only: tests must not rewrite repo assets. A stale sheet means the generator was not re-run.
            Assert.IsTrue(UiKitSpriteGenerator.IsUpToDate(), "UI kit sheet is stale: run BlastLab/UI/Generate UI Kit");

            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(UiKitSpriteGenerator.ThemePath);
            Assert.IsNotNull(theme, $"Theme not found at {UiKitSpriteGenerator.ThemePath}");
            foreach (UiIcon icon in Enum.GetValues(typeof(UiIcon)))
            {
                if (icon == UiIcon.None) continue;
                var sprite = theme.Icon(icon);
                Assert.IsNotNull(sprite, $"No sprite for {icon}");
                Assert.AreEqual(UiKitSpriteGenerator.IconSpriteName(icon), sprite.name);
            }

            var problems = new List<string>();
            Assert.IsTrue(theme.Validate(problems), string.Join("\n", problems));
            Assert.AreEqual(new Vector4(28, 28, 28, 28), theme.PanelSprite.border);
            Assert.AreEqual(new Vector4(24, 24, 24, 24), theme.ButtonSprite.border);
        }
    }
}
