using System;
using System.Collections.Generic;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BlastLab.Tests
{
    public class UiThemeTests
    {
        private UiTheme theme;
        private Texture2D texture;

        [SetUp]
        public void SetUp()
        {
            theme = ScriptableObject.CreateInstance<UiTheme>();
            texture = new Texture2D(4, 4);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(theme);
            Object.DestroyImmediate(texture);
        }

        [Test]
        public void Defaults_MatchTheOwnersPalette()
        {
            Assert.AreEqual((Color)new Color32(0xF2, 0x8C, 0x26, 0xFF), theme.Get(UiColorRole.Accent));
            Assert.AreEqual((Color)new Color32(0xF2, 0xF4, 0xF7, 0xFF), theme.Get(UiColorRole.TextPrimary));
        }

        [Test]
        public void Defaults_SizesAndMotion()
        {
            Assert.AreEqual(56, theme.SizeOf(UiTextStyle.Title));
            Assert.AreEqual(34, theme.SizeOf(UiTextStyle.Body));
            Assert.AreEqual(26, theme.SizeOf(UiTextStyle.Caption));
            Assert.AreEqual(FontStyle.Bold, theme.StyleOf(UiTextStyle.Title));
            Assert.GreaterOrEqual(theme.ButtonHeight, theme.MinTouchSize);
            Assert.AreEqual(104f, theme.MinTouchSize);
            Assert.AreEqual(0.18f, theme.TransitionSeconds, 1e-5f);
            Assert.Greater(theme.SlideDistance, 0f);
        }

        [Test]
        public void EveryColourRole_HasAColour()
        {
            foreach (UiColorRole role in Enum.GetValues(typeof(UiColorRole)))
                Assert.DoesNotThrow(() => theme.Get(role), role.ToString());
        }

        [Test]
        public void IconSet_CoversChallengeIconsAndDuplicate()
        {
            var names = Enum.GetNames(typeof(UiIcon));
            foreach (var required in new[] { "Duplicate", "Star", "StarEmpty", "Lock", "Charge", "Target", "Next", "Retry", "Menu" })
                CollectionAssert.Contains(names, required);
            Assert.AreEqual(0, (int)UiIcon.None);
            // Icon values index a lookup array: contiguous from 0.
            var values = (int[])Enum.GetValues(typeof(UiIcon));
            for (var i = 0; i < values.Length; i++) Assert.AreEqual(i, values[i]);
        }

        [Test]
        public void Icon_LooksUpByEnum_NoneAndMissingAreNull()
        {
            var rotate = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
            theme.SetIcons(new[] { new IconEntry(UiIcon.Rotate, rotate) });
            Assert.AreSame(rotate, theme.Icon(UiIcon.Rotate));
            Assert.IsNull(theme.Icon(UiIcon.None));
            Assert.IsNull(theme.Icon(UiIcon.Duplicate));
            Object.DestroyImmediate(rotate);
        }

        [Test]
        public void ButtonColors_PrimaryUsesAccent_SecondaryUsesRaisedSurface()
        {
            var primary = theme.ButtonColors(UiButtonStyle.Primary);
            Assert.AreEqual(theme.Get(UiColorRole.Accent), primary.normalColor);
            Assert.AreEqual(theme.Get(UiColorRole.AccentPressed), primary.pressedColor);
            Assert.AreEqual(theme.Get(UiColorRole.Disabled), primary.disabledColor);
            Assert.AreEqual(theme.ButtonFadeSeconds, primary.fadeDuration);
            Assert.AreEqual(theme.Get(UiColorRole.SurfaceRaised), theme.ButtonColors(UiButtonStyle.Secondary).normalColor);
            Assert.AreEqual(theme.Get(UiColorRole.Danger), theme.ButtonColors(UiButtonStyle.Danger).normalColor);
            Assert.AreEqual(UiColorRole.TextOnAccent, theme.ContentRoleOf(UiButtonStyle.Primary));
            Assert.AreEqual(UiColorRole.TextPrimary, theme.ContentRoleOf(UiButtonStyle.Secondary));
        }

        [Test]
        public void SetColor_ChangesTheRole()
        {
            theme.SetColor(UiColorRole.Accent, Color.green);
            Assert.AreEqual(Color.green, theme.Get(UiColorRole.Accent));
        }

        [Test]
        public void Validate_EmptyTheme_ReportsMissingSpritesFontAndIcons()
        {
            var problems = new List<string>();
            Assert.IsFalse(theme.Validate(problems));
            Assert.That(problems, Has.Some.Contains("Font"));
            Assert.That(problems, Has.Some.Contains("Panel sprite"));
            Assert.That(problems, Has.Some.Contains("Duplicate is missing"));
        }

        [Test]
        public void Validate_DuplicateIconEntry_IsReported()
        {
            var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
            theme.SetIcons(new[] { new IconEntry(UiIcon.Save, sprite), new IconEntry(UiIcon.Save, sprite) });
            var problems = new List<string>();
            theme.Validate(problems);
            Assert.That(problems, Has.Some.Contains("Save is listed twice"));
            Object.DestroyImmediate(sprite);
        }
    }
}
