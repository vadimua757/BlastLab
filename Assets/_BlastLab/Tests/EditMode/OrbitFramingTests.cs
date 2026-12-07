using BlastLab.Application;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    public class OrbitFramingTests
    {
        private const float Fov = 60f;
        private const float Aspect = 1.6f;
        private const float Pitch = 35f;
        private const float TargetHeight = 0.5f;

        [Test]
        public void Exclude_CutsEachPanelAtTheSideThatKeepsMostSpace()
        {
            var free = new Rect(0f, 0f, 1f, 1f);
            free = OrbitFraming.Exclude(free, Rect.MinMaxRect(0.01f, 0.02f, 0.83f, 0.19f)); // catalog strip, bottom
            Assert.AreEqual(0.19f, free.yMin, 1e-5f);
            free = OrbitFraming.Exclude(free, Rect.MinMaxRect(0.86f, 0.02f, 0.99f, 0.67f)); // tools column, right
            Assert.AreEqual(0.86f, free.xMax, 1e-5f);
            free = OrbitFraming.Exclude(free, Rect.MinMaxRect(0.02f, 0.73f, 0.46f, 0.85f)); // level HUD, top left
            Assert.AreEqual(0.73f, free.yMax, 1e-5f);
            Assert.AreEqual(0f, free.xMin, 1e-5f, "a wide top-left panel cuts the top, not the left");
        }

        [Test]
        public void Exclude_PanelOutsideTheFreeRect_ChangesNothing()
        {
            var free = Rect.MinMaxRect(0f, 0.2f, 0.85f, 0.75f);
            Assert.AreEqual(free, OrbitFraming.Exclude(free, Rect.MinMaxRect(0.9f, 0.8f, 1f, 1f)));
            Assert.AreEqual(free, OrbitFraming.Exclude(free, new Rect(0.3f, 0.3f, 0f, 0f)), "empty panel");
        }

        [Test]
        public void YawWithLightBehind_LooksTheWayTheLightShines_PlusOffset()
        {
            Assert.AreEqual(0f, OrbitFraming.YawWithLightBehind(new Vector3(0f, -1f, 1f), 0f), 1e-3f);
            Assert.AreEqual(90f + 35f, OrbitFraming.YawWithLightBehind(new Vector3(1f, -1f, 0f), 35f), 1e-3f);
            Assert.AreEqual(325f, OrbitFraming.YawWithLightBehind(new Vector3(0f, -1f, 1f), -35f), 1e-3f, "wrapped to 0..360");
            Assert.AreEqual(10f, OrbitFraming.YawWithLightBehind(Vector3.down, 10f), 1e-3f, "sun straight above: just the offset");
        }

        [Test]
        public void TrySolve_WholeScreen_CentreAtTargetHeight_MatchesFitDistance()
        {
            var center = new Vector3(2f, TargetHeight, -3f);
            Assert.IsTrue(OrbitFraming.TrySolve(center, 2f, 30f, Pitch, Fov, Aspect, new Rect(0f, 0f, 1f, 1f), TargetHeight,
                out var x, out var z, out var distance));
            Assert.AreEqual(center.x, x, 1e-3f);
            Assert.AreEqual(center.z, z, 1e-3f);
            Assert.AreEqual(OrbitCamera.FitDistance(2f, Fov, Aspect, 1f), distance, 1e-2f);
        }

        [TestCase(30f)]
        [TestCase(248f)]
        public void TrySolve_PartOfTheScreen_SphereIsInsideIt(float yaw)
        {
            var viewport = Rect.MinMaxRect(0f, 0.19f, 0.86f, 0.73f);
            var center = new Vector3(1f, 2f, 1f);
            const float radius = 2.5f;
            Assert.IsTrue(OrbitFraming.TrySolve(center, radius, yaw, Pitch, Fov, Aspect, viewport, TargetHeight,
                out var x, out var z, out var distance));

            var rotation = Quaternion.Euler(Pitch, yaw, 0f);
            var camera = new Vector3(x, TargetHeight, z) - rotation * Vector3.forward * distance;
            var tanV = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
            var inverse = Quaternion.Inverse(rotation);

            // Points of the sphere: centre, along the camera axes and along the world axes.
            var right = rotation * Vector3.right;
            var up = rotation * Vector3.up;
            var points = new[]
            {
                center, center + right * radius, center - right * radius, center + up * radius, center - up * radius,
                center + Vector3.up * radius, center - Vector3.up * radius, center + Vector3.right * radius,
                center - Vector3.right * radius, center + Vector3.forward * radius, center - Vector3.forward * radius
            };
            foreach (var point in points)
            {
                var local = inverse * (point - camera);
                Assert.Greater(local.z, 0f);
                var vx = (local.x / local.z / (tanV * Aspect) + 1f) * 0.5f;
                var vy = (local.y / local.z / tanV + 1f) * 0.5f;
                Assert.That(vx, Is.InRange(viewport.xMin - 1e-3f, viewport.xMax + 1e-3f), $"{point} x");
                Assert.That(vy, Is.InRange(viewport.yMin - 1e-3f, viewport.yMax + 1e-3f), $"{point} y");
            }

            // Centred: the sphere centre is at the middle of the viewport.
            var c = inverse * (center - camera);
            Assert.AreEqual(viewport.center.x, (c.x / c.z / (tanV * Aspect) + 1f) * 0.5f, 1e-3f);
            Assert.AreEqual(viewport.center.y, (c.y / c.z / tanV + 1f) * 0.5f, 1e-3f);
        }

        [Test]
        public void TrySolve_EmptyViewportOrBadLens_ReturnsFalse()
        {
            Assert.IsFalse(OrbitFraming.TrySolve(Vector3.zero, 1f, 0f, Pitch, Fov, Aspect, new Rect(0.5f, 0.5f, 0f, 0.2f), 0f, out _, out _, out _));
            Assert.IsFalse(OrbitFraming.TrySolve(Vector3.zero, 1f, 0f, Pitch, 0f, Aspect, new Rect(0f, 0f, 1f, 1f), 0f, out _, out _, out _));
        }
    }
}
