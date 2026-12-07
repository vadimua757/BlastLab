using System;
using System.Collections.Generic;
using BlastLab.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static BlastLab.Editor.UiKitStyling;

namespace BlastLab.Editor
{
    /// <summary>
    /// Challenge screens of the UI kit, built and styled by <see cref="UiKitSceneStyler"/>: the "Challenges" menu button
    /// and the level list (MainMenu), the level HUD and the result window (Sandbox), plus the wiring of the challenge
    /// assets into the composition roots. Find-or-create and same values every run, so a second run changes nothing.
    /// Core types are not visible to the Editor assembly; the composition roots are found by type name.
    /// </summary>
    internal static class UiKitChallengeStyling
    {
        private const string GameBootstrapperType = "GameBootstrapper";
        private const string SandboxBootstrapperType = "SandboxBootstrapper";

        private const int DefaultCardCount = 4;
        private const float CardWidth = 360f;
        private const float CardHeight = 320f;
        private const float CardSpacing = 32f;
        private const float CardStarSize = 72f;
        private const float CardLockSize = 96f;
        private const float HudIconSize = 56f;
        private const float ResultStarSize = 112f;
        private const float ResultButtonWidth = 260f;
        private const float ScreenInset = 40f;

        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        private static readonly Vector2 Top = new Vector2(0.5f, 1f);

        // ---------------------------------------------------------------- MainMenu

        /// <summary>"Challenges" under Play (Secondary, star icon); Settings moves one row down.</summary>
        public static void StyleChallengesButton(ShellView shell, RectTransform safeArea, Button playButton, Button settingsButton, UiTheme theme)
        {
            var button = GetRef<Button>(shell, "challengesButton");
            if (button == null)
            {
                button = CreateButton(safeArea, "ChallengesButton", "Challenges");
                SetRef(shell, "challengesButton", button);
            }
            SetParent(button.transform, safeArea);
            Place(button.transform, playButton.transform.GetSiblingIndex() + 1);

            var anchor = ((RectTransform)playButton.transform).anchorMin;
            Rect((RectTransform)button.transform, anchor, anchor, Center, new Vector2(0f, -160f), new Vector2(480f, 120f));
            Rect((RectTransform)settingsButton.transform, anchor, anchor, Center, new Vector2(0f, -300f), new Vector2(480f, 120f));
            UiKitStyling.Button(button, theme, UiButtonStyle.Secondary, UiIcon.Star);
        }

        /// <summary>
        /// The level list: an opaque full-screen screen of the shell (own canvas, fade), title, round Back button and a
        /// row of level cards (one per level of the catalog asset).
        /// </summary>
        public static void StyleChallengeSelect(ShellView shell, UiTheme theme)
        {
            var transition = GetRef<ScreenTransition>(shell, "challengeSelectScreen");
            var screen = transition != null ? (RectTransform)transition.transform : Child(shell.transform, "ChallengeSelect");
            SetParent(screen, shell.transform);
            Place(screen, screen.parent.childCount - 1);
            Stretch(screen);
            Panel(screen.gameObject, theme, UiColorRole.Background, blocksInput: true, rounded: false);
            NestedCanvas(screen.gameObject, raycaster: true);
            transition = Transition(screen.gameObject, theme, null, startHidden: true);
            SetRef(shell, "challengeSelectScreen", transition);
            var view = Ensure<ChallengeSelectView>(screen.gameObject);

            var safeArea = Child(screen, "SafeArea");
            Place(safeArea, 0);
            Stretch(safeArea);
            Ensure<SafeAreaFitter>(safeArea.gameObject);

            var back = Child(safeArea, "BackButton");
            var backButton = EnsureButton(back.gameObject, null);
            Rect(back, TopLeft, TopLeft, TopLeft, new Vector2(ScreenInset, -ScreenInset), new Vector2(theme.ButtonHeight, theme.ButtonHeight));
            IconButton(backButton, theme, UiIcon.Back);
            SetRef(view, "backButton", backButton);

            var title = Child(safeArea, "Title");
            Rect(title, Top, Top, Top, new Vector2(0f, -ScreenInset), new Vector2(1200f, theme.ButtonHeight));
            var titleText = EnsureText(title.gameObject, "Challenges");
            titleText.alignment = TextAnchor.MiddleCenter;
            ThemeText(titleText, theme, UiTextStyle.Title, UiColorRole.TextPrimary);

            var row = Child(safeArea, "Cards");
            Rect(row, Center, Center, Center, new Vector2(0f, -40f), row.sizeDelta);
            var layout = Ensure<HorizontalLayoutGroup>(row.gameObject);
            layout.spacing = CardSpacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var fitter = Ensure<ContentSizeFitter>(row.gameObject);
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var count = CardCount();
            var cards = new List<UnityEngine.Object>();
            for (var i = 0; i < count; i++) cards.Add(StyleCard(row, i, theme));
            // Cards beyond the catalog (a level was removed) are deleted so the list matches the catalog.
            for (var i = row.childCount - 1; i >= count; i--) UnityEngine.Object.DestroyImmediate(row.GetChild(i).gameObject);
            SetRefArray(view, "cards", cards);

            SetActive(screen.gameObject, false);
        }

