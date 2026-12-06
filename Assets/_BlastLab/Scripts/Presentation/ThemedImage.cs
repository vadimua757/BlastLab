using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Decorative image of the UI kit: an icon from the sheet, the vertical gradient (scrims) or a slot that keeps
    /// its own sprite (menu background render). Never catches taps.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class ThemedImage : ThemedElement
    {
        [SerializeField] private UiColorRole role = UiColorRole.TextPrimary;
        [Tooltip("Icon from the sheet. None keeps the image's own sprite.")]
        [SerializeField] private UiIcon icon = UiIcon.None;
        [SerializeField] private bool useGradient;
        [Tooltip("Off: an own sprite is shown in its original colours (white tint); the role colour is used only while there is no sprite.")]
        [SerializeField] private bool tintOwnSprite = true;

        private Image image;

        public UiIcon Icon
        {
            get => icon;
            set
            {
                if (icon == value) return;
                icon = value;
                Apply();
            }
        }

        public UiColorRole Role
        {
            get => role;
            set { role = value; Apply(); }
        }

        public Image Image => image != null ? image : image = GetComponent<Image>();

        protected override void ApplyTheme(UiTheme uiTheme)
        {
            var target = Image;
            var ownSprite = true;
            if (useGradient)
            {
                SetSprite(target, uiTheme.GradientSprite, Image.Type.Simple);
                ownSprite = false;
            }
            else if (icon != UiIcon.None)
            {
                SetSprite(target, uiTheme.Icon(icon), Image.Type.Simple);
                if (!target.preserveAspect)
                {
                    target.preserveAspect = true;
                    MarkChanged(target);
                }
                ownSprite = false;
            }

            var color = ownSprite && !tintOwnSprite && target.sprite != null ? Color.white : uiTheme.Get(role);
            SetColor(target, color);
            SetRaycast(target, false);
        }
    }
}
