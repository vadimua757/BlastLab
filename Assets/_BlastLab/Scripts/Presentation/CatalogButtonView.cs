using System;
using BlastLab.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>One button in the catalog panel: colour swatch (or icon), name, and the theme's selected look when chosen.</summary>
    public sealed class CatalogButtonView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private ThemedButton themed;
        [SerializeField] private Image swatch;
        [SerializeField] private Text label;

        public ObjectId Id { get; private set; }

        public void Bind(SandboxObjectConfig config, Action<ObjectId> onClick)
        {
            Id = new ObjectId(config.Id);
            // Orbs look alike as icons, so their label also shows the abstract power level.
            label.text = config.Category == ObjectCategory.Charge
                ? $"{config.DisplayName} · Lv {config.ChargePowerLevel}"
                : config.DisplayName;

            if (config.Icon != null)
            {
                swatch.sprite = config.Icon;
                swatch.color = Color.white;
            }
            else
            {
                // No icon yet: show the object's material (texture if it has one, otherwise its colour).
                var renderer = config.Prefab != null ? config.Prefab.GetComponentInChildren<Renderer>() : null;
                var material = renderer != null ? renderer.sharedMaterial : null;
                var texture = material != null ? material.mainTexture as Texture2D : null;
                if (texture != null)
                    swatch.sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                swatch.color = material != null ? material.color : Color.gray;
            }

            var id = Id;
            button.onClick.AddListener(() => onClick(id));
            SetSelected(false);
        }

        public bool IsSelected => themed != null && themed.IsSelected;

        /// <summary>Shows whether this item is the one chosen for placing. Without a themed button (unstyled prefab) nothing changes.</summary>
        public void SetSelected(bool selected)
        {
            if (themed != null) themed.SetSelected(selected);
        }

        private void OnDestroy() => button.onClick.RemoveAllListeners();
    }
}
