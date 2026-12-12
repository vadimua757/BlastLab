using System;
using System.Collections.Generic;
using System.Reflection;
using BlastLab.Editor;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BlastLab.Tests
{
    /// <summary>
    /// Audits the styled scenes and the catalog button prefab against the UI kit rules. Read-only: scenes are opened
    /// additively (or reused if already open) and closed without saving; sizes are computed, not laid out.
    /// </summary>
    public class UiKitAuditTests
    {
        private static readonly string[] ScenePaths = { UiKitSceneStyler.MainMenuScenePath, UiKitSceneStyler.SandboxScenePath };

        /// <summary>Presentation MonoBehaviours allowed to keep serialized colours (none today).</summary>
        private static readonly HashSet<Type> ColorFieldExclusions = new HashSet<Type>();

        private readonly List<Scene> openedScenes = new List<Scene>();
        private readonly List<GameObject> roots = new List<GameObject>();
        private GameObject prefabRoot;
        private UiTheme theme;

        [OneTimeSetUp]
        public void OpenAssets()
        {
            theme = AssetDatabase.LoadAssetAtPath<UiTheme>(UiKitSpriteGenerator.ThemePath);
            Assert.IsNotNull(theme, "UiTheme asset exists");

            foreach (var path in ScenePaths)
            {
                var scene = SceneManager.GetSceneByPath(path);
                if (!scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    openedScenes.Add(scene);
                }
                roots.AddRange(scene.GetRootGameObjects());
            }

            prefabRoot = PrefabUtility.LoadPrefabContents(UiKitSceneStyler.CatalogButtonPrefabPath);
            roots.Add(prefabRoot);
        }

        [OneTimeTearDown]
        public void CloseAssets()
        {
            if (prefabRoot != null) PrefabUtility.UnloadPrefabContents(prefabRoot);
            foreach (var scene in openedScenes)
                if (scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            openedScenes.Clear();
            roots.Clear();
        }

        [Test]
        public void EveryButtonIsThemed()
        {
            var problems = new List<string>();
            foreach (var button in All<Button>())
                if (button.GetComponent<ThemedButton>() == null) problems.Add(PathOf(button));
            Assert.IsEmpty(problems, "Buttons without ThemedButton");
        }

        [Test]
        public void EveryTextIsThemedAndHasNoBestFit()
        {
            var problems = new List<string>();
            foreach (var text in All<Text>())
            {
                if (text.GetComponent<ThemedText>() == null) problems.Add(PathOf(text) + ": no ThemedText");
                if (text.resizeTextForBestFit) problems.Add(PathOf(text) + ": best fit");
                if (text.font != theme.Font) problems.Add(PathOf(text) + ": font is not the theme font");
            }
            Assert.IsEmpty(problems);
        }

        [Test]
        public void TouchTargetsAreAtLeastMinTouchSize()
        {
            var min = theme.MinTouchSize - 0.5f;
            var problems = new List<string>();
            foreach (var selectable in All<Selectable>())
            {
                if (!(selectable is Button) && !(selectable is Toggle)) continue;
                var rect = (RectTransform)selectable.transform;
                var width = Extent(rect, 0);
                var height = Extent(rect, 1);
                if (width < min || height < min) problems.Add($"{PathOf(selectable)}: {width:0}x{height:0}");
            }
            Assert.IsEmpty(problems, $"Touch targets below {theme.MinTouchSize}");
        }

        [Test]
        public void CanvasesWithSelectablesHaveRaycasters()
        {
            var problems = new List<string>();
            foreach (var canvas in All<Canvas>())
            {
                var hasSelectable = false;
                foreach (var selectable in canvas.GetComponentsInChildren<Selectable>(true))
                    if (selectable.GetComponentInParent<Canvas>(true) == canvas) hasSelectable = true;
                if (hasSelectable && canvas.GetComponent<GraphicRaycaster>() == null) problems.Add(PathOf(canvas));
            }
            Assert.IsEmpty(problems, "Canvases with buttons but no GraphicRaycaster");
        }

        [Test]
        public void DecorGraphicsDoNotCatchTaps()
        {
            var problems = new List<string>();
            foreach (var image in All<ThemedImage>())
                if (image.Image.raycastTarget) problems.Add(PathOf(image));
            foreach (var text in All<ThemedText>())
                if (text.Text.raycastTarget) problems.Add(PathOf(text));
            foreach (var button in All<ThemedButton>())
            {
                if (button.IconImage != null && button.IconImage.raycastTarget) problems.Add(PathOf(button) + " icon");
                if (button.Outline != null && button.Outline.raycastTarget) problems.Add(PathOf(button) + " outline");
            }
            Assert.IsEmpty(problems, "Decorative graphics with Raycast Target on");
        }

        [Test]
        public void BlockingPanelsKeepRaycastTarget()
        {
            // UiHitTester relies on panel backgrounds: a tap over a panel must not reach the scene.
            var problems = new List<string>();
            foreach (var panel in All<ThemedPanel>())
                if (panel.Image.raycastTarget != panel.BlocksInput) problems.Add(PathOf(panel));
            Assert.IsEmpty(problems);
        }

        [Test]
        public void AllThemedComponentsUseTheThemeAsset()
        {
            var problems = new List<string>();
            foreach (var element in All<ThemedElement>())
                if (element.Theme != theme) problems.Add(PathOf(element));
            foreach (var transition in All<ScreenTransition>())
                if (transition.Theme != theme) problems.Add(PathOf(transition));
            Assert.IsEmpty(problems, $"Not using {UiKitSpriteGenerator.ThemePath}");
        }

        [Test]
        public void ViewsAreWiredToTheKit()
        {
            var problems = new List<string>();
            Wired<ShellView>(problems, "menuTransition");
            Wired<SettingsPanelView>(problems, "windowTransition");
            Wired<SaveLoadPanelView>(problems, "windowTransition");
            Wired<BuildPanelView>(problems, "modeThemed", "slowThemed", "pauseThemed", "hintRoot", "duplicateButton", "trashZone", "tabStrip");
            Wired<TrashZoneView>(problems, "panel");
            Wired<CatalogButtonView>(problems, "themed");
            Wired<ShellView>(problems, "challengesButton", "challengeSelectScreen");
            Wired<ChallengeSelectView>(problems, "backButton");
            Wired<ChallengeCardView>(problems, "button", "nameText", "starsRoot", "lockIcon");
            Wired<ChallengeHudView>(problems, "nameText", "chargesText", "targetsText", "retryButton");
            Wired<ChallengeResultView>(problems, "window", "windowTransition", "titleText", "newBestLabel", "infoText",
                "nextButton", "retryButton", "menuButton");
            Assert.IsEmpty(problems, "Unset UI kit fields");
        }

        [Test]
        public void ChallengeScreens_StartHidden_AndHaveThreeStars()
        {
            var select = Single<ChallengeSelectView>();
            Assert.IsFalse(select.gameObject.activeSelf, "the level list opens from the menu");
            Assert.AreEqual(4, select.CardCount, "one card per level of the catalog");
            Assert.IsFalse(Single<ChallengeHudView>().gameObject.activeSelf, "free sandbox has no level HUD");
            var result = Single<ChallengeResultView>();
            var window = new SerializedObject(result).FindProperty("window").objectReferenceValue as GameObject;
            Assert.IsNotNull(window);
            Assert.IsFalse(window.activeSelf, "the result window opens after an attempt");

            var problems = new List<string>();
            foreach (var card in All<ChallengeCardView>()) StarsOf(card, problems);
            StarsOf(result, problems);
            Assert.IsEmpty(problems);
        }

        private static void StarsOf(Component view, List<string> problems)
        {
            var stars = new SerializedObject(view).FindProperty("stars");
            if (stars.arraySize != ChallengeCardView.MaxStars) problems.Add($"{PathOf(view)}: {stars.arraySize} stars");
            for (var i = 0; i < stars.arraySize; i++)
                if (stars.GetArrayElementAtIndex(i).objectReferenceValue == null) problems.Add($"{PathOf(view)}: star {i} unset");
        }

        [Test]
        public void TrashZoneStartsHiddenAndNeverCatchesTaps()
        {
            var zone = Single<TrashZoneView>();
            Assert.IsFalse(zone.gameObject.activeSelf, "shown only while dragging a placed object");
            foreach (var graphic in zone.GetComponentsInChildren<Graphic>(true))
                Assert.IsFalse(graphic.raycastTarget, $"{PathOf(graphic)} would block the drop under it");
        }

        [Test]
        public void ShellDrawsOverTheSandboxCanvas()
        {
            var shell = Single<ShellView>();
            Assert.AreEqual(UiKitSceneStyler.ShellSortingOrder, shell.GetComponent<Canvas>().sortingOrder);
            var menu = new SerializedObject(shell).FindProperty("menuScreen").objectReferenceValue as GameObject;
            Assert.IsNotNull(menu);
            Assert.AreEqual(shell.transform, menu.transform.parent, "MenuScreen is full screen (outside the safe area)");
            Assert.IsNotNull(menu.GetComponentInChildren<SafeAreaFitter>(true), "menu content keeps a safe area");
        }

        [Test]
        public void MainMenu_HasAVersionCaptionInTheBottomRightOfItsSafeArea()
        {
            var label = Single<VersionLabelView>();
            Assert.AreEqual(UiKitSceneStyler.VersionLabelName, label.name);
            var menu = new SerializedObject(Single<ShellView>()).FindProperty("menuScreen").objectReferenceValue as GameObject;
            Assert.IsNotNull(menu);
            var safeArea = label.transform.parent;
            Assert.IsNotNull(safeArea.GetComponent<SafeAreaFitter>(), "inside the safe area (notches, rounded corners)");
            Assert.AreEqual(menu.transform, safeArea.parent, "part of the menu screen");

            var rect = (RectTransform)label.transform;
            Assert.AreEqual(new Vector2(1f, 0f), rect.anchorMin, "bottom-right corner");
            Assert.AreEqual(new Vector2(1f, 0f), rect.anchorMax);
            var themed = label.GetComponent<ThemedText>();
            Assert.IsNotNull(themed);
            Assert.AreEqual(UiTextStyle.Caption, themed.Style);
            Assert.AreEqual(UiColorRole.TextSecondary, themed.Role);
            Assert.IsFalse(themed.Text.raycastTarget, "does not catch taps");
        }

        [Test]
        public void VersionLabel_FormatsTheVersionWithAV()
        {
            Assert.AreEqual("v0.13.0", VersionLabelView.Format("0.13.0"));
        }

        [Test]
        public void ModalWindows_SortAboveEveryOtherCanvas()
        {
            var windows = Windows();
            Assert.AreEqual(3, windows.Count, "Settings, Saves and the level result");
            var problems = new List<string>();
            foreach (var window in windows)
            {
                var canvas = window.GetComponent<Canvas>();
                if (canvas == null || !canvas.overrideSorting) { problems.Add($"{PathOf(window.transform)}: no own sorting"); continue; }
                if (canvas.sortingOrder != UiKitSceneStyler.WindowSortingOrder) problems.Add($"{PathOf(canvas)}: order {canvas.sortingOrder}");
                if (window.GetComponent<GraphicRaycaster>() == null) problems.Add($"{PathOf(canvas)}: no raycaster");
                foreach (var other in All<Canvas>())
                {
                    if (windows.Contains(other.gameObject)) continue;
                    // Root canvases and nested ones with their own order compete with the window; others draw with their root.
                    var isRoot = other.transform.parent == null || other.transform.parent.GetComponentInParent<Canvas>(true) == null;
                    if ((isRoot || other.overrideSorting) && other.sortingOrder >= canvas.sortingOrder)
                        problems.Add($"{PathOf(other)} (order {other.sortingOrder}) would draw over {PathOf(canvas)}");
                }
            }
            Assert.IsEmpty(problems);
        }

        [Test]
        public void ModalWindows_AreOpaqueBoxesOverAScrim_ThatFitTheirRows()
        {
            var problems = new List<string>();
            foreach (var window in Windows())
            {
                var scrim = window.GetComponent<ThemedPanel>();
                if (scrim == null || scrim.Role != UiColorRole.Scrim) problems.Add($"{PathOf(window.transform)}: no scrim");
                var box = window.transform.Find("Box");
                var panel = box != null ? box.GetComponent<ThemedPanel>() : null;
                if (panel == null) { problems.Add($"{PathOf(window.transform)}: no themed Box"); continue; }
                // The project renders in linear colour space: a 95 % box still shows bright UI behind it at ~25 %
                // brightness, so window boxes must be fully opaque.
                if (theme.Get(panel.Role).a < 1f) problems.Add($"{PathOf(panel)}: role {panel.Role} alpha {theme.Get(panel.Role).a}");
                var fitter = box.GetComponent<ContentSizeFitter>();
                if (fitter == null || fitter.verticalFit != ContentSizeFitter.FitMode.PreferredSize)
                    problems.Add($"{PathOf(panel)}: height does not fit the rows");
                else
                    problems.AddRange(EmptySpaceBelowRows(window, (RectTransform)box));
            }
            Assert.IsEmpty(problems);
        }

        /// <summary>Lays the window out (shown for a moment) and checks that the last row ends at the bottom padding.</summary>
        private static IEnumerable<string> EmptySpaceBelowRows(GameObject window, RectTransform box)
        {
            var wasActive = window.activeSelf;
            window.SetActive(true);
            try
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(box);
                var column = box.GetComponent<VerticalLayoutGroup>();
                var lowest = float.MaxValue;
                foreach (RectTransform child in box)
                {
                    var element = child.GetComponent<LayoutElement>();
                    if (!child.gameObject.activeSelf || (element != null && element.ignoreLayout)) continue;
                    lowest = Mathf.Min(lowest, child.localPosition.y + child.rect.yMin);
                }
                var gap = lowest - box.rect.yMin;
                if (column != null && gap > column.padding.bottom + 2f)
                    return new[] { $"{PathOf(box)}: {gap:0} px empty under the last row (padding {column.padding.bottom})" };
                return Array.Empty<string>();
            }
            finally
            {
                window.SetActive(wasActive);
            }
        }

        [Test]
        public void DisabledButtons_LookMutedNotBrighter()
        {
            // Locked level cards and inactive tools: an opaque body darker than an enabled Secondary button.
            var disabled = theme.Get(UiColorRole.Disabled);
            Assert.AreEqual(1f, disabled.a, "translucent grey looks lighter in linear colour space");
            Assert.Less(UiContrast.RelativeLuminance(disabled), UiContrast.RelativeLuminance(theme.Get(UiColorRole.SurfaceRaised)));
            Assert.Less(UiContrast.RelativeLuminance(disabled), UiContrast.RelativeLuminance(theme.Get(UiColorRole.TextSecondary)),
                "the lock icon stands out on a locked card");
        }

        [Test]
        public void PerformanceOverlay_IsACompactTopRightPanel()
        {
            var overlay = Single<PerformanceOverlayView>();
            var rect = (RectTransform)overlay.transform;
            Assert.AreEqual(Vector2.one, rect.anchorMin, "anchored to the top-right corner");
            Assert.AreEqual(Vector2.one, rect.anchorMax);
            Assert.AreEqual(Vector2.one, rect.pivot);
            var fitter = overlay.GetComponent<ContentSizeFitter>();
            Assert.IsNotNull(fitter, "hugs its content");
            Assert.AreEqual(ContentSizeFitter.FitMode.PreferredSize, fitter.horizontalFit);
            Assert.AreEqual(ContentSizeFitter.FitMode.PreferredSize, fitter.verticalFit);

            LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            Assert.LessOrEqual(rect.rect.width, 640f, "width with the Bench button (reference pixels)");
            Assert.LessOrEqual(rect.rect.height, theme.ButtonHeight + 24f, "one row: stats + Bench");
        }

        private List<GameObject> Windows()
        {
            var windows = new List<GameObject>();
            foreach (var view in All<SettingsPanelView>()) AddWindow(view, windows);
            foreach (var view in All<SaveLoadPanelView>()) AddWindow(view, windows);
            foreach (var view in All<ChallengeResultView>()) AddWindow(view, windows);
            return windows;
        }

        private static void AddWindow(Component view, List<GameObject> windows)
        {
            if (new SerializedObject(view).FindProperty("window").objectReferenceValue is GameObject window) windows.Add(window);
        }

        [Test]
        public void PresentationViewsHaveNoSerializedColors()
        {
            var problems = new List<string>();
            foreach (var type in typeof(ThemedElement).Assembly.GetTypes())
            {
                if (!typeof(MonoBehaviour).IsAssignableFrom(type) || ColorFieldExclusions.Contains(type)) continue;
                for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                    foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (IsSerialized(field) && HoldsColor(field.FieldType, 0))
                            problems.Add($"{type.Name}.{field.Name}");
            }
            Assert.IsEmpty(problems, "Colours belong in UiTheme, not in components");
        }

        private static bool IsSerialized(FieldInfo field) =>
            !field.IsNotSerialized && (field.IsPublic || field.GetCustomAttribute<SerializeField>() != null);

        private static bool HoldsColor(Type type, int depth)
        {
            if (type == typeof(Color) || type == typeof(Color32) || type == typeof(Gradient)) return true;
            if (type.IsArray) return HoldsColor(type.GetElementType(), depth);
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)) return HoldsColor(type.GetGenericArguments()[0], depth);
            // Nested [Serializable] structs/classes of the Presentation assembly, one level deep.
            if (depth > 0 || type.Assembly != typeof(ThemedElement).Assembly || !type.IsDefined(typeof(SerializableAttribute), false)) return false;
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (IsSerialized(field) && HoldsColor(field.FieldType, depth + 1)) return true;
            return false;
        }

        private void Wired<T>(List<string> problems, params string[] fields) where T : Component
        {
            var any = false;
            foreach (var view in All<T>())
            {
                any = true;
                var serialized = new SerializedObject(view);
                foreach (var field in fields)
                    if (serialized.FindProperty(field).objectReferenceValue == null) problems.Add($"{PathOf(view)}.{field}");
            }
            if (!any) problems.Add($"no {typeof(T).Name} found");
        }

        private T Single<T>() where T : Component
        {
            var all = All<T>();
            Assert.AreEqual(1, all.Count, typeof(T).Name);
            return all[0];
        }

        private List<T> All<T>() where T : Component
        {
            var result = new List<T>();
            foreach (var root in roots) result.AddRange(root.GetComponentsInChildren<T>(true));
            return result;
        }

        /// <summary>
        /// Size of a rect along an axis as the layout would make it, without running layout (scenes stay untouched):
        /// driven by a parent layout group → its preferred/expanded size, stretched → part of the parent,
        /// otherwise its own size. Root canvases count as the 1920x1080 reference resolution.
        /// </summary>
        private static float Extent(RectTransform rect, int axis)
        {
            var canvas = rect.GetComponent<Canvas>();
            if (canvas != null && (rect.parent == null || rect.parent.GetComponentInParent<Canvas>(true) == null))
            {
                var scaler = rect.GetComponent<CanvasScaler>();
                return scaler != null ? scaler.referenceResolution[axis] : rect.rect.size[axis];
            }

            var parent = rect.parent as RectTransform;
            var group = parent != null ? parent.GetComponent<HorizontalOrVerticalLayoutGroup>() : null;
            var element = rect.GetComponent<LayoutElement>();
            if (group != null && group.enabled && (element == null || !element.ignoreLayout))
            {
                var controls = axis == 0 ? group.childControlWidth : group.childControlHeight;
                if (!controls) return rect.sizeDelta[axis];
                var alongGroup = (group is HorizontalLayoutGroup) == (axis == 0);
                var expand = axis == 0 ? group.childForceExpandWidth : group.childForceExpandHeight;
                var preferred = Preferred(rect, element, axis);
                if (alongGroup || !expand) return preferred;
                var padding = axis == 0 ? group.padding.horizontal : group.padding.vertical;
                return Mathf.Max(preferred, Extent(parent, axis) - padding);
            }

            var span = rect.anchorMax[axis] - rect.anchorMin[axis];
            if (span <= 0f || parent == null) return rect.sizeDelta[axis];
            return Extent(parent, axis) * span + rect.sizeDelta[axis];
        }

        /// <summary>
        /// Preferred size from the LayoutElement (LayoutUtility returns 0 for inactive objects such as closed windows),
        /// falling back to the layout system for active ones.
        /// </summary>
        private static float Preferred(RectTransform rect, LayoutElement element, int axis)
        {
            if (element != null && element.enabled)
            {
                var size = Mathf.Max(axis == 0 ? element.minWidth : element.minHeight, axis == 0 ? element.preferredWidth : element.preferredHeight);
                if (size >= 0f) return size;
            }
            return LayoutUtility.GetPreferredSize(rect, axis);
        }

        private static string PathOf(Component component)
        {
            var path = component.name;
            for (var t = component.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
            return $"{component.gameObject.scene.name}:{path} ({component.GetType().Name})";
        }
    }
}
