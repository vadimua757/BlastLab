using System;
using BlastLab.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static BlastLab.Editor.UiKitStyling;

namespace BlastLab.Editor
{
    /// <summary>
    /// Applies the UI kit (<see cref="UiTheme"/> + Themed* components) to the MainMenu and Sandbox scenes and to the
    /// catalog button prefab, and wires the views' UI kit fields. Also builds the challenge screens
    /// (<see cref="UiKitChallengeStyling"/>) after creating missing challenge assets. Idempotent: a second run changes nothing.
    /// Objects are found through the views' serialized fields, so renaming scene objects does not break it.
    /// Headless: -executeMethod BlastLab.Editor.UiKitSceneStyler.Apply
    /// </summary>
    public static class UiKitSceneStyler
    {
        public const string MainMenuScenePath = "Assets/_BlastLab/Scenes/MainMenu.unity";
        public const string SandboxScenePath = "Assets/_BlastLab/Scenes/Sandbox.unity";
        public const string CatalogButtonPrefabPath = "Assets/_BlastLab/Prefabs/UI/CatalogButton.prefab";
        /// <summary>The shell (menu + Back) draws over the Sandbox canvas.</summary>
        public const int ShellSortingOrder = 10;
        /// <summary>Modal windows (Settings, Saves, level result) draw over the shell and every other canvas.</summary>
        public const int WindowSortingOrder = 20;
        /// <summary>Gap between the dev performance overlay and the screen corner (reference pixels).</summary>
        public const float OverlayInset = 20f;
        /// <summary>Stats text width kept while the numbers change, so the overlay does not jitter.</summary>
        public const float OverlayStatsMinWidth = 340f;
        /// <summary>The app version caption in the main menu safe area.</summary>
        public const string VersionLabelName = "VersionLabel";
        /// <summary>The row of catalog tab buttons above the catalog panel.</summary>
        public const string CatalogTabsName = "CatalogTabs";
        /// <summary>Tab button labels, in <see cref="CatalogTab"/> order.</summary>
        public static readonly string[] CatalogTabLabels = { "Усе", "Блоки", "Двір", "Заряди" };

        private const float ToolsWidth = 240f;
        private const float ToolsMargin = 20f;
        private const float WindowCloseInset = 16f;
        private const float SlotButtonWidth = 210f;
        private const float QualityButtonWidth = 440f;
        private const float SliderTrackHalf = 0.12f;
        private const float SliderHandleSize = 64f;
        private const float CheckmarkSize = 72f;
        private const float TrashZoneAnchorY = 0.6f;
        private const float TrashZoneSizeInButtons = 2f;
        private const float TrashIconSize = 96f;
        private const float VersionLabelInset = 16f;
        private const float VersionLabelWidth = 400f;
        private const float VersionLabelHeight = 40f;
        private const float CatalogTabWidth = 220f;
        private const float CatalogTabGap = 12f;

        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 TopRight = new Vector2(1f, 1f);

        [MenuItem("BlastLab/UI/Apply UI Kit to Scenes")]
        public static void ApplyFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var setup = EditorSceneManager.GetSceneManagerSetup();
            Apply();
            if (setup.Length > 0 && Array.TrueForAll(setup, s => !string.IsNullOrEmpty(s.path)))
                EditorSceneManager.RestoreSceneManagerSetup(setup);
        }

        public static void Apply()
        {
            // Sheet + theme first: opening a scene later must not trigger an import that reloads objects.
            UiKitSpriteGenerator.EnsureGenerated();
            ChallengeAssetBuilder.EnsureAssets();
            AssetDatabase.SaveAssets();

            StyleCatalogButtonPrefab();
            StyleScene(MainMenuScenePath, StyleMainMenu);
            StyleScene(SandboxScenePath, StyleSandbox);
            AssetDatabase.SaveAssets();
            Debug.Log("UI kit applied to MainMenu, Sandbox and CatalogButton");
        }

