using BlastLab.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Tests
{
    public class ThemedComponentsTests
    {
        private UiTheme theme;
        private Texture2D texture;
        private Sprite panelSprite;
        private Sprite buttonSprite;
        private Sprite outlineSprite;
        private Sprite circleSprite;
        private Sprite gradientSprite;
        private Sprite playIcon;
        private Sprite pauseIcon;
        private GameObject root;

        [SetUp]
        public void SetUp()
        {
            texture = new Texture2D(8, 8);
            panelSprite = MakeSprite("panel");
            buttonSprite = MakeSprite("button");
            outlineSprite = MakeSprite("outline");
            circleSprite = MakeSprite("circle");
            gradientSprite = MakeSprite("gradient");
            playIcon = MakeSprite("play");
            pauseIcon = MakeSprite("pause");

            theme = ScriptableObject.CreateInstance<UiTheme>();
            theme.SetAssets(null, panelSprite, buttonSprite, outlineSprite, circleSprite, gradientSprite);
            theme.SetIcons(new[] { new IconEntry(UiIcon.Play, playIcon), new IconEntry(UiIcon.Pause, pauseIcon) });
            root = new GameObject("UiRoot", typeof(RectTransform));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(theme);
            foreach (var sprite in new[] { panelSprite, buttonSprite, outlineSprite, circleSprite, gradientSprite, playIcon, pauseIcon })
                Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }

        [Test]
        public void ThemedText_TakesSizeColourAndTurnsOffBestFitAndRaycast()
        {
            var text = Child("Label").AddComponent<Text>();
            text.resizeTextForBestFit = true;
            text.raycastTarget = true;
            var themed = text.gameObject.AddComponent<ThemedText>();
            themed.Style = UiTextStyle.Caption;
            themed.Role = UiColorRole.TextSecondary;
            themed.Theme = theme;

            Assert.AreEqual(theme.SizeOf(UiTextStyle.Caption), text.fontSize);
            Assert.AreEqual(theme.Get(UiColorRole.TextSecondary), text.color);
            Assert.IsFalse(text.resizeTextForBestFit);
            Assert.IsFalse(text.raycastTarget);
        }

        [Test]
        public void ThemeColourChange_ReachesTheElementOnApply()
        {
            var themed = Child("Label").AddComponent<ThemedText>();
            themed.Theme = theme;
            theme.SetColor(UiColorRole.TextPrimary, Color.cyan);
            themed.Apply();
            Assert.AreEqual(Color.cyan, themed.Text.color);
        }

        [Test]
        public void WithoutTheme_NothingChanges()
        {
            var text = Child("Label").AddComponent<Text>();
            text.color = Color.magenta;
            text.fontSize = 11;
            var themed = text.gameObject.AddComponent<ThemedText>();
            Assert.DoesNotThrow(themed.Apply);
            Assert.AreEqual(Color.magenta, text.color);
            Assert.AreEqual(11, text.fontSize);
        }

        [Test]
        public void ThemedPanel_UsesPanelSprite_AndRaycastFollowsBlocksInput()
        {
            var panel = Child("Panel").AddComponent<ThemedPanel>();
            panel.Theme = theme;
            Assert.AreSame(panelSprite, panel.Image.sprite);
            Assert.AreEqual(Image.Type.Sliced, panel.Image.type);
            Assert.AreEqual(theme.Get(UiColorRole.Surface), panel.Image.color);
            Assert.IsTrue(panel.Image.raycastTarget, "panels block taps by default (UiHitTester)");

            panel.BlocksInput = false;
            Assert.IsFalse(panel.Image.raycastTarget);
        }

        [Test]
        public void ThemedPanel_NotRounded_IsAPlainRectWithoutSprite()
        {
            var panel = Child("Scrim").AddComponent<ThemedPanel>();
            panel.Theme = theme;
            Assert.AreSame(panelSprite, panel.Image.sprite);

            panel.Rounded = false;
            Assert.IsNull(panel.Image.sprite, "full-screen scrims have no rounded corners");
            Assert.AreEqual(Image.Type.Simple, panel.Image.type);
            Assert.IsTrue(panel.Image.raycastTarget);

            panel.Rounded = true;
            Assert.AreSame(panelSprite, panel.Image.sprite);
        }

        [Test]
        public void ThemedButton_ThemeChange_RestylesLabel()
        {
            var button = MakeButton(UiButtonStyle.Secondary, out _, out var label, out _);
            theme.SetColor(UiColorRole.TextPrimary, Color.cyan);
            button.Apply();
            Assert.AreEqual(Color.cyan, label.Text.color, "label follows the palette even when theme and role are unchanged");
        }

        [Test]
        public void ScreenTransition_PanelChangedMidAnimation_KeepsRestPositions()
        {
            var go = Child("Window");
            var first = new GameObject("First", typeof(RectTransform)).GetComponent<RectTransform>();
            first.SetParent(go.transform, false);
            first.anchoredPosition = new Vector2(0f, 10f);
            var second = new GameObject("Second", typeof(RectTransform)).GetComponent<RectTransform>();
            second.SetParent(go.transform, false);
            second.anchoredPosition = new Vector2(0f, 20f);

            var transition = go.AddComponent<ScreenTransition>();
            transition.Theme = theme;
            transition.Panel = first;
            transition.Snap(false);
            transition.Show();
            Assert.AreEqual(10f - theme.SlideDistance, first.anchoredPosition.y, 1e-3f, "slid down at the start");

            transition.Panel = first; // same panel again: must not take the offset position as rest
            transition.Panel = second;
            Assert.AreEqual(10f, first.anchoredPosition.y, 1e-3f, "the old panel is back at rest");
            Assert.AreEqual(20f - theme.SlideDistance, second.anchoredPosition.y, 1e-3f, "the new panel continues the slide");

            transition.Snap(true);
            Assert.AreEqual(20f, second.anchoredPosition.y, 1e-3f);
            Assert.AreEqual(10f, first.anchoredPosition.y, 1e-3f);
        }

        [Test]
        public void ThemedImage_ShowsIconOrGradient_NeverRaycasts()
        {
            var icon = Child("Icon").AddComponent<ThemedImage>();
            icon.Icon = UiIcon.Play;
            icon.Theme = theme;
            Assert.AreSame(playIcon, icon.Image.sprite);
            Assert.IsFalse(icon.Image.raycastTarget);

            icon.Icon = UiIcon.Pause;
            Assert.AreSame(pauseIcon, icon.Image.sprite);
        }

        [Test]
        public void ThemedButton_AppliesStyleIconAndLabel()
        {
            var button = MakeButton(UiButtonStyle.Primary, out var iconImage, out var label, out var outline);
            Assert.AreSame(buttonSprite, button.Body.sprite);
            Assert.AreEqual(Selectable.Transition.ColorTint, button.Button.transition);
            Assert.AreSame(button.Body, button.Button.targetGraphic);
            Assert.AreEqual(theme.Get(UiColorRole.Accent), button.Button.colors.normalColor);
            Assert.AreEqual(theme.Get(UiColorRole.TextOnAccent), label.Text.color);
            Assert.AreSame(playIcon, iconImage.sprite);
            Assert.IsTrue(iconImage.enabled);
            Assert.IsFalse(iconImage.raycastTarget);
            Assert.IsFalse(outline.gameObject.activeSelf);
        }

        [Test]
        public void ThemedButton_IconStyle_UsesCircle()
        {
            var button = MakeButton(UiButtonStyle.Icon, out _, out _, out _);
            Assert.AreSame(circleSprite, button.Body.sprite);
        }

        [Test]
        public void ThemedButton_SetIcon_SwapsSprite_NoneHidesIcon()
        {
            var button = MakeButton(UiButtonStyle.Secondary, out var iconImage, out _, out _);
            button.SetIcon(UiIcon.Pause);
            Assert.AreSame(pauseIcon, iconImage.sprite);
            button.SetIcon(UiIcon.None);
            Assert.IsFalse(iconImage.enabled);
        }

        [Test]
        public void ThemedButton_Selected_GetsAccentAndOutline_AndBack()
        {
            var button = MakeButton(UiButtonStyle.Secondary, out _, out var label, out var outline);
            Assert.AreEqual(theme.Get(UiColorRole.SurfaceRaised), button.Button.colors.normalColor);

            button.SetSelected(true);
            Assert.IsTrue(button.IsSelected);
            Assert.AreEqual(theme.Get(UiColorRole.Accent), button.Button.colors.normalColor);
            Assert.AreEqual(theme.Get(UiColorRole.TextOnAccent), label.Text.color);
            Assert.IsTrue(outline.gameObject.activeSelf);
            Assert.AreSame(outlineSprite, outline.sprite);

            button.SetSelected(false);
            Assert.AreEqual(theme.Get(UiColorRole.SurfaceRaised), button.Button.colors.normalColor);
            Assert.AreEqual(theme.Get(UiColorRole.TextPrimary), label.Text.color);
            Assert.IsFalse(outline.gameObject.activeSelf);
        }

        [Test]
        public void CatalogButtonView_WithoutThemedButton_SetSelectedIsSafe()
        {
            var view = Child("CatalogButton").AddComponent<CatalogButtonView>();
            Assert.DoesNotThrow(() => view.SetSelected(true));
            Assert.IsFalse(view.IsSelected);
        }

        [Test]
        public void ScreenTransition_Show_TurnsInputOnAtOnce_AndStartsFromHidden()
        {
            var go = Child("Window");
            var panel = new GameObject("Panel", typeof(RectTransform)).GetComponent<RectTransform>();
            panel.SetParent(go.transform, false);
            var transition = go.AddComponent<ScreenTransition>();
            transition.Theme = theme;
            transition.Panel = panel;
            transition.Snap(false);
            var group = go.GetComponent<CanvasGroup>();

            Assert.IsFalse(go.activeSelf);
            Assert.IsFalse(transition.IsShown);

            transition.Show();
            Assert.IsTrue(go.activeSelf);
            Assert.IsTrue(transition.IsShown);
            Assert.IsTrue(group.interactable);
            Assert.IsTrue(group.blocksRaycasts);
            Assert.AreEqual(0f, group.alpha, 1e-5f);
            Assert.AreEqual(-theme.SlideDistance, panel.anchoredPosition.y, 1e-3f);
            Assert.IsTrue(transition.IsAnimating);

            transition.Snap(true);
            Assert.AreEqual(1f, group.alpha);
            Assert.AreEqual(0f, panel.anchoredPosition.y, 1e-3f);
            Assert.IsFalse(transition.enabled, "no Update while idle");
        }

        [Test]
        public void ScreenTransition_Hide_BlocksInputAtOnce_ButKeepsFading()
        {
            var go = Child("Window");
            var transition = go.AddComponent<ScreenTransition>();
            transition.Snap(true);
            var group = go.GetComponent<CanvasGroup>();

            transition.Hide();
            Assert.IsFalse(transition.IsShown);
            Assert.IsFalse(group.blocksRaycasts);
            Assert.IsFalse(group.interactable);
            Assert.IsTrue(go.activeSelf, "deactivated only when the fade ends");
            Assert.IsTrue(transition.enabled);
        }

        [Test]
        public void ScreenTransition_HideUnderInactiveParent_FinishesAtOnce()
        {
            var go = Child("Window");
            var transition = go.AddComponent<ScreenTransition>();
            transition.Snap(true);
            var hidden = 0;
            transition.Hidden += () => hidden++;
            root.SetActive(false);

            transition.Hide();
            Assert.IsFalse(go.activeSelf);
            Assert.AreEqual(1, hidden);
        }

        private ThemedButton MakeButton(UiButtonStyle style, out Image iconImage, out ThemedText label, out Image outline)
        {
            var go = Child("Button");
            go.AddComponent<Image>();
            go.AddComponent<Button>();
            iconImage = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            iconImage.transform.SetParent(go.transform, false);
            label = new GameObject("Label", typeof(RectTransform), typeof(Text)).AddComponent<ThemedText>();
            label.transform.SetParent(go.transform, false);
            outline = new GameObject("Outline", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            outline.transform.SetParent(go.transform, false);

            var button = go.AddComponent<ThemedButton>();
            button.Style = style;
            button.SetIcon(UiIcon.Play);
            button.SetParts(iconImage, label, outline);
            button.Theme = theme;
            return button;
        }

        private GameObject Child(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(root.transform, false);
            return go;
        }

        private Sprite MakeSprite(string name)
        {
            var sprite = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect, new Vector4(2, 2, 2, 2));
            sprite.name = name;
            return sprite;
        }
    }
}
