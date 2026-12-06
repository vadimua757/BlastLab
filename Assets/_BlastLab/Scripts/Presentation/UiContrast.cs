using System;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>WCAG 2 contrast ratio of two sRGB colours (1 = same luminance, 21 = black on white). Alpha is ignored.</summary>
    public static class UiContrast
    {
        public static float Ratio(Color a, Color b)
        {
            var la = RelativeLuminance(a);
            var lb = RelativeLuminance(b);
            var lighter = Math.Max(la, lb);
            var darker = Math.Min(la, lb);
            return (float)((lighter + 0.05) / (darker + 0.05));
        }

        public static double RelativeLuminance(Color color) =>
            0.2126 * ToLinear(color.r) + 0.7152 * ToLinear(color.g) + 0.0722 * ToLinear(color.b);

        private static double ToLinear(float channel)
        {
            double c = Math.Max(0f, Math.Min(1f, channel));
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
    }
}
