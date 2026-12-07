using System;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// One level card of the challenge list: name, best stars (0–3) and a lock while the level is closed.
    /// A locked card does not react to taps. Restyled only when bound (on opening the list), never per frame.
    /// </summary>
    public sealed class ChallengeCardView : MonoBehaviour
    {
        public const int MaxStars = 3;

        [SerializeField] private Button button;
        [SerializeField] private Text nameText;
        [Tooltip("Exactly three star images, left to right.")]
        [SerializeField] private ThemedImage[] stars = new ThemedImage[MaxStars];
        [SerializeField] private GameObject starsRoot;
        [SerializeField] private GameObject lockIcon;

        private Action<int> clicked;
        private int index;
        private bool listening;

        public int Index => index;
        public bool IsUnlocked { get; private set; }
        public int Stars { get; private set; }
        public string DisplayName => nameText != null ? nameText.text : string.Empty;
        public Button Button => button;

        /// <summary>Shows a level. <paramref name="onClick"/> gets <paramref name="cardIndex"/> when an unlocked card is tapped.</summary>
        public void Bind(int cardIndex, string displayName, int bestStars, bool unlocked, Action<int> onClick)
        {
            index = cardIndex;
            clicked = onClick;
            IsUnlocked = unlocked;
            Stars = Mathf.Clamp(bestStars, 0, MaxStars);

            if (!listening && button != null)
            {
                button.onClick.AddListener(OnClick);
                listening = true;
            }

            if (nameText != null && nameText.text != displayName) nameText.text = displayName;
            for (var i = 0; i < stars.Length; i++)
            {
                if (stars[i] == null) continue;
                var earned = i < Stars;
                stars[i].Icon = earned ? UiIcon.Star : UiIcon.StarEmpty;
                stars[i].Role = earned ? UiColorRole.Accent : UiColorRole.TextSecondary;
            }
            if (starsRoot != null) starsRoot.SetActive(unlocked);
            if (lockIcon != null) lockIcon.SetActive(!unlocked);
            if (button != null) button.interactable = unlocked;
        }

        private void OnDestroy()
        {
            if (listening && button != null) button.onClick.RemoveListener(OnClick);
        }

        private void OnClick()
        {
            if (IsUnlocked) clicked?.Invoke(index);
        }
    }
}
