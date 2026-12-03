using UnityEngine;
using UnityEngine.Rendering;

namespace BlastLab.Presentation
{
    /// <summary>Renders a camera into a small PNG for save slots. Only the 3D view is captured, not the UI.</summary>
    public static class ThumbnailCapture
    {
        /// <summary>Returns PNG bytes, or null when there is nothing to render with (e.g. batch mode without graphics).</summary>
        public static byte[] Capture(Camera camera, int width, int height)
        {
            if (camera == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;

            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply(false);
                return texture.EncodeToPNG();
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(texture);
            }
        }
    }
}
