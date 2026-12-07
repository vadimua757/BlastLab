using BlastLab.Application;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// The part of the screen (viewport rect, 0..1, origin bottom-left) that UI panels leave free for the scene, so
    /// the camera can frame a level where the player sees it. Lays out the canvases first. Not for per-frame use.
    /// </summary>
    public static class UiViewport
    {
        /// <summary>Smallest free width/height (share of the screen) that is still used; below it the whole screen is.</summary>
        public const float MinFreeSize = 0.25f;

        private static readonly Vector3[] Corners = new Vector3[4];

        /// <summary>Free viewport after removing every active panel of <paramref name="obstacles"/> (nulls are skipped).</summary>
        public static Rect Free(params RectTransform[] obstacles)
        {
            Canvas.ForceUpdateCanvases(); // texts and size fitters set this frame must be laid out before measuring
            var free = new Rect(0f, 0f, 1f, 1f);
            foreach (var obstacle in obstacles)
                if (TryGetViewportRect(obstacle, out var rect)) free = OrbitFraming.Exclude(free, rect);
            return free.width >= MinFreeSize && free.height >= MinFreeSize ? free : new Rect(0f, 0f, 1f, 1f);
        }

        /// <summary>Viewport rect of an active UI element; false when it is null, hidden or the screen has no size.</summary>
        public static bool TryGetViewportRect(RectTransform element, out Rect rect)
        {
            rect = default;
            if (element == null || !element.gameObject.activeInHierarchy || Screen.width <= 0 || Screen.height <= 0) return false;
            var canvas = element.GetComponentInParent<Canvas>();
            if (canvas == null) return false;
            var camera = canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.rootCanvas.worldCamera;

            element.GetWorldCorners(Corners);
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (var i = 0; i < Corners.Length; i++)
            {
                var screen = RectTransformUtility.WorldToScreenPoint(camera, Corners[i]);
                min = Vector2.Min(min, screen);
                max = Vector2.Max(max, screen);
            }
            rect = Rect.MinMaxRect(min.x / Screen.width, min.y / Screen.height, max.x / Screen.width, max.y / Screen.height);
            return rect.width > 0f && rect.height > 0f;
        }
    }
}
