using System;
using BlastLab.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Editor
{
    /// <summary>
    /// Idempotent building blocks of <see cref="UiKitSceneStyler"/>: each call adds only what is missing and writes
    /// the same values every time, so running the styler again leaves scenes and prefabs unchanged.
    /// </summary>
    internal static class UiKitStyling
    {
        /// <summary>Icon of an icon + label button (reference pixels).</summary>
        public const float IconSize = 52f;
        /// <summary>Icon of a round icon-only button.</summary>
        public const float RoundIconSize = 56f;
        public const float ContentPad = 18f;
        public const float IconGap = 10f;

        public static T Ensure<T>(GameObject go) where T : Component
        {
            var component = go.GetComponent<T>();
            return component != null ? component : go.AddComponent<T>();
        }

        /// <summary>Direct child by name; created (UI layer of the parent) when missing.</summary>
        public static RectTransform Child(Transform parent, string name)
        {
            var existing = parent.Find(name);
            if (existing != null) return (RectTransform)existing;
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        public static void Place(Transform transform, int siblingIndex)
        {
            if (transform.GetSiblingIndex() != siblingIndex) transform.SetSiblingIndex(siblingIndex);
        }

        public static void SetParent(Transform transform, Transform parent)
        {
            if (transform.parent != parent) transform.SetParent(parent, false);
        }

        public static void SetActive(GameObject go, bool active)
        {
            if (go.activeSelf != active) go.SetActive(active);
        }

        public static void Rect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
        }

        /// <summary>Fills the parent, inset by the offsets (offsetMax is usually negative).</summary>
        public static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        public static void Stretch(RectTransform rect) => Stretch(rect, Vector2.zero, Vector2.zero);

        public static LayoutElement Size(GameObject go, float minWidth, float preferredWidth, float minHeight, float preferredHeight)
        {
            var element = Ensure<LayoutElement>(go);
            element.ignoreLayout = false;
            element.minWidth = minWidth;
            element.preferredWidth = preferredWidth;
            element.minHeight = minHeight;
            element.preferredHeight = preferredHeight;
            return element;
        }

        public static void IgnoreLayout(GameObject go) => Ensure<LayoutElement>(go).ignoreLayout = true;

        public static ThemedText Text(Text text, UiTheme theme, UiTextStyle style, UiColorRole role)
        {
            var themed = Ensure<ThemedText>(text.gameObject);
            if (themed.Theme != theme) themed.Theme = theme;
            if (themed.Style != style) themed.Style = style;
            themed.Role = role;
            themed.Apply();
            return themed;
        }

        public static ThemedPanel Panel(GameObject go, UiTheme theme, UiColorRole role, bool blocksInput, bool rounded = true)
        {
            Ensure<Image>(go);
            var panel = Ensure<ThemedPanel>(go);
            if (panel.Theme != theme) panel.Theme = theme;
            if (panel.Role != role) panel.Role = role;
            if (panel.BlocksInput != blocksInput) panel.BlocksInput = blocksInput;
            if (panel.Rounded != rounded) panel.Rounded = rounded;
            panel.Apply();
            return panel;
        }

        public static ThemedImage Decor(GameObject go, UiTheme theme, UiColorRole role, UiIcon icon = UiIcon.None,
            bool useGradient = false, bool tintOwnSprite = true)
        {
            Ensure<Image>(go);
            var image = Ensure<ThemedImage>(go);
            var serialized = new SerializedObject(image);
            serialized.FindProperty("useGradient").boolValue = useGradient;
            serialized.FindProperty("tintOwnSprite").boolValue = tintOwnSprite;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (image.Theme != theme) image.Theme = theme;
            if (image.Role != role) image.Role = role;
            image.Icon = icon;
            image.Apply();
            return image;
        }

        /// <summary>
        /// Styles a button: themed body, an "Icon" child (when <paramref name="icon"/> is set) left of the label,
        /// or a centred icon and a hidden label for <see cref="UiButtonStyle.Icon"/>. The label's rect is laid out
        /// only when <paramref name="layoutLabel"/> is set.
        /// </summary>
        public static ThemedButton Button(Button button, UiTheme theme, UiButtonStyle style, UiIcon icon,
            UiTextStyle labelStyle = UiTextStyle.Body, bool layoutLabel = true, Image outline = null)
        {
            var themed = Ensure<ThemedButton>(button.gameObject);
            if (themed.Theme != theme) themed.Theme = theme;
            if (themed.Style != style) themed.Style = style;
            var iconOnly = style == UiButtonStyle.Icon;

            Image iconImage = null;
            if (icon != UiIcon.None)
            {
                var iconRect = Child(button.transform, "Icon");
                iconImage = Ensure<Image>(iconRect.gameObject);
                iconImage.raycastTarget = false;
                iconImage.preserveAspect = true;
                if (iconOnly)
                {
                    var center = new Vector2(0.5f, 0.5f);
                    Rect(iconRect, center, center, center, Vector2.zero, new Vector2(RoundIconSize, RoundIconSize));
                }
                else
                {
                    var left = new Vector2(0f, 0.5f);
                    Rect(iconRect, left, left, left, new Vector2(ContentPad, 0f), new Vector2(IconSize, IconSize));
                }
            }

            ThemedText label = null;
            var labelText = FindLabel(button);
            if (labelText != null)
            {
                var themedLabel = Text(labelText, theme, labelStyle, theme.ContentRoleOf(style));
                SetActive(labelText.gameObject, !iconOnly);
                if (!iconOnly)
                {
                    label = themedLabel;
                    if (layoutLabel)
                    {
                        var leftInset = icon != UiIcon.None ? ContentPad + IconSize + IconGap : ContentPad;
                        Stretch(labelText.rectTransform, new Vector2(leftInset, 0f), new Vector2(-ContentPad, 0f));
                        labelText.alignment = TextAnchor.MiddleCenter;
                        labelText.horizontalOverflow = HorizontalWrapMode.Wrap;
                    }
                }
            }

            themed.SetParts(iconImage, label, outline != null ? outline : themed.Outline);
            themed.SetIcon(icon);
            themed.Apply();
            return themed;
        }

        /// <summary>A round icon-only button of the theme's button height.</summary>
        public static ThemedButton IconButton(Button button, UiTheme theme, UiIcon icon)
        {
            var rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(theme.ButtonHeight, theme.ButtonHeight);
            return Button(button, theme, UiButtonStyle.Icon, icon);
        }

        public static Text FindLabel(Button button)
        {
            var named = button.transform.Find("Label");
            var text = named != null ? named.GetComponent<Text>() : null;
            return text != null ? text : button.GetComponentInChildren<Text>(true);
        }

        /// <summary>A nested canvas (one per window or frequently changing widget) so its rebuilds stay local.</summary>
        public static Canvas NestedCanvas(GameObject go, bool raycaster)
        {
            var canvas = Ensure<Canvas>(go);
            canvas.overrideSorting = false;
            if (raycaster) Ensure<GraphicRaycaster>(go);
            return canvas;
        }

        /// <summary>
        /// A nested canvas with its own sorting order: drawn (and hit-tested) above every canvas of a lower order,
        /// whatever its place in the hierarchy — used by modal windows so their scrim covers all other UI.
        /// </summary>
        public static Canvas SortedCanvas(GameObject go, int sortingOrder)
        {
            var canvas = Ensure<Canvas>(go);
            // Through the serialized fields: the Canvas.overrideSorting setter is ignored while the window is inactive
            // (an inactive canvas counts as a root canvas).
            var serialized = new SerializedObject(canvas);
            serialized.FindProperty("m_OverrideSorting").boolValue = true;
            serialized.FindProperty("m_SortingOrder").intValue = sortingOrder;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Ensure<GraphicRaycaster>(go);
            return canvas;
        }

        /// <summary>A window box that grows to its vertical layout (no empty space under the last row).</summary>
        public static void FitHeightToContent(RectTransform box)
        {
            var fitter = Ensure<ContentSizeFitter>(box.gameObject);
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        public static ScreenTransition Transition(GameObject go, UiTheme theme, RectTransform panel, bool startHidden)
        {
            Ensure<CanvasGroup>(go);
            var transition = Ensure<ScreenTransition>(go);
            var serialized = new SerializedObject(transition);
            serialized.FindProperty("theme").objectReferenceValue = theme;
            serialized.FindProperty("panel").objectReferenceValue = panel;
            serialized.FindProperty("startHidden").boolValue = startHidden;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return transition;
        }

        public static T GetRef<T>(UnityEngine.Object owner, string field) where T : UnityEngine.Object
        {
            var property = new SerializedObject(owner).FindProperty(field)
                           ?? throw new InvalidOperationException($"{owner.GetType().Name} has no serialized field '{field}'");
            return property.objectReferenceValue as T;
        }

        public static void SetRef(UnityEngine.Object owner, string field, UnityEngine.Object value)
        {
            var serialized = new SerializedObject(owner);
            var property = serialized.FindProperty(field)
                           ?? throw new InvalidOperationException($"{owner.GetType().Name} has no serialized field '{field}'");
            if (property.objectReferenceValue == value) return;
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void RemoveOutlineEffect(GameObject go)
        {
            // The text now sits on a themed panel; the hard-coded black outline is no longer needed.
            var outline = go.GetComponent<Outline>();
            if (outline != null) UnityEngine.Object.DestroyImmediate(outline);
        }

        /// <summary>
        /// Safety net after the hand-made rules: every button and text gets the kit (Secondary / Body) and every
        /// themed component points at <paramref name="theme"/>.
        /// </summary>
        public static void Finish(GameObject root, UiTheme theme)
        {
            foreach (var button in root.GetComponentsInChildren<Button>(true))
                if (button.GetComponent<ThemedButton>() == null) Button(button, theme, UiButtonStyle.Secondary, UiIcon.None);

            foreach (var text in root.GetComponentsInChildren<Text>(true))
                if (text.GetComponent<ThemedText>() == null) Text(text, theme, UiTextStyle.Body, UiColorRole.TextPrimary);

            foreach (var element in root.GetComponentsInChildren<ThemedElement>(true))
                if (element.Theme != theme) element.Theme = theme;

            foreach (var transition in root.GetComponentsInChildren<ScreenTransition>(true))
                if (transition.Theme != theme) SetRef(transition, "theme", theme);
        }
    }
}
