using System;
using BlastLab.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Result window of a challenge attempt: title, 0–3 stars, "New best" when the record improved, charges used,
    /// and Next / Retry / Menu. Appears after a short delay in real time (the last debris can still be seen falling),
    /// so it also works in slow motion and pause. Texts come from fixed strings; showing it does not allocate.
    /// </summary>
    public sealed class ChallengeResultView : MonoBehaviour
    {
        // One fixed label per charge count, built once for 0..ChallengeConfig.MaxChargeLimit (a level can never use
        // more), so Show does not allocate; a count past the end is clamped to the last label.
        private static readonly string[] ChargesUsedLabels = BuildChargesUsedLabels(ChallengeConfig.MaxChargeLimit);

        [SerializeField] private GameObject window;
        [Tooltip("Optional fade/slide of the window (UI kit). Without it the window is simply switched on and off.")]
        [SerializeField] private ScreenTransition windowTransition;
        [SerializeField] private Text titleText;
        [Tooltip("Exactly three star images, left to right.")]
        [SerializeField] private ThemedImage[] stars = new ThemedImage[ChallengeCardView.MaxStars];
        [SerializeField] private GameObject newBestLabel;
        [SerializeField] private Text infoText;
        [SerializeField] private Button nextButton;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button menuButton;

        private bool pending;
        private float showAt;
        private bool listening;

        public event Action NextClicked;
        public event Action RetryClicked;
        public event Action MenuClicked;

        /// <summary>True from Show (also during the delay) until Hide.</summary>
        public bool IsShown => pending || WindowVisible;

        /// <summary>True once the window is actually up (after the delay).</summary>
        public bool IsVisible => !pending && WindowVisible;

        public int ShownStars { get; private set; }
        public bool ShowsNewBest => newBestLabel != null && newBestLabel.activeSelf;
        public bool ShowsNext => nextButton != null && nextButton.gameObject.activeSelf;
        public string Title => titleText != null ? titleText.text : string.Empty;
        public Button NextButton => nextButton;
        public Button RetryButton => retryButton;
        public Button MenuButton => menuButton;

        private bool WindowVisible => windowTransition != null ? windowTransition.IsShown : window != null && window.activeSelf;

        private void Awake() => Listen();

        private void OnDestroy()
        {
            if (!listening) return;
            if (nextButton != null) nextButton.onClick.RemoveListener(OnNext);
            if (retryButton != null) retryButton.onClick.RemoveListener(OnRetry);
            if (menuButton != null) menuButton.onClick.RemoveListener(OnMenu);
        }

        /// <summary>Fills the window and opens it after <paramref name="delaySeconds"/> of real time.</summary>
        public void Show(ChallengeResult result, bool improved, bool hasNext, float delaySeconds)
        {
            Listen();
            var completed = result.IsCompleted;
            ShownStars = Mathf.Clamp(result.Stars, 0, ChallengeCardView.MaxStars);
            if (titleText != null) titleText.text = completed ? "Level complete!" : "Not this time";
            for (var i = 0; i < stars.Length; i++)
            {
                if (stars[i] == null) continue;
                var earned = i < ShownStars;
                stars[i].Icon = earned ? UiIcon.Star : UiIcon.StarEmpty;
                stars[i].Role = earned ? UiColorRole.Accent : UiColorRole.TextSecondary;
            }
            if (newBestLabel != null) newBestLabel.SetActive(completed && improved);
            if (infoText != null)
                infoText.text = completed ? ChargesUsedLabels[Mathf.Clamp(result.ChargesUsed, 0, ChargesUsedLabels.Length - 1)] : "Not enough targets went down";
            if (nextButton != null) nextButton.gameObject.SetActive(completed && hasNext);

            if (delaySeconds <= 0f)
            {
                Open();
                return;
            }
            pending = true;
            showAt = Time.unscaledTime + delaySeconds;
            enabled = true;
        }

        /// <summary>Closes the window (and cancels a pending show).</summary>
        public void Hide(bool instant)
        {
            pending = false;
            if (windowTransition == null)
            {
                if (window != null) window.SetActive(false);
            }
            else if (instant) windowTransition.Snap(false);
            else windowTransition.Hide();
        }

        private void Update()
        {
            if (!pending)
            {
                enabled = false;
                return;
            }
            if (Time.unscaledTime < showAt) return;
            Open();
        }

        private void Open()
        {
            pending = false;
            enabled = false;
            if (windowTransition != null) windowTransition.Show();
            else if (window != null) window.SetActive(true);
        }

        private void Listen()
        {
            if (listening) return;
            listening = true;
            if (nextButton != null) nextButton.onClick.AddListener(OnNext);
            if (retryButton != null) retryButton.onClick.AddListener(OnRetry);
            if (menuButton != null) menuButton.onClick.AddListener(OnMenu);
        }

        private void OnNext() => NextClicked?.Invoke();

        private void OnRetry() => RetryClicked?.Invoke();

        private void OnMenu() => MenuClicked?.Invoke();

        private static string[] BuildChargesUsedLabels(int maxCharges)
        {
            var labels = new string[maxCharges + 1];
            labels[0] = "No charges used";
            for (var i = 1; i <= maxCharges; i++) labels[i] = i == 1 ? "1 charge used" : $"{i} charges used";
            return labels;
        }
    }
}
