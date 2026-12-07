using UnityEngine;

namespace BlastLab.Application
{
    /// <summary>
    /// Level framing maths for the orbit camera: the part of the screen not covered by UI (viewport rects, 0..1,
    /// origin bottom-left), the yaw that looks at the sun-lit side, and the orbit target/distance that put a sphere
    /// inside a given part of the screen. Pure functions, no scene access.
    /// </summary>
    public static class OrbitFraming
    {
        private const int SearchSteps = 40;
        private const int MaxDoublings = 40;

        /// <summary>
        /// Removes an obstacle (a UI panel's viewport rect) from <paramref name="free"/> by cutting it at the side that
        /// keeps the most area: a band along the bottom cuts the bottom, a column at the right cuts the right, and so on.
        /// An obstacle outside <paramref name="free"/> changes nothing.
        /// </summary>
        public static Rect Exclude(Rect free, Rect obstacle)
        {
            if (!free.Overlaps(obstacle) || obstacle.width <= 0f || obstacle.height <= 0f) return free;

            // Remaining size after each of the four possible cuts.
            var keepBelow = obstacle.yMin - free.yMin; // cut from the top: free space below the obstacle
            var keepAbove = free.yMax - obstacle.yMax; // cut from the bottom
            var keepLeft = obstacle.xMin - free.xMin;  // cut from the right
            var keepRight = free.xMax - obstacle.xMax; // cut from the left

            var bestArea = -1f;
            var best = free;
            Consider(Rect.MinMaxRect(free.xMin, free.yMin, free.xMax, obstacle.yMin), keepBelow * free.width, ref best, ref bestArea);
            Consider(Rect.MinMaxRect(free.xMin, obstacle.yMax, free.xMax, free.yMax), keepAbove * free.width, ref best, ref bestArea);
            Consider(Rect.MinMaxRect(free.xMin, free.yMin, obstacle.xMin, free.yMax), keepLeft * free.height, ref best, ref bestArea);
            Consider(Rect.MinMaxRect(obstacle.xMax, free.yMin, free.xMax, free.yMax), keepRight * free.height, ref best, ref bestArea);
            return best;
        }

        private static void Consider(Rect candidate, float area, ref Rect best, ref float bestArea)
        {
            if (candidate.width <= 0f || candidate.height <= 0f || area <= bestArea) return;
            best = candidate;
            bestArea = area;
        }

        /// <summary>
        /// Camera yaw (degrees, Unity Euler Y) that looks the same way the light travels, turned by
        /// <paramref name="sideOffset"/> degrees: the sun is behind/beside the camera, so the visible faces are lit
        /// and shadows fall away from the viewer. A light pointing straight down gives just the offset.
        /// </summary>
        public static float YawWithLightBehind(Vector3 lightForward, float sideOffset)
        {
            var yaw = lightForward.x * lightForward.x + lightForward.z * lightForward.z > 1e-8f
                ? Mathf.Atan2(lightForward.x, lightForward.z) * Mathf.Rad2Deg
                : 0f;
            return Mathf.Repeat(yaw + sideOffset, 360f);
        }

        /// <summary>
        /// Orbit target (on the plane y = <paramref name="targetHeight"/>) and distance for a camera with the given
        /// yaw/pitch and lens so that a sphere (<paramref name="center"/>, <paramref name="radius"/>) is centred in
        /// <paramref name="viewport"/> and fits inside it. Returns false for an empty viewport or a bad lens.
        /// </summary>
        public static bool TrySolve(Vector3 center, float radius, float yaw, float pitch, float verticalFov, float aspect,
            Rect viewport, float targetHeight, out float targetX, out float targetZ, out float distance)
        {
            targetX = center.x;
            targetZ = center.z;
            distance = 0f;
            if (viewport.width <= 0f || viewport.height <= 0f || !(verticalFov > 0f && verticalFov < 180f) || !(aspect > 0f))
                return false;

            var tanV = Mathf.Tan(verticalFov * 0.5f * Mathf.Deg2Rad);
            var tanH = tanV * aspect;
            var xLo = (2f * viewport.xMin - 1f) * tanH;
            var xHi = (2f * viewport.xMax - 1f) * tanH;
            var yLo = (2f * viewport.yMin - 1f) * tanV;
            var yHi = (2f * viewport.yMax - 1f) * tanV;
            var cx = (xLo + xHi) * 0.5f;
            var cy = (yLo + yHi) * 0.5f;
            radius = Mathf.Max(1e-3f, radius);

            // Depth of the sphere centre along the view direction: the smallest one where the sphere fits.
            var low = radius * 1.0001f;
            var high = low;
            for (var i = 0; i < MaxDoublings && !Fits(high, radius, cx, cy, xLo, xHi, yLo, yHi); i++) high *= 2f;
            for (var i = 0; i < SearchSteps; i++)
            {
                var mid = (low + high) * 0.5f;
                if (Fits(mid, radius, cx, cy, xLo, xHi, yLo, yHi)) high = mid;
                else low = mid;
            }
            var depth = high;

            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            var camera = center - rotation * new Vector3(cx * depth, cy * depth, depth);
            var forward = rotation * Vector3.forward;
            // The orbit looks at a point on the target plane: walk the centre ray of the view down to it.
            var along = forward.y < -1e-3f ? (targetHeight - camera.y) / forward.y : depth;
            if (along <= 0f) along = depth;
            var target = camera + forward * along;
            targetX = target.x;
            targetZ = target.z;
            distance = along;
            return true;
        }

        // The sphere seen from the camera covers, per axis, the slopes between the two planes through the camera that
        // touch it; both must lie inside the viewport's slopes.
        private static bool Fits(float depth, float radius, float cx, float cy, float xLo, float xHi, float yLo, float yHi) =>
            AxisFits(depth, radius, cx, xLo, xHi) && AxisFits(depth, radius, cy, yLo, yHi);

        private static bool AxisFits(float depth, float radius, float slope, float lo, float hi)
        {
            var a = slope * depth;
            var b = depth;
            var denominator = b * b - radius * radius;
            if (denominator <= 0f) return false;
            var spread = radius * Mathf.Sqrt(a * a + denominator);
            var min = (a * b - spread) / denominator;
            var max = (a * b + spread) / denominator;
            return min >= lo && max <= hi;
        }
    }
}
