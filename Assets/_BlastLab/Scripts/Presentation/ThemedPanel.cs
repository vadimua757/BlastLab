using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Panel background of the UI kit (rounded sliced sprite, or a plain rectangle for full-screen scrims).
    /// Panels that should stop taps from reaching the scene keep <see cref="BlocksInput"/> on:
    /// <see cref="UiHitTester"/> relies on their raycast target.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class ThemedPanel : ThemedElement
    {
        [SerializeField] private UiColorRole role = UiColorRole.Surface;
        [SerializeField] private bool blocksInput = true;
        [Tooltip("Off: plain rectangle without a sprite (full-screen scrims must not show rounded corners at the screen edges).")]
        [SerializeField] private bool rounded = true;

        private Image image;

        public UiColorRole Role
        {
            get => role;
            set { role = value; Apply(); }
        }

        public bool BlocksInput
        {
            get => blocksInput;
            set { blocksInput = value; Apply(); }
        }

        public bool Rounded
        {
            get => rounded;
            set { rounded = value; Apply(); }
        }

        public Image Image => image != null ? image : image = GetComponent<Image>();

        protected override void ApplyTheme(UiTheme uiTheme)
        {
            var target = Image;
            if (rounded) SetSprite(target, uiTheme.PanelSprite, Image.Type.Sliced);
            else ClearSprite(target);
            SetColor(target, uiTheme.Get(role));
            SetRaycast(target, blocksInput);
        }
    }
}
