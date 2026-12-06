using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Button of the UI kit: rounded (or round, for <see cref="UiButtonStyle.Icon"/>) white sprite tinted by the theme,
    /// optional icon and label. A selected button (chosen catalog item, active toggle) gets the accent body and an outline.
    /// <see cref="SetIcon"/> and <see cref="SetSelected"/> do not allocate.
    /// </summary>
    [RequireComponent(typeof(Button), typeof(Image))]
    public sealed class ThemedButton : ThemedElement
    {
        [SerializeField] private UiButtonStyle style = UiButtonStyle.Secondary;
        [SerializeField] private Image iconImage;
        [SerializeField] private UiIcon icon = UiIcon.None;
        [SerializeField] private ThemedText label;
        [Tooltip("Optional child image shown only while the button is selected.")]
        [SerializeField] private Image outline;

        private Button button;
        private Image body;
        private bool selected;

        public UiButtonStyle Style
        {
            get => style;
            set { style = value; Apply(); }
        }

        public UiIcon Icon => icon;
        public bool IsSelected => selected;
        public Button Button => button != null ? button : button = GetComponent<Button>();
        public Image Body => body != null ? body : body = GetComponent<Image>();
        public Image IconImage => iconImage;
        public ThemedText Label => label;
        public Image Outline => outline;

        /// <summary>For tools: connects the child parts (any may be null).</summary>
        public void SetParts(Image iconTarget, ThemedText labelText, Image outlineImage)
        {
            iconImage = iconTarget;
            label = labelText;
            outline = outlineImage;
            Apply();
        }

        public void SetIcon(UiIcon value)
        {
            if (icon == value) return;
            icon = value;
            Apply();
        }

        public void SetSelected(bool value)
        {
            if (selected == value) return;
            selected = value;
            Apply();
        }

        protected override void ApplyTheme(UiTheme uiTheme)
        {
            var target = Body;
            SetSprite(target, style == UiButtonStyle.Icon ? uiTheme.CircleSprite : uiTheme.ButtonSprite,
                style == UiButtonStyle.Icon ? Image.Type.Simple : Image.Type.Sliced);
            // The sprite is white; the button's colour block does the tinting.
            SetColor(target, Color.white);
            SetRaycast(target, true);

            var look = selected ? UiButtonStyle.Primary : style;
            var selectable = Button;
            var selectableChanged = false;
            if (selectable.transition != Selectable.Transition.ColorTint)
            {
                selectable.transition = Selectable.Transition.ColorTint;
                selectableChanged = true;
            }
            if (selectable.targetGraphic != target)
            {
                selectable.targetGraphic = target;
                selectableChanged = true;
            }
            var colors = uiTheme.ButtonColors(look);
            if (selectable.colors != colors)
            {
                selectable.colors = colors;
                selectableChanged = true;
            }
            if (selectableChanged) MarkChanged(selectable);

            var content = uiTheme.ContentRoleOf(look);
            // One restyle of the label, whether the theme, the role or only the palette changed.
            if (label != null) label.ApplyWith(uiTheme, content);

            if (iconImage != null)
            {
                var sprite = uiTheme.Icon(icon);
                var show = sprite != null;
                var iconChanged = false;
                if (show && iconImage.sprite != sprite)
                {
                    iconImage.sprite = sprite;
                    iconChanged = true;
                }
                if (iconImage.enabled != show)
                {
                    iconImage.enabled = show;
                    iconChanged = true;
                }
                if (!iconImage.preserveAspect)
                {
                    iconImage.preserveAspect = true;
                    iconChanged = true;
                }
                if (iconChanged) MarkChanged(iconImage);
                SetColor(iconImage, uiTheme.Get(content));
                SetRaycast(iconImage, false);
            }

            if (outline != null)
            {
                SetSprite(outline, uiTheme.ButtonOutlineSprite, Image.Type.Sliced);
                SetColor(outline, uiTheme.Get(UiColorRole.TextPrimary));
                SetRaycast(outline, false);
                SetActive(outline.gameObject, selected);
            }
        }
    }
}
