using System;
using System.Collections.Generic;
using BlastLab.Application;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Settings window of the main menu: graphics quality, volume, vibration and camera sensitivity.
    /// Changes apply at once through the callback; they are written to disk when the window closes.
    /// </summary>
    public sealed class SettingsPanelView : MonoBehaviour
    {
        [SerializeField] private Button openButton;
        [SerializeField] private GameObject window;
        [Tooltip("Optional fade/slide of the window (UI kit). Without it the window is simply switched on and off.")]
        [SerializeField] private ScreenTransition windowTransition;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button qualityButton;
        [SerializeField] private Text qualityLabel;
        [SerializeField] private Slider volumeSlider;
        [SerializeField] private Toggle hapticsToggle;
        [SerializeField] private Slider sensitivitySlider;
        [SerializeField] private Text statusText;

        private IPreferencesRepository repository;
        private Action<PlayerPreferences> apply;
        private IReadOnlyList<string> qualityLevels;
        private Func<PlayerPreferences, string> resolveQuality;
        private bool refreshing;

        public PlayerPreferences Current { get; private set; }

        /// <summary>True from Open until Close (also while the window is still fading).</summary>
        public bool IsOpen => windowTransition != null ? windowTransition.IsShown : window != null && window.activeSelf;

        /// <param name="levels">Quality levels of this build, cheapest first.</param>
        /// <param name="resolve">Which level a setting gives (shows what Auto uses).</param>
        public void Initialize(IPreferencesRepository preferencesRepository, PlayerPreferences current, Action<PlayerPreferences> applyPreferences,
            IReadOnlyList<string> levels, Func<PlayerPreferences, string> resolve)
        {
            qualityLevels = levels ?? Array.Empty<string>();
            resolveQuality = resolve;
            repository = preferencesRepository;
            Current = current;
            apply = applyPreferences;

            volumeSlider.minValue = 0f;
            volumeSlider.maxValue = 1f;
            sensitivitySlider.minValue = PlayerPreferences.MinSensitivity;
            sensitivitySlider.maxValue = PlayerPreferences.MaxSensitivity;

            openButton.onClick.AddListener(Open);
            closeButton.onClick.AddListener(Close);
            qualityButton.onClick.AddListener(NextQuality);
            hapticsToggle.onValueChanged.AddListener(OnToggleChanged);
            volumeSlider.onValueChanged.AddListener(OnSliderChanged);
            sensitivitySlider.onValueChanged.AddListener(OnSliderChanged);

            HideWindow(instant: true);
        }

        private void OnDestroy()
        {
            if (repository == null) return;
            openButton.onClick.RemoveListener(Open);
            closeButton.onClick.RemoveListener(Close);
            qualityButton.onClick.RemoveListener(NextQuality);
            hapticsToggle.onValueChanged.RemoveAllListeners();
            volumeSlider.onValueChanged.RemoveAllListeners();
            sensitivitySlider.onValueChanged.RemoveAllListeners();
        }

        public void Open()
        {
            Current = repository.Load(); // Auto quality may have saved a new level while the sandbox was open
            refreshing = true;
            RefreshQualityLabel();
            volumeSlider.value = Current.Volume;
            hapticsToggle.isOn = Current.Haptics;
            sensitivitySlider.value = Current.CameraSensitivity;
            refreshing = false;
            statusText.text = string.Empty;
            ShowWindow();
        }

        /// <summary>Closes the window and saves. A failed save keeps the window open with the reason.</summary>
        public void Close()
        {
            if (!repository.TrySave(Current, out var error))
            {
                statusText.text = error;
                return;
            }
            HideWindow(instant: false);
        }

        private void ShowWindow()
        {
            if (windowTransition != null) windowTransition.Show();
            else window.SetActive(true);
        }

        private void HideWindow(bool instant)
        {
            if (windowTransition == null) window.SetActive(false);
            else if (instant) windowTransition.Snap(false);
            else windowTransition.Hide();
        }

        private void NextQuality()
        {
            Current = Current.With(quality: QualityLevels.NextChoice(qualityLevels, Current.Quality));
            apply?.Invoke(Current);
            RefreshQualityLabel();
        }

        private void RefreshQualityLabel()
        {
            var resolved = resolveQuality != null ? resolveQuality(Current) : null;
            qualityLabel.text = Current.IsAutoQuality && resolved != null ? $"Auto ({resolved})" : Current.Quality;
        }

        private void OnToggleChanged(bool _) => OnControlChanged();

        private void OnSliderChanged(float _) => OnControlChanged();

        private void OnControlChanged()
        {
            if (refreshing) return;
            Current = Current.With(volume: volumeSlider.value, haptics: hapticsToggle.isOn, cameraSensitivity: sensitivitySlider.value);
            apply?.Invoke(Current);
        }
    }
}
