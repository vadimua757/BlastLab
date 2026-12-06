using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>Text of the UI kit: theme font, size and colour; no best fit (fixed sizes keep the layout stable).</summary>
    [RequireComponent(typeof(Text))]
    public sealed class ThemedText : ThemedElement
    {
        [SerializeField] private UiTextStyle style = UiTextStyle.Body;
        [SerializeField] private UiColorRole role = UiColorRole.TextPrimary;

        private Text text;

        public UiTextStyle Style
        {
            get => style;
            set { style = value; Apply(); }
        }

        public UiColorRole Role
        {
            get => role;
            set
            {
                if (role == value) return;
                role = value;
                Apply();
            }
        }

        public Text Text => text != null ? text : text = GetComponent<Text>();

        /// <summary>Sets theme and colour role together and restyles exactly once (used by <see cref="ThemedButton"/>).</summary>
        public void ApplyWith(UiTheme uiTheme, UiColorRole colorRole)
        {
            if (Theme != uiTheme) AssignTheme(uiTheme);
            role = colorRole;
            Apply();
        }

        protected override void ApplyTheme(UiTheme uiTheme)
        {
            var target = Text;
            if (uiTheme.Font != null && target.font != uiTheme.Font)
            {
                target.font = uiTheme.Font;
                MarkChanged(target);
            }
            var size = uiTheme.SizeOf(style);
            if (target.fontSize != size)
            {
                target.fontSize = size;
                MarkChanged(target);
            }
            var fontStyle = uiTheme.StyleOf(style);
            if (target.fontStyle != fontStyle)
            {
                target.fontStyle = fontStyle;
                MarkChanged(target);
            }
            if (target.resizeTextForBestFit)
            {
                target.resizeTextForBestFit = false;
                MarkChanged(target);
            }
            SetColor(target, uiTheme.Get(role));
            SetRaycast(target, false);
        }
    }
}
