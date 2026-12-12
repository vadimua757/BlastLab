using System;
using BlastLab.Domain;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// One button in the catalog panel: colour swatch (or icon), name, and the theme's selected look when chosen.
    /// A tap chooses the item (tap placement). Pulling the button up (or dragging it after a short hold) takes the item
    /// out for drag & drop placement; any other drag is passed on to the catalog's scroll view, so scrolling sideways
    /// keeps working.
    /// </summary>
    public sealed class CatalogButtonView : MonoBehaviour, IPointerDownHandler, IInitializePotentialDragHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [SerializeField] private Button button;
        [SerializeField] private ThemedButton themed;
        [SerializeField] private Image swatch;
        [SerializeField] private Text label;

        private PlacementController placement;
        private ScrollRect scroll;
        private float pressTime;
        private bool forwardingToScroll;

        public ObjectId Id { get; private set; }

        /// <summary>Catalog group and category of the item (which tabs list it, see <see cref="CatalogFilter"/>).</summary>
        public CatalogGroup Group { get; private set; }

        public ObjectCategory Category { get; private set; }

        public void Bind(SandboxObjectConfig config, Action<ObjectId> onClick) => Bind(config, onClick, null);

        /// <param name="dragTarget">Controller that takes drags out of the catalog; null disables drag & drop.</param>
        public void Bind(SandboxObjectConfig config, Action<ObjectId> onClick, PlacementController dragTarget)
        {
            Id = new ObjectId(config.Id);
            Group = config.Group;
            Category = config.Category;
            placement = dragTarget;
            scroll = GetComponentInParent<ScrollRect>(true);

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

        public void OnPointerDown(PointerEventData eventData) => pressTime = Time.unscaledTime;

        // Always passed on: the scroll view stops its inertia when a finger goes down.
        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            if (scroll != null) scroll.OnInitializePotentialDrag(eventData);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            eventData.eligibleForClick = false; // a drag is never a tap on the button
            var held = Time.unscaledTime - pressTime;
            var pulledOut = placement != null &&
                            placement.TryBeginCatalogDrag(Id, eventData.position - eventData.pressPosition, held, eventData.position,
                                TouchIdOf(eventData));
            forwardingToScroll = !pulledOut;
            if (forwardingToScroll && scroll != null) scroll.OnBeginDrag(eventData);
        }

        // While the item is out, the placement controller follows the pointer itself.
        public void OnDrag(PointerEventData eventData)
        {
            if (forwardingToScroll && scroll != null) scroll.OnDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (forwardingToScroll && scroll != null) scroll.OnEndDrag(eventData);
            forwardingToScroll = false;
        }

        // Touch id of the finger behind a UI event, -1 for the mouse or pen.
        private static int TouchIdOf(PointerEventData eventData) =>
            eventData is ExtendedPointerEventData extended && extended.pointerType == UIPointerType.Touch ? extended.touchId : -1;

        private void OnDestroy() => button.onClick.RemoveAllListeners();
    }
}
