using System;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Fade + short slide of a window or screen, in unscaled time (works while the sandbox is paused or slowed).
    /// Show turns input on at once; Hide turns it off at once and deactivates the object when the fade ends.
    /// Runs only while animating (the component disables itself when done) and does not allocate.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class ScreenTransition : MonoBehaviour
    {
        private const float DefaultSeconds = 0.18f;
        private const float DefaultSlide = 40f;

        [SerializeField] private UiTheme theme;
        [Tooltip("Optional: slides up into place while fading in.")]
        [SerializeField] private RectTransform panel;
        [SerializeField] private bool startHidden = true;

        private CanvasGroup group;
        private TransitionProgress progress;
        private Vector2 panelRest;
        private bool initialized;

        /// <summary>Raised when a hide animation has finished and the object was deactivated.</summary>
        public event Action Hidden;

        /// <summary>True from the moment Show is called until Hide is called (not only when fully visible).</summary>
        public bool IsShown => initialized ? progress.Target > 0.5f : gameObject.activeSelf && !startHidden;

        /// <summary>Linear progress, 0 = hidden, 1 = shown.</summary>
        public float Progress => progress.Value;

        public bool IsAnimating => initialized && !progress.IsDone;

        public UiTheme Theme
        {
            get => theme;
            set => theme = value;
        }

        /// <summary>
        /// The sliding part. Safe to change at any time, also mid-animation: the old panel is first put back at its
        /// rest position, then the rest position of the new panel is taken (a panel this component has not moved yet
        /// is at rest) and the current slide offset is applied to it. Assigning the same panel again does nothing,
        /// so an offset position is never captured as the rest position.
        /// </summary>
        public RectTransform Panel
        {
            get => panel;
            set
            {
                if (panel == value) return;
                if (initialized && panel != null) panel.anchoredPosition = panelRest;
                panel = value;
                if (!initialized || panel == null) return;
                panelRest = panel.anchoredPosition;
                ApplyVisual();
            }
        }

        private float Seconds => theme != null ? theme.TransitionSeconds : DefaultSeconds;
        private float Slide => theme != null ? theme.SlideDistance : DefaultSlide;

        private void Awake()
        {
            if (initialized) return; // Show() already set the state before activating the object
            Initialize();
            Snap(!startHidden);
        }

        public void Show()
        {
            if (!initialized) Initialize();
            progress.SetTarget(true);
            group.interactable = true;
            group.blocksRaycasts = true;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            enabled = true;
            ApplyVisual();
        }

        public void Hide()
        {
            if (!initialized) Initialize();
            if (!gameObject.activeSelf)
            {
                progress = new TransitionProgress(false);
                return;
            }
            progress.SetTarget(false);
            group.interactable = false;
            group.blocksRaycasts = false;
            if (!gameObject.activeInHierarchy)
            {
                // A hidden parent would never tick the fade; finish at once.
                Snap(false);
                Hidden?.Invoke();
                return;
            }
            enabled = true;
        }

        /// <summary>Jumps to the end state without animation.</summary>
        public void Snap(bool shown)
        {
            if (!initialized) Initialize();
            progress = new TransitionProgress(shown);
            group.interactable = shown;
            group.blocksRaycasts = shown;
            ApplyVisual();
            enabled = false;
            if (gameObject.activeSelf != shown) gameObject.SetActive(shown);
        }

        private void Update()
        {
            var done = progress.Tick(Time.unscaledDeltaTime, Seconds);
            ApplyVisual();
            if (!done) return;

            enabled = false;
            if (progress.Target > 0.5f) return;
            gameObject.SetActive(false);
            Hidden?.Invoke();
        }

        private void Initialize()
        {
            initialized = true;
            group = GetComponent<CanvasGroup>();
            if (panel != null) panelRest = panel.anchoredPosition;
            progress = new TransitionProgress(gameObject.activeSelf && !startHidden);
        }

        private void ApplyVisual()
        {
            var eased = progress.Eased;
            group.alpha = eased;
            if (panel != null) panel.anchoredPosition = panelRest + new Vector2(0f, -Slide * (1f - eased));
        }
    }
}
