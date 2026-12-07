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
            Wired<BuildPanelView>(problems, "modeThemed", "slowThemed", "pauseThemed", "hintRoot", "duplicateButton", "trashZone");
            Wired<TrashZoneView>(problems, "panel");
            Wired<CatalogButtonView>(problems, "themed");
            Assert.IsEmpty(problems, "Unset UI kit fields");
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
