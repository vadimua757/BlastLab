using BlastLab.Application;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// The save screen of the Sandbox: a "Saves" button (build mode only) opens a window with one row per slot.
    /// Saving stores the layout plus a thumbnail from the sandbox camera; loading replaces the layout.
    /// All file work goes through <see cref="LayoutSaveService"/>.
    /// </summary>
    public sealed class SaveLoadPanelView : MonoBehaviour, IBackHandler
    {
        [SerializeField] private Button openButton;
        [SerializeField] private GameObject window;
        [Tooltip("Optional fade/slide of the window (UI kit). Without it the window is simply switched on and off.")]
        [SerializeField] private ScreenTransition windowTransition;
        [SerializeField] private Button closeButton;
        [SerializeField] private SaveSlotView[] slots;
        [SerializeField] private Text statusText;
        [SerializeField] private Camera thumbnailCamera;
        [SerializeField, Min(16)] private int thumbnailWidth = 256;
        [SerializeField, Min(16)] private int thumbnailHeight = 144;

        private LayoutSaveService saves;
        private SandboxBuilder builder;
        private bool available = true;

        /// <summary>True from Open until Close (also while the window is still fading).</summary>
        public bool IsOpen => windowTransition != null ? windowTransition.IsShown : window != null && window.activeSelf;

        public void Initialize(LayoutSaveService saveService, SandboxBuilder sandboxBuilder)
        {
            saves = saveService;
            builder = sandboxBuilder;

            for (var i = 0; i < slots.Length; i++)
            {
                var slot = i;
                slots[i].Bind(() => Save(slot), () => Load(slot), () => Delete(slot));
            }
            openButton.onClick.AddListener(Open);
            closeButton.onClick.AddListener(Close);
            builder.ModeChanged += OnModeChanged;

            HideWindow(instant: true);
            OnModeChanged(builder.Mode);
        }

        private void OnDestroy()
        {
            if (builder == null) return;
            builder.ModeChanged -= OnModeChanged;
            openButton.onClick.RemoveListener(Open);
            closeButton.onClick.RemoveListener(Close);
        }

        /// <summary>Challenge levels have no saves: false hides the "Saves" button and closes the window.</summary>
        public void SetAvailable(bool value)
        {
            available = value;
            if (builder != null) OnModeChanged(builder.Mode);
        }

        public bool IsAvailable => available;

        public void Open()
        {
            if (!available || builder.Mode != SandboxMode.Build) return;
            statusText.text = string.Empty;
            ShowWindow();
            Refresh();
        }

        public void Close() => HideWindow(instant: false);

        /// <summary>Back button (Escape): closes the window if it is open, otherwise lets the game flow handle it.</summary>
        public bool TryHandleBack()
        {
            if (this == null || !IsOpen) return false;
            Close();
            return true;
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

        public void Save(int slot)
        {
            var png = ThumbnailCapture.Capture(thumbnailCamera, thumbnailWidth, thumbnailHeight);
            statusText.text = saves.Save(slot, png, out var error) ? $"Saved to slot {slot + 1}" : error;
            Refresh();
        }

        public void Load(int slot)
        {
            if (!saves.Load(slot, out var skipped, out var error))
            {
                statusText.text = error;
                Refresh();
                return;
            }
            statusText.text = skipped > 0 ? $"Loaded slot {slot + 1} ({skipped} objects did not fit)" : $"Loaded slot {slot + 1}";
            Close();
        }

        public void Delete(int slot)
        {
            saves.Repository.Delete(slot);
            statusText.text = $"Slot {slot + 1} cleared";
            Refresh();
        }

        private void Refresh()
        {
            var infos = saves.Repository.ListSlots();
            for (var i = 0; i < slots.Length && i < infos.Count; i++)
                slots[i].Show(infos[i], infos[i].State == SaveSlotState.Saved ? saves.Repository.LoadThumbnail(i) : null);
        }

        private void OnModeChanged(SandboxMode mode)
        {
            var show = available && mode == SandboxMode.Build;
            openButton.gameObject.SetActive(show);
            if (!show) Close();
        }
    }
}
