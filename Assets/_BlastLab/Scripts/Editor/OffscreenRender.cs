using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlastLab.Editor
{
    /// <summary>
    /// Editor-only helpers for the pre-rendered art tools (menu background, app icon): render a camera into pixels,
    /// resample, save PNG. Needs a graphics device (do not run with -nographics).
    /// </summary>
    internal static class OffscreenRender
    {
        public static bool HasGpu => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// <summary>
        /// Renders <paramref name="camera"/> at <paramref name="width"/> x <paramref name="height"/> and returns
        /// straight-alpha sRGB pixels (bottom row first, as Unity textures).
        /// </summary>
        public static Color[] Render(Camera camera, int width, int height, int msaa = 1)
        {
            if (!HasGpu) throw new InvalidOperationException("No graphics device: run without -nographics.");

            var srpBatcher = GraphicsSettings.useScriptableRenderPipelineBatching;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                antiAliasing = msaa
            };
            var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            try
            {
                // Batch-mode renders can bind one texture for all objects with the SRP Batcher on.
                GraphicsSettings.useScriptableRenderPipelineBatching = false;
                camera.targetTexture = target;
                camera.Render();
                camera.Render(); // the first frame can miss shadows / volume blending
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                return image.GetPixels();
            }
            finally
            {
                RenderTexture.active = previousActive;
                camera.targetTexture = previousTarget;
                GraphicsSettings.useScriptableRenderPipelineBatching = srpBatcher;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        /// <summary>Straight alpha → premultiplied, in place.</summary>
        public static Color[] Premultiply(Color[] pixels)
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                pixels[i] = new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
            }
            return pixels;
        }

        /// <summary>
        /// Area (box) resample of premultiplied pixels — a proper downscale, every source pixel counts.
        /// Upscaling falls back to nearest-ish sampling (not used by the tools).
        /// </summary>
        public static Color[] Resample(Color[] source, int sourceWidth, int sourceHeight, int width, int height)
        {
            var result = new Color[width * height];
            var scaleX = (float)sourceWidth / width;
            var scaleY = (float)sourceHeight / height;
            for (var y = 0; y < height; y++)
            {
                var y0 = y * scaleY;
                var y1 = y0 + scaleY;
                for (var x = 0; x < width; x++)
                {
                    var x0 = x * scaleX;
                    var x1 = x0 + scaleX;
                    var sum = new Color(0f, 0f, 0f, 0f);
                    var weight = 0f;
                    for (var sy = (int)y0; sy < Mathf.Min(sourceHeight, Mathf.CeilToInt(y1)); sy++)
                    {
                        var wy = Mathf.Min(sy + 1, y1) - Mathf.Max(sy, y0);
                        if (wy <= 0f) continue;
                        for (var sx = (int)x0; sx < Mathf.Min(sourceWidth, Mathf.CeilToInt(x1)); sx++)
                        {
                            var wx = Mathf.Min(sx + 1, x1) - Mathf.Max(sx, x0);
                            if (wx <= 0f) continue;
                            sum += source[sy * sourceWidth + sx] * (wx * wy);
                            weight += wx * wy;
                        }
                    }
                    result[y * width + x] = weight > 0f ? sum / weight : sum;
                }
            }
            return result;
        }

        /// <summary>Premultiplied "over": <paramref name="top"/> (same size) drawn over <paramref name="bottom"/>, in place.</summary>
        public static void Over(Color[] bottom, Color[] top)
        {
            for (var i = 0; i < bottom.Length; i++)
            {
                var t = top[i];
                bottom[i] = t + bottom[i] * (1f - t.a);
            }
        }

        /// <summary>Places a premultiplied square image of side <paramref name="size"/> centred on a transparent canvas.</summary>
        public static Color[] Centered(Color[] image, int size, int canvas)
        {
            var result = new Color[canvas * canvas];
            var offset = (canvas - size) / 2;
            for (var y = 0; y < size; y++)
            {
                var ty = y + offset;
                if (ty < 0 || ty >= canvas) continue;
                for (var x = 0; x < size; x++)
                {
                    var tx = x + offset;
                    if (tx < 0 || tx >= canvas) continue;
                    result[ty * canvas + tx] = image[y * size + x];
                }
            }
            return result;
        }

        /// <summary>Saves premultiplied pixels as a straight-alpha PNG (or RGB when <paramref name="alpha"/> is off).</summary>
        public static void SavePng(string path, Color[] premultiplied, int width, int height, bool alpha)
        {
            var texture = new Texture2D(width, height, alpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false);
            try
            {
                var straight = new Color[premultiplied.Length];
                for (var i = 0; i < premultiplied.Length; i++)
                {
                    var c = premultiplied[i];
                    straight[i] = c.a > 1e-5f
                        ? new Color(Mathf.Clamp01(c.r / c.a), Mathf.Clamp01(c.g / c.a), Mathf.Clamp01(c.b / c.a), alpha ? Mathf.Clamp01(c.a) : 1f)
                        : new Color(0f, 0f, 0f, alpha ? 0f : 1f);
                }
                texture.SetPixels(straight);
                texture.Apply();
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