        private static ChallengeCardView StyleCard(RectTransform row, int index, UiTheme theme)
        {
            var rect = Child(row, $"Card{index + 1}");
            Place(rect, index);
            Size(rect.gameObject, CardWidth, CardWidth, CardHeight, CardHeight);
            var button = EnsureButton(rect.gameObject, "Level");

            var label = button.transform.Find("Label") as RectTransform;
            Rect(label, new Vector2(0f, 1f), new Vector2(1f, 1f), Top, new Vector2(0f, -24f), new Vector2(-32f, 96f));
            var labelText = label.GetComponent<Text>();
            labelText.alignment = TextAnchor.MiddleCenter;
            labelText.horizontalOverflow = HorizontalWrapMode.Wrap;
            UiKitStyling.Button(button, theme, UiButtonStyle.Secondary, UiIcon.None, UiTextStyle.Body, layoutLabel: false);

            var starsAnchor = new Vector2(0.5f, 0.38f);
            var stars = Child(rect, "Stars");
            Rect(stars, starsAnchor, starsAnchor, Center, Vector2.zero, new Vector2(3f * CardStarSize + 2f * 12f, CardStarSize));
            var starImages = StarRow(stars, CardStarSize, 12f, theme);

            var lockRect = Child(rect, "Lock");
            Rect(lockRect, starsAnchor, starsAnchor, Center, Vector2.zero, new Vector2(CardLockSize, CardLockSize));
            Decor(lockRect.gameObject, theme, UiColorRole.TextSecondary, UiIcon.Lock);

            var card = Ensure<ChallengeCardView>(rect.gameObject);
            SetRef(card, "button", button);
            SetRef(card, "nameText", labelText);
            SetRefArray(card, "stars", starImages);
            SetRef(card, "starsRoot", stars.gameObject);
            SetRef(card, "lockIcon", lockRect.gameObject);
            return card;
        }

        private static int CardCount()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ChallengeCatalogConfig>(ChallengeAssetBuilder.CatalogPath);
            return catalog != null && catalog.Levels.Count > 0 ? catalog.Levels.Count : DefaultCardCount;
        }

        /// <summary>GameBootstrapper: level catalog asset and the level list view.</summary>
        public static void WireMainMenu(Scene scene, ShellView shell)
        {
            var bootstrapper = FindBehaviour(scene, GameBootstrapperType);
            SetRef(bootstrapper, "challengeCatalog", AssetDatabase.LoadAssetAtPath<ChallengeCatalogConfig>(ChallengeAssetBuilder.CatalogPath));
            var screen = GetRef<ScreenTransition>(shell, "challengeSelectScreen");
            SetRef(bootstrapper, "challengeSelect", screen != null ? screen.GetComponent<ChallengeSelectView>() : null);
        }

