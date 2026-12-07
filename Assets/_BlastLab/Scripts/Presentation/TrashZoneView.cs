using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// The trash zone at the screen edge: a themed panel with the Delete icon that turns to the danger colour while a
    /// dragged object is over it. It never catches taps (hit testing is done by <see cref="Contains"/>).
    /// Changes the look only when the state changes, so dragging over it does not rebuild the canvas every frame.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class TrashZoneView : MonoBehaviour, ITrashZone
    {
        [SerializeField] private ThemedPanel panel;

        private RectTransform rect;
        private Canvas canvas;
        private bool highlighted;

        public bool IsVisible => gameObject.activeSelf;

        public bool IsHighlighted => highlighted;

        public bool Contains(Vector2 screenPosition)
        {
            if (!gameObject.activeInHierarchy) return false;
            if (rect == null) rect = (RectTransform)transform;
            if (canvas == null) canvas = GetComponentInParent<Canvas>();
            var root = canvas != null ? canvas.rootCanvas : null;
            var eventCamera = root == null || root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            return RectTransformUtility.RectangleContainsScreenPoint(rect, screenPosition, eventCamera);
        }

        public void SetVisible(bool visible)
        {
            if (!visible) SetHighlighted(false);
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        }

        public void SetHighlighted(bool value)
        {
            if (highlighted == value) return;
            highlighted = value;
            if (panel != null) panel.Role = value ? UiColorRole.Danger : UiColorRole.Surface;
        }
    }
}
