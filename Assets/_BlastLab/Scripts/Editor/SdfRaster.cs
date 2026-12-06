using System;

namespace BlastLab.Editor
{
    /// <summary>
    /// Signed distance helpers for procedurally drawn UI sprites. Distances are in pixels, negative inside.
    /// Shapes are described in a y-down "design" space (origin at the top-left of a cell), the rasteriser flips
    /// them into Unity's bottom-up texture rows. Pure C# math (no UnityEngine), so the output is deterministic
    /// and works in -batchmode -nographics.
    /// </summary>
    public static class SdfRaster
    {
        private const float DegToRad = MathF.PI / 180f;

        // ---------- Primitives ----------

        public static float Circle(float px, float py, float cx, float cy, float radius) =>
            Length(px - cx, py - cy) - radius;

        /// <summary>Axis-aligned box with rounded corners; hw/hh are half sizes, radius ≤ min(hw, hh).</summary>
        public static float RoundedRect(float px, float py, float cx, float cy, float hw, float hh, float radius)
        {
            var qx = MathF.Abs(px - cx) - hw + radius;
            var qy = MathF.Abs(py - cy) - hh + radius;
            var outside = Length(MathF.Max(qx, 0f), MathF.Max(qy, 0f));
            var inside = MathF.Min(MathF.Max(qx, qy), 0f);
            return outside + inside - radius;
        }

        /// <summary>Distance to the segment a–b (zero thickness).</summary>
        public static float Segment(float px, float py, float ax, float ay, float bx, float by)
        {
            var pax = px - ax;
            var pay = py - ay;
            var bax = bx - ax;
            var bay = by - ay;
            var lengthSq = bax * bax + bay * bay;
            var h = lengthSq > 0f ? Clamp01((pax * bax + pay * bay) / lengthSq) : 0f;
            return Length(pax - bax * h, pay - bay * h);
        }

        /// <summary>Thick line with round caps: <paramref name="width"/> is the full stroke width.</summary>
        public static float Capsule(float px, float py, float ax, float ay, float bx, float by, float width) =>
            Segment(px, py, ax, ay, bx, by) - width * 0.5f;

        /// <summary>
        /// Distance to a circular arc centre line (zero thickness). Angles are in degrees in design space:
        /// 0 = right, 90 = down (clockwise on screen). <paramref name="sweepDeg"/> may be negative.
        /// </summary>
        public static float Arc(float px, float py, float cx, float cy, float radius, float startDeg, float sweepDeg)
        {
            if (sweepDeg < 0f)
            {
                startDeg += sweepDeg;
                sweepDeg = -sweepDeg;
            }
            var dx = px - cx;
            var dy = py - cy;
            var angle = MathF.Atan2(dy, dx) / DegToRad;
            var relative = Repeat(angle - startDeg, 360f);
            if (relative <= sweepDeg) return MathF.Abs(Length(dx, dy) - radius);

            var a0 = startDeg * DegToRad;
            var a1 = (startDeg + sweepDeg) * DegToRad;
            var d0 = Length(px - (cx + MathF.Cos(a0) * radius), py - (cy + MathF.Sin(a0) * radius));
            var d1 = Length(px - (cx + MathF.Cos(a1) * radius), py - (cy + MathF.Sin(a1) * radius));
            return MathF.Min(d0, d1);
        }

        /// <summary>Stroked arc with round caps.</summary>
        public static float ArcStroke(float px, float py, float cx, float cy, float radius, float startDeg, float sweepDeg, float width) =>
            Arc(px, py, cx, cy, radius, startDeg, sweepDeg) - width * 0.5f;

        /// <summary>Closed polygon (any winding) from interleaved x,y pairs. Exact distance.</summary>
        public static float Polygon(float px, float py, float[] xy)
        {
            var count = xy.Length / 2;
            var d = float.MaxValue;
            var sign = 1f;
            for (int i = 0, j = count - 1; i < count; j = i, i++)
            {
                var vix = xy[i * 2];
                var viy = xy[i * 2 + 1];
                var vjx = xy[j * 2];
                var vjy = xy[j * 2 + 1];
                var ex = vjx - vix;
                var ey = vjy - viy;
                var wx = px - vix;
                var wy = py - viy;
                var lengthSq = ex * ex + ey * ey;
                var h = lengthSq > 0f ? Clamp01((wx * ex + wy * ey) / lengthSq) : 0f;
                var bx = wx - ex * h;
                var by = wy - ey * h;
                d = MathF.Min(d, bx * bx + by * by);

                var c1 = py >= viy;
                var c2 = py < vjy;
                var c3 = ex * wy > ey * wx;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) sign = -sign;
            }
            return sign * MathF.Sqrt(d);
        }

