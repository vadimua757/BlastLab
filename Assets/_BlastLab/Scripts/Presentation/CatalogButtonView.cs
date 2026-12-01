using System;
using BlastLab.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>One button in the catalog panel: colour swatch (or icon), name, and a highlight when chosen.</summary>
    public sealed class CatalogButtonView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Image background;
        [SerializeField] private Image swatch;
        [SerializeField] private Text label;
        [SerializeField] private Color normalColor = new Color(0.15f, 0.16f, 0.19f, 0.9f);
        [SerializeField] private Color highlightColor = new Color(0.95f, 0.55f, 0.15f, 1f);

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
            SetHighlighted(false);
        }

        public void SetHighlighted(bool highlighted) => background.color = highlighted ? highlightColor : normalColor;

        private void OnDestroy() => button.onClick.RemoveAllListeners();
    }
}
