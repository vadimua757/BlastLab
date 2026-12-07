using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// The UI kit: palette, fonts and sizes, sprites of the generated sheet, icons and window motion.
    /// All themed components read from one asset, so changing a colour here restyles every screen.
    /// </summary>
    [CreateAssetMenu(fileName = "UiTheme", menuName = "BlastLab/UI Theme")]
    public sealed class UiTheme : ScriptableObject
    {
        [Header("Palette")]
        [SerializeField] private Color background = new Color32(0x12, 0x15, 0x1A, 0xFF);
        [SerializeField] private Color surface = new Color32(0x1C, 0x21, 0x28, 0xFF);
        [SerializeField] private Color surfaceRaised = new Color32(0x2A, 0x31, 0x3B, 0xFF);
        [SerializeField] private Color accent = new Color32(0xF2, 0x8C, 0x26, 0xFF);
        [SerializeField] private Color accentPressed = new Color32(0xC8, 0x6C, 0x14, 0xFF);
        [SerializeField] private Color danger = new Color32(0xD6, 0x45, 0x3A, 0xFF);
        [SerializeField] private Color textPrimary = new Color32(0xF2, 0xF4, 0xF7, 0xFF);
        [SerializeField] private Color textSecondary = new Color32(0xA9, 0xB1, 0xBD, 0xFF);
        [SerializeField] private Color textOnAccent = new Color32(0x14, 0x17, 0x1C, 0xFF);
        [Tooltip("Body of a disabled button (locked level card, tools with nothing to act on): opaque and darker than " +
                 "SurfaceRaised, so it reads as muted. Linear colour space: a translucent grey would look lighter instead.")]
        [SerializeField] private Color disabled = new Color32(0x22, 0x27, 0x2E, 0xFF);
        [SerializeField] private Color scrim = new Color32(0x00, 0x00, 0x00, 0x99);

        [Header("Text")]
        [SerializeField] private Font font;
        [SerializeField, Min(8)] private int titleSize = 56;
        [SerializeField, Min(8)] private int bodySize = 34;
        [SerializeField, Min(8)] private int captionSize = 26;
        [SerializeField] private FontStyle titleStyle = FontStyle.Bold;
        [SerializeField] private FontStyle bodyStyle = FontStyle.Normal;
        [SerializeField] private FontStyle captionStyle = FontStyle.Normal;

        [Header("Shapes (reference pixels, 1920x1080)")]
        [SerializeField, Min(0f)] private float panelRadius = 20f;
        [SerializeField, Min(0f)] private float buttonRadius = 16f;
        [SerializeField, Min(1f)] private float minTouchSize = 104f;
        [SerializeField, Min(1f)] private float buttonHeight = 110f;

        [Header("Sprites (generated UI kit sheet)")]
        [SerializeField] private Sprite panelSprite;
        [SerializeField] private Sprite buttonSprite;
        [SerializeField] private Sprite buttonOutlineSprite;
        [SerializeField] private Sprite circleSprite;
        [SerializeField] private Sprite gradientSprite;
        [SerializeField] private IconEntry[] icons = Array.Empty<IconEntry>();

        [Header("Motion")]
        [SerializeField, Min(0f)] private float transitionSeconds = 0.18f;
        [SerializeField, Min(0f)] private float slideDistance = 40f;
        [SerializeField, Min(0f)] private float buttonFadeSeconds = 0.08f;

        private Sprite[] iconLookup;

#if UNITY_EDITOR
        /// <summary>Editor only: raised when the asset is edited, so open scenes restyle at once.</summary>
        public event Action Changed;
#endif

        public Font Font => font;
        public float PanelRadius => panelRadius;
        public float ButtonRadius => buttonRadius;
        public float MinTouchSize => minTouchSize;
        public float ButtonHeight => buttonHeight;
        public Sprite PanelSprite => panelSprite;
        public Sprite ButtonSprite => buttonSprite;
        public Sprite ButtonOutlineSprite => buttonOutlineSprite;
        public Sprite CircleSprite => circleSprite;
        public Sprite GradientSprite => gradientSprite;
        public IReadOnlyList<IconEntry> Icons => icons;
        public float TransitionSeconds => transitionSeconds;
        public float SlideDistance => slideDistance;
        public float ButtonFadeSeconds => buttonFadeSeconds;

        public Color Get(UiColorRole role)
        {
            switch (role)
            {
                case UiColorRole.Background: return background;
                case UiColorRole.Surface: return surface;
                case UiColorRole.SurfaceRaised: return surfaceRaised;
                case UiColorRole.Accent: return accent;
                case UiColorRole.AccentPressed: return accentPressed;
                case UiColorRole.Danger: return danger;
                case UiColorRole.TextPrimary: return textPrimary;
                case UiColorRole.TextSecondary: return textSecondary;
                case UiColorRole.TextOnAccent: return textOnAccent;
                case UiColorRole.Disabled: return disabled;
                case UiColorRole.Scrim: return scrim;
                default: throw new ArgumentOutOfRangeException(nameof(role), role, null);
            }
        }

        public int SizeOf(UiTextStyle style)
        {
            switch (style)
            {
                case UiTextStyle.Title: return titleSize;
                case UiTextStyle.Caption: return captionSize;
                default: return bodySize;
            }
        }

        public FontStyle StyleOf(UiTextStyle style)
        {
            switch (style)
            {
                case UiTextStyle.Title: return titleStyle;
                case UiTextStyle.Caption: return captionStyle;
                default: return bodyStyle;
            }
        }

        /// <summary>Sprite of an icon, or null for <see cref="UiIcon.None"/> and icons missing from the sheet. No allocations after the first call.</summary>
        public Sprite Icon(UiIcon icon)
        {
            if (iconLookup == null) BuildIconLookup();
            var index = (int)icon;
            return index > 0 && index < iconLookup.Length ? iconLookup[index] : null;
        }

        /// <summary>Colour role of the button body for a style (Primary = accent).</summary>
        public UiColorRole BaseRoleOf(UiButtonStyle style)
        {
            switch (style)
            {
                case UiButtonStyle.Primary: return UiColorRole.Accent;
                case UiButtonStyle.Danger: return UiColorRole.Danger;
                default: return UiColorRole.SurfaceRaised;
            }
        }

        /// <summary>Colour role of the label and icon on a button of this style.</summary>
        public UiColorRole ContentRoleOf(UiButtonStyle style) =>
            style == UiButtonStyle.Primary ? UiColorRole.TextOnAccent : UiColorRole.TextPrimary;

        /// <summary>Colour-tint states of a button whose image is white (the sheet sprites are white + alpha).</summary>
        public ColorBlock ButtonColors(UiButtonStyle style)
        {
            var normal = Get(BaseRoleOf(style));
            var pressed = style == UiButtonStyle.Primary ? accentPressed : Scale(normal, 0.8f);
            return new ColorBlock
            {
                normalColor = normal,
                highlightedColor = Color.Lerp(normal, Color.white, 0.12f),
                pressedColor = pressed,
                selectedColor = normal,
                disabledColor = disabled,
                colorMultiplier = 1f,
                fadeDuration = buttonFadeSeconds
            };
        }

        /// <summary>Lists what is missing or inconsistent. Returns true when nothing was added.</summary>
        public bool Validate(List<string> problems)
        {
            var before = problems.Count;
            if (font == null) problems.Add("Font is not set");
            if (panelSprite == null) problems.Add("Panel sprite is not set");
            if (buttonSprite == null) problems.Add("Button sprite is not set");
            if (buttonOutlineSprite == null) problems.Add("Button outline sprite is not set");
            if (circleSprite == null) problems.Add("Circle sprite is not set");
            if (gradientSprite == null) problems.Add("Gradient sprite is not set");
            if (buttonHeight < minTouchSize) problems.Add($"Button height {buttonHeight} is below the touch size {minTouchSize}");
            if (captionSize > bodySize || bodySize > titleSize) problems.Add("Text sizes must grow Caption ≤ Body ≤ Title");

            var seen = new HashSet<UiIcon>();
            foreach (var entry in icons)
            {
                if (entry.Icon == UiIcon.None) problems.Add("Icon entry uses None");
                else if (!seen.Add(entry.Icon)) problems.Add($"Icon {entry.Icon} is listed twice");
                if (entry.Sprite == null) problems.Add($"Icon {entry.Icon} has no sprite");
            }
            foreach (UiIcon icon in Enum.GetValues(typeof(UiIcon)))
                if (icon != UiIcon.None && !seen.Contains(icon)) problems.Add($"Icon {icon} is missing");

            return problems.Count == before;
        }

        /// <summary>For tools and tests: changes one palette colour.</summary>
        public void SetColor(UiColorRole role, Color color)
        {
            switch (role)
            {
                case UiColorRole.Background: background = color; break;
                case UiColorRole.Surface: surface = color; break;
                case UiColorRole.SurfaceRaised: surfaceRaised = color; break;
                case UiColorRole.Accent: accent = color; break;
                case UiColorRole.AccentPressed: accentPressed = color; break;
                case UiColorRole.Danger: danger = color; break;
                case UiColorRole.TextPrimary: textPrimary = color; break;
                case UiColorRole.TextSecondary: textSecondary = color; break;
                case UiColorRole.TextOnAccent: textOnAccent = color; break;
                case UiColorRole.Disabled: disabled = color; break;
                case UiColorRole.Scrim: scrim = color; break;
                default: throw new ArgumentOutOfRangeException(nameof(role), role, null);
            }
            RaiseChanged();
        }

        /// <summary>For the UI kit generator: the sheet sprites and the font.</summary>
        public void SetAssets(Font themeFont, Sprite panel, Sprite button, Sprite buttonOutline, Sprite circle, Sprite gradient)
        {
            font = themeFont;
            panelSprite = panel;
            buttonSprite = button;
            buttonOutlineSprite = buttonOutline;
            circleSprite = circle;
            gradientSprite = gradient;
            RaiseChanged();
        }

        /// <summary>For the UI kit generator and tests: replaces the icon list.</summary>
        public void SetIcons(IconEntry[] entries)
        {
            icons = entries ?? Array.Empty<IconEntry>();
            iconLookup = null;
            RaiseChanged();
        }

        private void OnEnable() => iconLookup = null;

        private void OnValidate()
        {
            iconLookup = null;
            RaiseChanged();
        }

        private void RaiseChanged()
        {
#if UNITY_EDITOR
            Changed?.Invoke();
#endif
        }

        private void BuildIconLookup()
        {
            var lookup = new Sprite[Enum.GetValues(typeof(UiIcon)).Length];
            if (icons != null)
                foreach (var entry in icons)
                {
                    var index = (int)entry.Icon;
                    if (index > 0 && index < lookup.Length && lookup[index] == null) lookup[index] = entry.Sprite;
                }
            iconLookup = lookup;
        }

        private static Color Scale(Color color, float factor) =>
            new Color(color.r * factor, color.g * factor, color.b * factor, color.a);
    }
}