        // ---------------------------------------------------------------- Sandbox

        /// <summary>
        /// Level HUD at the top left, under the shell's Back button: name, charges left, targets, Retry.
        /// Own canvas (its texts change during play). Hidden in the free sandbox.
        /// </summary>
        public static ChallengeHudView StyleChallengeHud(RectTransform safeArea, UiTheme theme)
        {
            var hud = Child(safeArea, "ChallengeHud");
            Rect(hud, TopLeft, TopLeft, TopLeft, new Vector2(ScreenInset, -(ScreenInset + theme.ButtonHeight + 20f)), hud.sizeDelta);
            NestedCanvas(hud.gameObject, raycaster: true);
            Panel(hud.gameObject, theme, UiColorRole.Surface, blocksInput: true);
            var row = Ensure<HorizontalLayoutGroup>(hud.gameObject);
            row.padding = new RectOffset(24, 12, 12, 12);
            row.spacing = 16f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            var fitter = Ensure<ContentSizeFitter>(hud.gameObject);
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var name = HudText(hud, "Name", 0, "Challenge", theme);
            HudIcon(hud, "ChargesIcon", 1, UiIcon.Charge, theme);
            var charges = HudText(hud, "Charges", 2, "3 charges left", theme);
            HudIcon(hud, "TargetsIcon", 3, UiIcon.Target, theme);
            var targets = HudText(hud, "Targets", 4, "Targets 0/1", theme);

            var retryRect = Child(hud, "RetryButton");
            Place(retryRect, 5);
            var retry = EnsureButton(retryRect.gameObject, null);
            Size(retryRect.gameObject, theme.ButtonHeight, theme.ButtonHeight, theme.ButtonHeight, theme.ButtonHeight);
            IconButton(retry, theme, UiIcon.Retry);

            var view = Ensure<ChallengeHudView>(hud.gameObject);
            SetRef(view, "nameText", name);
            SetRef(view, "chargesText", charges);
            SetRef(view, "targetsText", targets);
            SetRef(view, "retryButton", retry);
            SetActive(hud.gameObject, false);
            return view;
        }

        private static Text HudText(RectTransform hud, string name, int index, string placeholder, UiTheme theme)
        {
            var rect = Child(hud, name);
            Place(rect, index);
            var text = EnsureText(rect.gameObject, placeholder);
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            ThemeText(text, theme, UiTextStyle.Body, UiColorRole.TextPrimary);
            return text;
        }

        private static void HudIcon(RectTransform hud, string name, int index, UiIcon icon, UiTheme theme)
        {
            var rect = Child(hud, name);
            Place(rect, index);
            Size(rect.gameObject, HudIconSize, HudIconSize, HudIconSize, HudIconSize);
            Decor(rect.gameObject, theme, UiColorRole.Accent, icon);
        }