        [ThreadStatic] private static float[] triangleScratch;

        /// <summary>Triangle from three corners (no allocation after the first call on a thread).</summary>
        public static float Triangle(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            var xy = triangleScratch ??= new float[6];
            xy[0] = ax; xy[1] = ay; xy[2] = bx; xy[3] = by; xy[4] = cx; xy[5] = cy;
            return Polygon(px, py, xy);
        }

        // ---------- Operators ----------

        public static float Union(float a, float b) => MathF.Min(a, b);

        public static float Union(float a, float b, float c) => MathF.Min(a, MathF.Min(b, c));

        public static float Subtract(float shape, float cutter) => MathF.Max(shape, -cutter);

        public static float Intersect(float a, float b) => MathF.Max(a, b);

        /// <summary>Turns a filled shape into an outline of <paramref name="width"/> centred on its edge.</summary>
        public static float Annular(float d, float width) => MathF.Abs(d) - width * 0.5f;

        /// <summary>Outline of <paramref name="width"/> lying fully inside the shape's edge.</summary>
        public static float InnerStroke(float d, float width) => Annular(d + width * 0.5f, width);

        /// <summary>Rotates a point around a centre by <paramref name="degrees"/> (clockwise on screen in design space).</summary>
        public static void Rotate(ref float px, ref float py, float cx, float cy, float degrees)
        {
            var radians = -degrees * DegToRad;
            var cos = MathF.Cos(radians);
            var sin = MathF.Sin(radians);
            var dx = px - cx;
            var dy = py - cy;
            px = cx + dx * cos - dy * sin;
            py = cy + dx * sin + dy * cos;
        }

        /// <summary>Two round-capped strokes meeting at <paramref name="tipX"/>,<paramref name="tipY"/> and opening
        /// backwards from the direction (dirX, dirY) — the arrowhead used by every arrow icon.</summary>
        public static float Chevron(float px, float py, float tipX, float tipY, float dirX, float dirY, float armLength, float width)
        {
            var inv = 1f / Length(dirX, dirY);
            dirX *= inv;
            dirY *= inv;
            const float c = 0.70710678f;
            var ax = tipX - armLength * (dirX * c - dirY * c);
            var ay = tipY - armLength * (dirY * c + dirX * c);
            var bx = tipX - armLength * (dirX * c + dirY * c);
            var by = tipY - armLength * (dirY * c - dirX * c);
            return Union(Capsule(px, py, tipX, tipY, ax, ay, width), Capsule(px, py, tipX, tipY, bx, by, width));
        }

        // ---------- Rasterising ----------

        /// <summary>1-pixel smoothstep anti-aliasing of a distance.</summary>
        public static float Coverage(float distance)
        {
            var t = Clamp01(0.5f - distance);
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Rasterises a shape into an alpha buffer of a texture <paramref name="textureWidth"/> wide (row 0 = bottom).
        /// The rect starts at texture pixel (x, y) and is w×h; the shape is evaluated in design space of that rect
        /// (y down, 0..w × 0..h). With <paramref name="supersample"/> &gt; 1 each pixel averages n×n samples.
        /// Alpha is combined with max, so shapes may share a rect.
        /// </summary>
        public static void Fill(byte[] alpha, int textureWidth, int x, int y, int w, int h, Func<float, float, float> shape, int supersample)
        {
            var n = Math.Max(1, supersample);
            var step = 1f / n;
            var aaScale = n; // distance in final pixels → distance in sample pixels
            var invSamples = 1f / (n * n);
            for (var row = 0; row < h; row++)
            {
                var top = h - row - 1; // design-space row (y down) of this texture row
                for (var col = 0; col < w; col++)
                {
                    var sum = 0f;
                    for (var sy = 0; sy < n; sy++)
                    {
                        var py = top + (sy + 0.5f) * step;
                        for (var sx = 0; sx < n; sx++)
                        {
                            var px = col + (sx + 0.5f) * step;
                            var d = shape(px, py);
                            sum += n == 1 ? Coverage(d) : Clamp01(0.5f - d * aaScale);
                        }
                    }
                    var value = (byte)MathF.Round(Clamp01(sum * invSamples) * 255f);
                    var index = (y + row) * textureWidth + x + col;
                    if (value > alpha[index]) alpha[index] = value;
                }
            }
        }

        // ---------- Math ----------

        public static float Length(float x, float y) => MathF.Sqrt(x * x + y * y);

        public static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        private static float Repeat(float value, float length) => value - MathF.Floor(value / length) * length;
    }
}
