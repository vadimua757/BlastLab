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
    public sealed class SaveLoadPanelView : MonoBehaviour
    {
        [SerializeField] private Button openButton;
        [SerializeField] private GameObject window;
        [SerializeField] private Button closeButton;
        [SerializeField] private SaveSlotView[] slots;
        [SerializeField] private Text statusText;
        [SerializeField] private Camera thumbnailCamera;
        [SerializeField, Min(16)] private int thumbnailWidth = 256;
        [SerializeField, Min(16)] private int thumbnailHeight = 144;

        private LayoutSaveService saves;
        private SandboxBuilder builder;

        public bool IsOpen => window != null && window.activeSelf;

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

            window.SetActive(false);
            OnModeChanged(builder.Mode);
        }

        private void OnDestroy()
        {
            if (builder == null) return;
            builder.ModeChanged -= OnModeChanged;
            openButton.onClick.RemoveListener(Open);
            closeButton.onClick.RemoveListener(Close);
        }

        public void Open()
        {
            if (builder.Mode != SandboxMode.Build) return;
            statusText.text = string.Empty;
            window.SetActive(true);
            Refresh();
        }

        public void Close() => window.SetActive(false);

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
            var building = mode == SandboxMode.Build;
            openButton.gameObject.SetActive(building);
            if (!building) Close();
        }
    }
}