        /// <summary>
        /// Result window over the level: scrim + own canvas + fade, a box with title, stars, "New best!", charges used
        /// and Menu / Retry / Next. Its canvas sorts above all other UI (HUD, tools, shell Back), the box fits its rows.
        /// </summary>
        public static ChallengeResultView StyleChallengeResult(Canvas buildCanvas, UiTheme theme)
        {
            var root = Child(buildCanvas.transform, "ChallengeResult");
            Place(root, root.parent.childCount - 1);
            Stretch(root);
            var view = Ensure<ChallengeResultView>(root.gameObject);

            var window = Child(root, "Window");
            Stretch(window);
            Panel(window.gameObject, theme, UiColorRole.Scrim, blocksInput: true, rounded: false);
            SortedCanvas(window.gameObject, UiKitSceneStyler.WindowSortingOrder);

            var box = Child(window, "Box");
            Rect(box, Center, Center, Center, Vector2.zero, new Vector2(1000f, 660f));
            Panel(box.gameObject, theme, UiColorRole.Surface, blocksInput: true);
            var column = Ensure<VerticalLayoutGroup>(box.gameObject);
            column.padding = new RectOffset(40, 40, 40, 40);
            column.spacing = 20f;
            column.childAlignment = TextAnchor.UpperCenter;
            column.childControlWidth = true;
            column.childControlHeight = true;
            column.childForceExpandWidth = true;
            column.childForceExpandHeight = false;
            FitHeightToContent(box);
            var transition = Transition(window.gameObject, theme, box, startHidden: true);

            var title = BoxText(box, "Title", 0, "Level complete!", 80f, UiTextStyle.Title, UiColorRole.TextPrimary, theme);

            var stars = Child(box, "Stars");
            Place(stars, 1);
            Size(stars.gameObject, -1f, -1f, ResultStarSize, ResultStarSize);
            var starImages = StarRow(stars, ResultStarSize, 24f, theme);
            var starRow = stars.GetComponent<HorizontalLayoutGroup>();
            starRow.childAlignment = TextAnchor.MiddleCenter;

            var newBest = BoxText(box, "NewBest", 2, "New best!", 50f, UiTextStyle.Body, UiColorRole.Accent, theme);
            var info = BoxText(box, "Info", 3, "1 charge used", 44f, UiTextStyle.Caption, UiColorRole.TextSecondary, theme);

            var buttons = Child(box, "Buttons");
            Place(buttons, 4);
            Size(buttons.gameObject, -1f, -1f, theme.ButtonHeight, theme.ButtonHeight);
            var buttonRow = Ensure<HorizontalLayoutGroup>(buttons.gameObject);
            buttonRow.spacing = 24f;
            buttonRow.childAlignment = TextAnchor.MiddleCenter;
            buttonRow.childControlWidth = true;
            buttonRow.childControlHeight = true;
            buttonRow.childForceExpandWidth = false;
            buttonRow.childForceExpandHeight = false;
            var menu = ResultButton(buttons, "MenuButton", 0, "Levels", UiButtonStyle.Secondary, UiIcon.Menu, theme);
            var retry = ResultButton(buttons, "RetryButton", 1, "Retry", UiButtonStyle.Secondary, UiIcon.Retry, theme);
            var next = ResultButton(buttons, "NextButton", 2, "Next", UiButtonStyle.Primary, UiIcon.Next, theme);

            SetRef(view, "window", window.gameObject);
            SetRef(view, "windowTransition", transition);
            SetRef(view, "titleText", title);
            SetRefArray(view, "stars", starImages);
            SetRef(view, "newBestLabel", newBest.gameObject);
            SetRef(view, "infoText", info);
            SetRef(view, "nextButton", next);
            SetRef(view, "retryButton", retry);
            SetRef(view, "menuButton", menu);
            SetActive(window.gameObject, false);
            return view;
        }

        private static Text BoxText(RectTransform box, string name, int index, string placeholder, float height,
            UiTextStyle style, UiColorRole role, UiTheme theme)
        {
            var rect = Child(box, name);
            Place(rect, index);
            Size(rect.gameObject, -1f, -1f, height, height);
            var text = EnsureText(rect.gameObject, placeholder);
            text.alignment = TextAnchor.MiddleCenter;
            ThemeText(text, theme, style, role);
            return text;
        }

        private static Button ResultButton(RectTransform row, string name, int index, string label, UiButtonStyle style, UiIcon icon, UiTheme theme)
        {
            var rect = Child(row, name);
            Place(rect, index);
            Size(rect.gameObject, ResultButtonWidth, ResultButtonWidth, theme.ButtonHeight, theme.ButtonHeight);
            var button = EnsureButton(rect.gameObject, label);
            UiKitStyling.Button(button, theme, style, icon);
            return button;
        }