        private static UiTheme LoadTheme()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(UiKitSpriteGenerator.ThemePath);
            if (theme == null) throw new InvalidOperationException($"No UiTheme at {UiKitSpriteGenerator.ThemePath}");
            return theme;
        }

        private static void StyleScene(string path, Action<Scene, UiTheme> style)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single); // FIRST: references loaded earlier may be invalid after it
            var theme = LoadTheme();
            style(scene, theme);
            foreach (var root in scene.GetRootGameObjects()) Finish(root, theme);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static T FindInScene<T>(Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            throw new InvalidOperationException($"{scene.name} has no {typeof(T).Name}");
        }

        // ---------------------------------------------------------------- MainMenu

        private static void StyleMainMenu(Scene scene, UiTheme theme)
        {
            var shell = FindInScene<ShellView>(scene);
            shell.GetComponent<Canvas>().sortingOrder = ShellSortingOrder;

            var menu = (RectTransform)GetRef<GameObject>(shell, "menuScreen").transform;
            var settings = GetRef<SettingsPanelView>(shell, "settingsPanel");
            var playButton = GetRef<Button>(shell, "playButton");
            var settingsButton = GetRef<Button>(settings, "openButton");

            // MenuScreen: full screen (background + scrim reach the screen edges), content inside its own safe area.
            SetParent(menu, shell.transform);
            Place(menu, 0);
            Stretch(menu);

            var background = Child(menu, "Background");
            Place(background, 0);
            // The pre-rendered quarry frame (BlastLab ▸ Capture Menu Background), untinted and covering the screen;
            // the background colour until it is captured.
            MenuBackgroundCapture.ApplyTo(background, theme);

            var scrim = Child(menu, "Scrim");
            Place(scrim, 1);
            Stretch(scrim);
            scrim.anchorMax = new Vector2(1f, 0.5f);
            Decor(scrim.gameObject, theme, UiColorRole.Scrim, useGradient: true);

            var safeArea = Child(menu, "SafeArea");
            Place(safeArea, 2);
            Stretch(safeArea);
            Ensure<SafeAreaFitter>(safeArea.gameObject);

            var title = menu.Find("Title") ?? safeArea.Find("Title");
            if (title != null)
            {
                SetParent(title, safeArea);
                Place(title, 0);
                Text(title.GetComponent<Text>(), theme, UiTextStyle.Title, UiColorRole.TextPrimary);
            }
            SetParent(playButton.transform, safeArea);
            SetParent(settingsButton.transform, safeArea);

            // Settings: a direct child of MenuScreen, drawn last, so its backdrop covers the whole screen.
            SetParent(settings.transform, menu);
            settings.transform.SetAsLastSibling();
            Stretch((RectTransform)settings.transform);

            Button(playButton, theme, UiButtonStyle.Primary, UiIcon.Play);
            Button(settingsButton, theme, UiButtonStyle.Secondary, UiIcon.Settings);
            UiKitChallengeStyling.StyleChallengesButton(shell, safeArea, playButton, settingsButton, theme);
            StyleVersionLabel(safeArea, theme);

            var menuTransition = Transition(menu.gameObject, theme, null, startHidden: false);
            SetRef(shell, "menuTransition", menuTransition);

            IconButton(GetRef<Button>(shell, "backButton"), theme, UiIcon.Back);

            StyleSettings(settings, theme);

            UiKitChallengeStyling.StyleChallengeSelect(shell, theme);
            UiKitChallengeStyling.WireMainMenu(scene, shell);
        }

        /// <summary>
        /// Small "v1.2.3" caption in the bottom-right corner of the menu safe area; <see cref="VersionLabelView"/>
        /// writes the real version at startup (the scene keeps only a placeholder).
        /// </summary>
        private static void StyleVersionLabel(RectTransform safeArea, UiTheme theme)
        {
            var rect = Child(safeArea, VersionLabelName);
            Place(rect, safeArea.childCount - 1);
            Rect(rect, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-VersionLabelInset, VersionLabelInset), new Vector2(VersionLabelWidth, VersionLabelHeight));

            var text = rect.GetComponent<Text>();
            if (text == null)
            {
                text = rect.gameObject.AddComponent<Text>();
                text.text = VersionLabelView.Format("?"); // placeholder; differs from any real version
            }
            text.alignment = TextAnchor.LowerRight;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            Text(text, theme, UiTextStyle.Caption, UiColorRole.TextSecondary);
            // Unity raises the unused best-fit maximum to the font size when it loads a scene; match it so a rerun changes nothing.
            if (text.resizeTextMaxSize < text.fontSize) text.resizeTextMaxSize = text.fontSize;
            Ensure<VersionLabelView>(rect.gameObject);
        }

        private static void StyleSettings(SettingsPanelView settings, UiTheme theme)
        {
            var window = GetRef<GameObject>(settings, "window");
            var box = WindowBox(window);
            var status = GetRef<Text>(settings, "statusText");

            StyleWindow(window, box, status, theme);
            SetRef(settings, "windowTransition", window.GetComponent<ScreenTransition>());
            Text(status, theme, UiTextStyle.Caption, UiColorRole.Danger);

            foreach (Transform child in box)
            {
                var row = child.GetComponent<HorizontalLayoutGroup>();
                if (row == null) continue;
                var rowElement = Ensure<LayoutElement>(child.gameObject);
                rowElement.minHeight = theme.ButtonHeight;
                rowElement.preferredHeight = theme.ButtonHeight;
                foreach (Transform part in child)
                {
                    var label = part.GetComponent<Text>();
                    if (label != null) Text(label, theme, UiTextStyle.Body, UiColorRole.TextPrimary);
                }
            }

            var quality = GetRef<Button>(settings, "qualityButton");
            Button(quality, theme, UiButtonStyle.Secondary, UiIcon.None);
            Size(quality.gameObject, QualityButtonWidth, QualityButtonWidth, theme.ButtonHeight, theme.ButtonHeight);

            StyleSlider(GetRef<Slider>(settings, "volumeSlider"), theme);
            StyleSlider(GetRef<Slider>(settings, "sensitivitySlider"), theme);
            StyleToggle(GetRef<Toggle>(settings, "hapticsToggle"), theme);
            StyleCloseButton(GetRef<Button>(settings, "closeButton"), theme);
        }

        private static void StyleSlider(Slider slider, UiTheme theme)
        {
            var element = Ensure<LayoutElement>(slider.gameObject);
            element.minHeight = theme.MinTouchSize;
            element.preferredHeight = theme.MinTouchSize;

            var trackMin = new Vector2(0f, 0.5f - SliderTrackHalf);
            var trackMax = new Vector2(1f, 0.5f + SliderTrackHalf);

            // Track and handle keep a raycast target: they are what the finger grabs.
            var track = slider.transform.Find("Background") as RectTransform;
            if (track != null)
            {
                Stretch(track);
                track.anchorMin = trackMin;
                track.anchorMax = trackMax;
                Panel(track.gameObject, theme, UiColorRole.SurfaceRaised, blocksInput: true);
            }

            if (slider.fillRect != null)
            {
                var fillArea = (RectTransform)slider.fillRect.parent;
                fillArea.anchorMin = trackMin;
                fillArea.anchorMax = trackMax;
                var fill = slider.fillRect.GetComponent<Image>();
                fill.sprite = theme.PanelSprite;
                fill.type = Image.Type.Sliced;
                Decor(fill.gameObject, theme, UiColorRole.Accent);
            }

            if (slider.handleRect != null)
            {
                var handleArea = (RectTransform)slider.handleRect.parent;
                var handleHalf = SliderHandleSize / theme.MinTouchSize * 0.5f;
                handleArea.anchorMin = new Vector2(0f, 0.5f - handleHalf);
                handleArea.anchorMax = new Vector2(1f, 0.5f + handleHalf);
                slider.handleRect.sizeDelta = new Vector2(SliderHandleSize, 0f);
                Panel(slider.handleRect.gameObject, theme, UiColorRole.TextPrimary, blocksInput: true);
            }
        }

        private static void StyleToggle(Toggle toggle, UiTheme theme)
        {
            Size(toggle.gameObject, theme.MinTouchSize, theme.MinTouchSize, theme.MinTouchSize, theme.MinTouchSize);
            if (toggle.targetGraphic is Image box)
            {
                Stretch(box.rectTransform);
                Panel(box.gameObject, theme, UiColorRole.SurfaceRaised, blocksInput: true);
            }
            if (toggle.graphic is Image check)
            {
                Rect(check.rectTransform, Center, Center, Center, Vector2.zero, new Vector2(CheckmarkSize, CheckmarkSize));
                Decor(check.gameObject, theme, UiColorRole.Accent, UiIcon.Check);
            }
        }

        // ---------------------------------------------------------------- Sandbox

        private static void StyleSandbox(Scene scene, UiTheme theme)
        {
            var build = FindInScene<BuildPanelView>(scene);
            StyleBuildPanel(build, theme);
            StyleSaveLoad(FindInScene<SaveLoadPanelView>(scene), theme);
            StylePerformanceOverlay(FindInScene<PerformanceOverlayView>(scene), theme);

            var safeArea = (RectTransform)build.transform.Find("SafeArea")
                           ?? throw new InvalidOperationException("BuildCanvas has no SafeArea");
            var hud = UiKitChallengeStyling.StyleChallengeHud(safeArea, theme);
            var result = UiKitChallengeStyling.StyleChallengeResult(build.GetComponent<Canvas>(), theme);
            UiKitChallengeStyling.WireSandbox(scene, hud, result);
        }

        private static void StyleBuildPanel(BuildPanelView build, UiTheme theme)
        {
            Panel(GetRef<GameObject>(build, "catalogPanel"), theme, UiColorRole.Surface, blocksInput: true);
            StyleCatalogTabs(build, theme);

            // Tools: a panel hugging the buttons in the bottom-right corner (was a full-height invisible column).
            var undo = GetRef<Button>(build, "undoButton");
            var tools = (RectTransform)undo.transform.parent;
            Rect(tools, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-ToolsMargin, ToolsMargin),
                new Vector2(ToolsWidth, tools.sizeDelta.y));
            Panel(tools.gameObject, theme, UiColorRole.Surface, blocksInput: true);
            var column = tools.GetComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset(12, 12, 12, 12);
            column.spacing = 12f;
            var fitter = Ensure<ContentSizeFitter>(tools.gameObject);
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var saveLoad = tools.GetComponentInParent<Canvas>().GetComponentInChildren<SaveLoadPanelView>(true);
            ToolButton(GetRef<Button>(saveLoad, "openButton"), theme, UiButtonStyle.Secondary, UiIcon.Save);
            var mode = ToolButton(GetRef<Button>(build, "modeButton"), theme, UiButtonStyle.Primary, UiIcon.Launch);
            ToolButton(GetRef<Button>(build, "resetButton"), theme, UiButtonStyle.Secondary, UiIcon.Reset);
            var slow = ToolButton(GetRef<Button>(build, "slowButton"), theme, UiButtonStyle.Secondary, UiIcon.Slow);
            var pause = ToolButton(GetRef<Button>(build, "pauseButton"), theme, UiButtonStyle.Secondary, UiIcon.Pause);
            ToolButton(undo, theme, UiButtonStyle.Secondary, UiIcon.Undo);
            ToolButton(GetRef<Button>(build, "redoButton"), theme, UiButtonStyle.Secondary, UiIcon.Redo);
            var rotate = GetRef<Button>(build, "rotateButton");
            ToolButton(rotate, theme, UiButtonStyle.Secondary, UiIcon.Rotate);
            ToolButton(EnsureDuplicateButton(build, rotate), theme, UiButtonStyle.Secondary, UiIcon.Duplicate);
            ToolButton(GetRef<Button>(build, "deleteButton"), theme, UiButtonStyle.Danger, UiIcon.Delete);
            SetRef(build, "modeThemed", mode);
            SetRef(build, "slowThemed", slow);
            SetRef(build, "pauseThemed", pause);

            var hint = StyleHint(GetRef<Text>(build, "hintText"), theme);
            SetRef(build, "hintRoot", hint);
            StyleTrashZone(build, hint.transform, theme);
        }

        /// <summary>
        /// Catalog tabs: a row of four buttons («Усе / Блоки / Двір / Заряди») right above the catalog panel, aligned to its
        /// left edge. No background: taps between the buttons reach the scene. Fixed sizes (no layout group), so the
        /// scene file is the same after every run.
        /// </summary>
        private static void StyleCatalogTabs(BuildPanelView build, UiTheme theme)
        {
            var catalog = (RectTransform)GetRef<GameObject>(build, "catalogPanel").transform;
            var strip = Child(catalog.parent, CatalogTabsName);
            Place(strip, catalog.GetSiblingIndex() + 1);
            var count = CatalogTabLabels.Length;
            Rect(strip, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(catalog.offsetMin.x, catalog.offsetMax.y + CatalogTabGap),
                new Vector2(count * CatalogTabWidth + (count - 1) * CatalogTabGap, theme.ButtonHeight));

            var tabs = new ThemedButton[count];
            for (var i = 0; i < count; i++)
            {
                var rect = Child(strip, "Tab" + (CatalogTab)i);
                Place(rect, i);
                Rect(rect, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(i * (CatalogTabWidth + CatalogTabGap), 0f),
                    new Vector2(CatalogTabWidth, theme.ButtonHeight));
                Ensure<Image>(rect.gameObject);
                var button = Ensure<Button>(rect.gameObject);

                var label = Ensure<Text>(Child(rect, "Label").gameObject);
                if (label.text != CatalogTabLabels[i]) label.text = CatalogTabLabels[i];
                tabs[i] = Button(button, theme, UiButtonStyle.Secondary, UiIcon.None);
                // Unity raises the unused best-fit maximum to the font size when it loads a scene; match it so a rerun changes nothing.
                if (label.resizeTextMaxSize < label.fontSize) label.resizeTextMaxSize = label.fontSize;
            }

            SetRef(build, "tabStrip", strip.gameObject);
            var serialized = new SerializedObject(build);
            var array = serialized.FindProperty("tabButtons")
                        ?? throw new InvalidOperationException("BuildPanelView has no serialized field 'tabButtons'");
            array.arraySize = count;
            for (var i = 0; i < count; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = tabs[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The Duplicate tool button: a copy of the Rotate button (same size and kit), right after it.</summary>
        private static Button EnsureDuplicateButton(BuildPanelView build, Button rotate)
        {
            var duplicate = GetRef<Button>(build, "duplicateButton");
            if (duplicate == null)
            {
                duplicate = UnityEngine.Object.Instantiate(rotate, rotate.transform.parent);
                duplicate.name = "DuplicateButton";
                SetRef(build, "duplicateButton", duplicate);
            }
            Place(duplicate.transform, rotate.transform.GetSiblingIndex() + 1);

            var label = FindLabel(duplicate);
            // "Duplicate" does not fit the tool column at body size; "Copy" with the Duplicate icon reads the same.
            if (label != null && label.text != "Copy") label.text = "Copy";
            return duplicate;
        }

        /// <summary>
        /// Trash zone for drag and drop: a square panel with the Delete icon at the right side, left of the tools column,
        /// on its own canvas (it changes colour while a dragged object is over it). Hidden until a drag starts.
        /// It never catches taps: the placement controller tests the finger position against its rect.
        /// </summary>
        private static void StyleTrashZone(BuildPanelView build, Transform hint, UiTheme theme)
        {
            var zone = GetRef<TrashZoneView>(build, "trashZone");
            var rect = zone != null ? (RectTransform)zone.transform : Child(hint.parent, "TrashZone");
            SetParent(rect, hint.parent);
            Place(rect, hint.GetSiblingIndex() + 1);

            var anchor = new Vector2(1f, TrashZoneAnchorY);
            var size = theme.ButtonHeight * TrashZoneSizeInButtons;
            Rect(rect, anchor, anchor, new Vector2(1f, 0.5f), new Vector2(-(ToolsWidth + 2f * ToolsMargin), 0f), new Vector2(size, size));
            NestedCanvas(rect.gameObject, raycaster: false);
            var panel = Panel(rect.gameObject, theme, UiColorRole.Surface, blocksInput: false);

            var icon = Child(rect, "Icon");
            Rect(icon, Center, Center, Center, Vector2.zero, new Vector2(TrashIconSize, TrashIconSize));
            Decor(icon.gameObject, theme, UiColorRole.TextPrimary, UiIcon.Delete);

            zone = Ensure<TrashZoneView>(rect.gameObject);
            SetRef(zone, "panel", panel);
            SetRef(build, "trashZone", zone);
            SetActive(rect.gameObject, false);
        }

        private static ThemedButton ToolButton(Button button, UiTheme theme, UiButtonStyle style, UiIcon icon)
        {
            var rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, theme.ButtonHeight);
            return Button(button, theme, style, icon);
        }

        /// <summary>
        /// The hint becomes a small panel that hugs its text, on its own canvas (it changes often, the HUD does not).
        /// The panel is a new "Hint" object; the text moves into it as "Text".
        /// </summary>
        private static GameObject StyleHint(Text hintText, UiTheme theme)
        {
            var textRect = hintText.rectTransform;
            var current = textRect.parent;
            RectTransform hint;
            if (current.name == "Hint" && current.GetComponent<ThemedPanel>() != null)
            {
                hint = (RectTransform)current;
            }
            else
            {
                hint = (RectTransform)new GameObject("Hint", typeof(RectTransform)) { layer = textRect.gameObject.layer }.transform;
                hint.SetParent(current, false);
                hint.SetSiblingIndex(textRect.GetSiblingIndex());
                SetActive(hint.gameObject, hintText.gameObject.activeSelf);
                textRect.SetParent(hint, false);
                textRect.name = "Text";
                SetActive(hintText.gameObject, true);
            }

            var top = new Vector2(0.5f, 1f);
            Rect(hint, top, top, top, new Vector2(0f, -40f), hint.sizeDelta);
            NestedCanvas(hint.gameObject, raycaster: false);
            Panel(hint.gameObject, theme, UiColorRole.Surface, blocksInput: false);
            var row = Ensure<HorizontalLayoutGroup>(hint.gameObject);
            row.padding = new RectOffset(32, 32, 14, 14);
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            var fitter = Ensure<ContentSizeFitter>(hint.gameObject);
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RemoveOutlineEffect(hintText.gameObject);
            Text(hintText, theme, UiTextStyle.Caption, UiColorRole.TextPrimary);
            hintText.alignment = TextAnchor.MiddleCenter;
            hintText.horizontalOverflow = HorizontalWrapMode.Overflow;
            return hint.gameObject;
        }

        private static void StyleSaveLoad(SaveLoadPanelView saveLoad, UiTheme theme)
        {
            var window = GetRef<GameObject>(saveLoad, "window");
            var box = WindowBox(window);
            var status = GetRef<Text>(saveLoad, "statusText");

            StyleWindow(window, box, status, theme);
            SetRef(saveLoad, "windowTransition", window.GetComponent<ScreenTransition>());
            Text(status, theme, UiTextStyle.Caption, UiColorRole.TextSecondary);

            var slots = new SerializedObject(saveLoad).FindProperty("slots");
            for (var i = 0; i < slots.arraySize; i++)
            {
                var slot = slots.GetArrayElementAtIndex(i).objectReferenceValue as SaveSlotView;
                if (slot == null) continue;
                Panel(slot.gameObject, theme, UiColorRole.SurfaceRaised, blocksInput: true);
                SetRef(slot, "theme", theme); // thumbnail placeholder colour
                Text(GetRef<Text>(slot, "label"), theme, UiTextStyle.Body, UiColorRole.TextPrimary);
                SlotButton(GetRef<Button>(slot, "saveButton"), theme, UiButtonStyle.Secondary, UiIcon.Save);
                SlotButton(GetRef<Button>(slot, "loadButton"), theme, UiButtonStyle.Secondary, UiIcon.Load);
                SlotButton(GetRef<Button>(slot, "deleteButton"), theme, UiButtonStyle.Danger, UiIcon.Delete);
            }

            StyleCloseButton(GetRef<Button>(saveLoad, "closeButton"), theme);
        }

        private static void SlotButton(Button button, UiTheme theme, UiButtonStyle style, UiIcon icon)
        {
            Size(button.gameObject, SlotButtonWidth, SlotButtonWidth, theme.ButtonHeight, theme.ButtonHeight);
            Button(button, theme, style, icon);
        }

        /// <summary>
        /// Development builds only: a compact panel in the top-right corner (above the tools column) that hugs the
        /// one-line stats and the Bench button. Own canvas: the stats text changes twice a second.
        /// </summary>
        private static void StylePerformanceOverlay(PerformanceOverlayView overlay, UiTheme theme)
        {
            var rect = (RectTransform)overlay.transform;
            Rect(rect, TopRight, TopRight, TopRight, new Vector2(-OverlayInset, -OverlayInset), rect.sizeDelta);
            NestedCanvas(overlay.gameObject, raycaster: true);
            Panel(overlay.gameObject, theme, UiColorRole.Surface, blocksInput: false);
            var row = Ensure<HorizontalLayoutGroup>(overlay.gameObject);
            row.padding = new RectOffset(16, 8, 8, 8);
            row.spacing = 12f;
            row.childAlignment = TextAnchor.MiddleRight;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            var fitter = Ensure<ContentSizeFitter>(overlay.gameObject);
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var stats = GetRef<Text>(overlay, "label");
            Place(stats.transform, 0);
            RemoveOutlineEffect(stats.gameObject);
            Size(stats.gameObject, OverlayStatsMinWidth, -1f, -1f, -1f);
            Text(stats, theme, UiTextStyle.Caption, UiColorRole.TextPrimary);
            stats.alignment = TextAnchor.MiddleLeft;
            stats.horizontalOverflow = HorizontalWrapMode.Overflow;
            stats.verticalOverflow = VerticalWrapMode.Overflow;

            var bench = GetRef<Button>(overlay, "benchButton");
            Place(bench.transform, 1);
            Size(bench.gameObject, 160f, 160f, theme.ButtonHeight, theme.ButtonHeight);
            Button(bench, theme, UiButtonStyle.Secondary, UiIcon.None, UiTextStyle.Caption);
        }

        // ---------------------------------------------------------------- Windows (Settings, Saves)

        private static RectTransform WindowBox(GameObject window)
        {
            var box = window.transform.Find("Box");
            if (box == null && window.transform.childCount > 0) box = window.transform.GetChild(0);
            if (box == null) throw new InvalidOperationException($"{window.name} has no Box");
            return (RectTransform)box;
        }

        /// <summary>
        /// Window = full-screen scrim that swallows taps + its own canvas (sorted above all other UI) and raycaster +
        /// fade/slide of a box that fits its rows.
        /// Direct texts of the box are its title (the status text is styled by the caller).
        /// </summary>
        private static void StyleWindow(GameObject window, RectTransform box, Text status, UiTheme theme)
        {
            // Plain rectangle: a rounded sprite would show rounded corners at the screen edges.
            Panel(window, theme, UiColorRole.Scrim, blocksInput: true, rounded: false);
            SortedCanvas(window, WindowSortingOrder);
            Transition(window, theme, box, startHidden: true);
            Panel(box.gameObject, theme, UiColorRole.Surface, blocksInput: true);
            FitHeightToContent(box);

            foreach (Transform child in box)
            {
                var text = child.GetComponent<Text>();
                if (text != null && text != status) Text(text, theme, UiTextStyle.Title, UiColorRole.TextPrimary);
            }
        }

        /// <summary>Round "X" in the top-right corner of the window box, outside the box's layout.</summary>
        private static void StyleCloseButton(Button close, UiTheme theme)
        {
            IgnoreLayout(close.gameObject);
            Rect((RectTransform)close.transform, TopRight, TopRight, TopRight, new Vector2(-WindowCloseInset, -WindowCloseInset),
                new Vector2(theme.ButtonHeight, theme.ButtonHeight));
            close.transform.SetAsLastSibling();
            IconButton(close, theme, UiIcon.Close);
        }

        // ---------------------------------------------------------------- Catalog button prefab

        private static void StyleCatalogButtonPrefab()
        {
            var theme = LoadTheme();
            var root = PrefabUtility.LoadPrefabContents(CatalogButtonPrefabPath);
            try
            {
                var view = root.GetComponent<CatalogButtonView>();
                var button = GetRef<Button>(view, "button");
                var swatch = GetRef<Image>(view, "swatch");
                var label = GetRef<Text>(view, "label");

                swatch.raycastTarget = false;
                var top = new Vector2(0.5f, 1f);
                Rect(swatch.rectTransform, top, top, top, new Vector2(0f, -14f), new Vector2(88f, 88f));
                Rect(label.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(-12f, 64f));
                label.alignment = TextAnchor.MiddleCenter;

                // Selection outline: drawn over everything, shown only while the item is selected.
                var outlineRect = Child(root.transform, "Outline");
                outlineRect.SetAsLastSibling();
                Stretch(outlineRect);
                var outline = Ensure<Image>(outlineRect.gameObject);
                outline.raycastTarget = false;

                var themed = Button(button, theme, UiButtonStyle.Secondary, UiIcon.None, UiTextStyle.Caption, layoutLabel: false, outline: outline);
                SetRef(view, "themed", themed);
                Finish(root, theme);

                PrefabUtility.SaveAsPrefabAsset(root, CatalogButtonPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
