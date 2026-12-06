using System;
using System.Globalization;
using BlastLab.Application;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>One row of the save screen: thumbnail, description and the Save / Load / Delete buttons.</summary>
    public sealed class SaveSlotView : MonoBehaviour
    {
        [Tooltip("UI kit theme: colour of the empty thumbnail placeholder. Set by BlastLab/UI/Apply UI Kit to Scenes.")]
        [SerializeField] private UiTheme theme;
        [SerializeField] private RawImage thumbnail;
        [SerializeField] private Text label;
        [SerializeField] private Button saveButton;
        [SerializeField] private Button loadButton;
        [SerializeField] private Button deleteButton;

        private Texture2D ownedTexture;

        public void Bind(Action save, Action load, Action delete)
        {
            saveButton.onClick.AddListener(() => save());
            loadButton.onClick.AddListener(() => load());
            deleteButton.onClick.AddListener(() => delete());
        }

        /// <summary>Shows the slot. <paramref name="thumbnailPng"/> may be null.</summary>
        public void Show(SaveSlotInfo info, byte[] thumbnailPng)
        {
            label.text = Describe(info);
            saveButton.interactable = info.State != SaveSlotState.FromNewerVersion;
            loadButton.interactable = info.State == SaveSlotState.Saved;
            deleteButton.interactable = info.State != SaveSlotState.Empty;
            SetThumbnail(info.State == SaveSlotState.Saved ? thumbnailPng : null);
        }

        public static string Describe(SaveSlotInfo info)
        {
            var name = $"Slot {info.Slot + 1}";
            switch (info.State)
            {
                case SaveSlotState.Saved:
                    var when = info.SavedAtUtc.ToLocalTime().ToString("dd MMM HH:mm", CultureInfo.InvariantCulture);
                    return $"{name}\n{info.ObjectCount} objects · {when}";
                case SaveSlotState.Damaged: return $"{name}\nDamaged save";
                case SaveSlotState.FromNewerVersion: return $"{name}\nFrom a newer game version";
                default: return $"{name}\nEmpty";
            }
        }

        private void SetThumbnail(byte[] png)
        {
            if (png == null)
            {
                ShowPlaceholder();
                return;
            }

            if (ownedTexture == null) ownedTexture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (!ownedTexture.LoadImage(png))
            {
                ShowPlaceholder();
                return;
            }
            thumbnail.texture = ownedTexture;
            thumbnail.color = Color.white; // the picture in its own colours
        }

        /// <summary>Empty slot: a recessed well in the theme's Surface colour (darker than the raised row).</summary>
        private void ShowPlaceholder()
        {
            thumbnail.texture = null;
            thumbnail.color = theme != null ? theme.Get(UiColorRole.Surface) : Color.clear;
        }

        private void OnDestroy()
        {
            saveButton.onClick.RemoveAllListeners();
            loadButton.onClick.RemoveAllListeners();
            deleteButton.onClick.RemoveAllListeners();
            if (ownedTexture != null) Destroy(ownedTexture);
        }
    }
}
