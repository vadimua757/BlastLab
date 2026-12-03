using System;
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
        [SerializeField] private Button closeButton;
        [SerializeField] private Toggle highQualityToggle;
        [SerializeField] private Slider volumeSlider;
        [SerializeField] private Toggle hapticsToggle;
        [SerializeField] private Slider sensitivitySlider;
        [SerializeField] private Text statusText;

        private IPreferencesRepository repository;
        private Action<PlayerPreferences> apply;
        private bool refreshing;

        public PlayerPreferences Current { get; private set; }

        public bool IsOpen => window != null && window.activeSelf;

        public void Initialize(IPreferencesRepository preferencesRepository, PlayerPreferences current, Action<PlayerPreferences> applyPreferences)
        {
            repository = preferencesRepository;
            Current = current;
            apply = applyPreferences;

            volumeSlider.minValue = 0f;
            volumeSlider.maxValue = 1f;
            sensitivitySlider.minValue = PlayerPreferences.MinSensitivity;
            sensitivitySlider.maxValue = PlayerPreferences.MaxSensitivity;

            openButton.onClick.AddListener(Open);
            closeButton.onClick.AddListener(Close);
            highQualityToggle.onValueChanged.AddListener(OnToggleChanged);
            hapticsToggle.onValueChanged.AddListener(OnToggleChanged);
            volumeSlider.onValueChanged.AddListener(OnSliderChanged);
            sensitivitySlider.onValueChanged.AddListener(OnSliderChanged);

            window.SetActive(false);
        }

        private void OnDestroy()
        {
            if (repository == null) return;
            openButton.onClick.RemoveListener(Open);
            closeButton.onClick.RemoveListener(Close);
            highQualityToggle.onValueChanged.RemoveAllListeners();
            hapticsToggle.onValueChanged.RemoveAllListeners();
            volumeSlider.onValueChanged.RemoveAllListeners();
            sensitivitySlider.onValueChanged.RemoveAllListeners();
        }

        public void Open()
        {
            refreshing = true;
            highQualityToggle.isOn = Current.HighQuality;
            volumeSlider.value = Current.Volume;
            hapticsToggle.isOn = Current.Haptics;
            sensitivitySlider.value = Current.CameraSensitivity;
            refreshing = false;
            statusText.text = string.Empty;
            window.SetActive(true);
        }

        /// <summary>Closes the window and saves. A failed save keeps the window open with the reason.</summary>
        public void Close()
        {
            if (!repository.TrySave(Current, out var error))
            {
                statusText.text = error;
                return;
            }
            window.SetActive(false);
        }

        private void OnToggleChanged(bool _) => OnControlChanged();

        private void OnSliderChanged(float _) => OnControlChanged();

        private void OnControlChanged()
        {
            if (refreshing) return;
            Current = new PlayerPreferences(highQualityToggle.isOn, volumeSlider.value, hapticsToggle.isOn, sensitivitySlider.value);
            apply?.Invoke(Current);
        }
    }
}