        /// <summary>Three star images in a centred row (empty stars until the view fills them).</summary>
        private static List<UnityEngine.Object> StarRow(RectTransform row, float size, float spacing, UiTheme theme)
        {
            var layout = Ensure<HorizontalLayoutGroup>(row.gameObject);
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var images = new List<UnityEngine.Object>();
            for (var i = 0; i < ChallengeCardView.MaxStars; i++)
            {
                var star = Child(row, $"Star{i + 1}");
                Place(star, i);
                Size(star.gameObject, size, size, size, size);
                images.Add(Decor(star.gameObject, theme, UiColorRole.TextSecondary, UiIcon.StarEmpty));
            }
            return images;
        }

        /// <summary>SandboxBootstrapper: challenge settings, HUD and result window; SandboxView: target marker.</summary>
        public static void WireSandbox(Scene scene, ChallengeHudView hud, ChallengeResultView result)
        {
            var bootstrapper = FindBehaviour(scene, SandboxBootstrapperType);
            SetRef(bootstrapper, "challengeSettings", AssetDatabase.LoadAssetAtPath<ChallengeSettings>(ChallengeAssetBuilder.SettingsPath));
            SetRef(bootstrapper, "challengeHud", hud);
            SetRef(bootstrapper, "challengeResult", result);
            SetRef(bootstrapper, "sun", FindSun(scene));

            var view = GetRef<SandboxView>(bootstrapper, "sandboxView");
            SetRef(view, "targetMarkerPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(ChallengeAssetBuilder.MarkerPrefabPath));
        }

        // ---------------------------------------------------------------- Helpers

        /// <summary>Image + Button on <paramref name="go"/>, with a "Label" text child when <paramref name="label"/> is set.</summary>
        private static Button EnsureButton(GameObject go, string label)
        {
            Ensure<Image>(go);
            var button = Ensure<Button>(go);
            if (label != null)
            {
                var labelRect = Child(go.transform, "Label");
                EnsureText(labelRect.gameObject, label);
            }
            return button;
        }

        private static Button CreateButton(RectTransform parent, string name, string label) =>
            EnsureButton(Child(parent, name).gameObject, label);

        /// <summary>A Text component; the placeholder is written only when the text is created (views set it at runtime).</summary>
        private static Text EnsureText(GameObject go, string placeholder)
        {
            var text = go.GetComponent<Text>();
            if (text != null) return text;
            text = go.AddComponent<Text>();
            text.text = placeholder;
            return text;
        }

        /// <summary>
        /// Themes a text and keeps its (unused) best-fit maximum at least the font size, as Unity does when it loads a
        /// scene; otherwise a fresh text would change on the next run.
        /// </summary>
        private static void ThemeText(Text text, UiTheme theme, UiTextStyle style, UiColorRole role)
        {
            Text(text, theme, style, role);
            if (text.resizeTextMaxSize < text.fontSize) text.resizeTextMaxSize = text.fontSize;
        }

        private static void SetRefArray(UnityEngine.Object owner, string field, List<UnityEngine.Object> values)
        {
            var serialized = new SerializedObject(owner);
            var property = serialized.FindProperty(field)
                           ?? throw new InvalidOperationException($"{owner.GetType().Name} has no serialized field '{field}'");
            var changed = property.arraySize != values.Count;
            if (changed) property.arraySize = values.Count;
            for (var i = 0; i < values.Count; i++)
            {
                var element = property.GetArrayElementAtIndex(i);
                if (element.objectReferenceValue == values[i]) continue;
                element.objectReferenceValue = values[i];
                changed = true;
            }
            if (changed) serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The scene's directional light (the brightest one if there are several), or null.</summary>
        private static Light FindSun(Scene scene)
        {
            Light sun = null;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var light in root.GetComponentsInChildren<Light>(true))
                    if (light.type == LightType.Directional && (sun == null || light.intensity > sun.intensity)) sun = light;
            return sun;
        }

        private static MonoBehaviour FindBehaviour(Scene scene, string typeName)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour != null && behaviour.GetType().Name == typeName) return behaviour;
            throw new InvalidOperationException($"{scene.name} has no {typeName}");
        }
    }
}
