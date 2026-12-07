using BlastLab.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    public class UiContrastTests
    {
        private UiTheme theme;

        [SetUp]
        public void SetUp() => theme = ScriptableObject.CreateInstance<UiTheme>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(theme);

        [Test]
        public void Ratio_BlackOnWhiteIs21_SameColourIs1()
        {
            Assert.AreEqual(21f, UiContrast.Ratio(Color.black, Color.white), 0.01f);
            Assert.AreEqual(1f, UiContrast.Ratio(Color.gray, Color.gray), 1e-4f);
        }

        [Test]
        public void Ratio_IsSymmetric_AndIgnoresAlpha()
        {
            var a = new Color(0.9f, 0.5f, 0.1f, 1f);
            var b = new Color(0.1f, 0.1f, 0.2f, 0.3f);
            Assert.AreEqual(UiContrast.Ratio(a, b), UiContrast.Ratio(b, a), 1e-5f);
            Assert.AreEqual(UiContrast.Ratio(a, b), UiContrast.Ratio(a, new Color(b.r, b.g, b.b, 1f)), 1e-5f);
        }

        [TestCase(UiColorRole.TextPrimary, UiColorRole.Surface, 4.5f)]
        [TestCase(UiColorRole.TextSecondary, UiColorRole.Surface, 4.5f)]
        [TestCase(UiColorRole.TextPrimary, UiColorRole.SurfaceRaised, 4.5f)]
        [TestCase(UiColorRole.TextOnAccent, UiColorRole.Accent, 3f)]
        [TestCase(UiColorRole.TextOnAccent, UiColorRole.AccentPressed, 3f)]
        [TestCase(UiColorRole.TextPrimary, UiColorRole.Danger, 3f)]
        [TestCase(UiColorRole.TextPrimary, UiColorRole.Background, 4.5f)]
        [TestCase(UiColorRole.TextPrimary, UiColorRole.Disabled, 4.5f)]
        [TestCase(UiColorRole.TextSecondary, UiColorRole.Disabled, 4.5f)]
        public void DefaultPalette_IsReadable(UiColorRole text, UiColorRole back, float minimum)
        {
            var ratio = UiContrast.Ratio(theme.Get(text), theme.Get(back));
            Assert.GreaterOrEqual(ratio, minimum, $"{text} on {back}: {ratio:0.00}");
        }
    }
}
