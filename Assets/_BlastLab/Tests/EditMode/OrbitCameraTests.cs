using System;
using BlastLab.Application;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class OrbitCameraTests
    {
        private static readonly OrbitCameraLimits Limits = new OrbitCameraLimits(10f, 80f, 4f, 40f, 20f);

        private static OrbitCamera Create(float yaw = 0f, float pitch = 35f, float distance = 18f) =>
            new OrbitCamera(Limits, yaw, pitch, distance);

        [Test]
        public void Constructor_ClampsStartValues()
        {
            var camera = new OrbitCamera(Limits, 0f, -30f, 1000f);
            Assert.AreEqual(10f, camera.Pitch);
            Assert.AreEqual(40f, camera.Distance);
        }

        [Test]
        public void Rotate_ClampsPitch_SoCameraStaysAboveFloor()
        {
            var camera = Create();
            camera.Rotate(0f, -500f);
            Assert.AreEqual(10f, camera.Pitch);
            camera.Rotate(0f, 500f);
            Assert.AreEqual(80f, camera.Pitch);
        }

        [Test]
        public void Rotate_WrapsYaw()
        {
            var camera = Create(yaw: 350f);
            camera.Rotate(20f, 0f);
            Assert.AreEqual(10f, camera.Yaw, 1e-4f);
            camera.Rotate(-30f, 0f);
            Assert.AreEqual(340f, camera.Yaw, 1e-4f);
        }

        [Test]
        public void Zoom_ClampsDistance_AndIgnoresInvalidFactor()
        {
            var camera = Create();
            camera.Zoom(0.01f);
            Assert.AreEqual(4f, camera.Distance);
            camera.Zoom(100f);
            Assert.AreEqual(40f, camera.Distance);
            camera.Zoom(0f);
            camera.Zoom(-1f);
            camera.Zoom(float.NaN);
            Assert.AreEqual(40f, camera.Distance);
        }

        [Test]
        public void Pan_IsRelativeToYaw()
        {
            var camera = Create(yaw: 90f); // looking along +X
            camera.Pan(0f, 5f);            // forward
            Assert.AreEqual(5f, camera.TargetX, 1e-4f);
            Assert.AreEqual(0f, camera.TargetZ, 1e-4f);

            camera.Pan(3f, 0f);            // right of +X is -Z
            Assert.AreEqual(-3f, camera.TargetZ, 1e-4f);
        }

        [Test]
        public void Pan_ClampsTargetToExtent()
        {
            var camera = Create();
            camera.Pan(1000f, -1000f);
            Assert.AreEqual(20f, camera.TargetX, 1e-4f);
            Assert.AreEqual(-20f, camera.TargetZ, 1e-4f);
        }

        [Test]
        public void Inertia_KeepsTurning_ThenStops()
        {
            var camera = Create();
            camera.SetRotationVelocity(90f, 0f);
            camera.Tick(0.1f, 5f);
            Assert.Greater(camera.Yaw, 0f);
            Assert.IsTrue(camera.HasInertia);

            for (var i = 0; i < 200; i++) camera.Tick(0.1f, 5f);
            Assert.IsFalse(camera.HasInertia);
        }

        [Test]
        public void Inertia_StopsPitch_AtLimit()
        {
            var camera = Create(pitch: 79f);
            camera.SetRotationVelocity(0f, 100f);
            camera.Tick(0.1f, 0f);
            camera.Tick(0.1f, 0f);
            Assert.AreEqual(80f, camera.Pitch);
            Assert.IsFalse(camera.HasInertia);
        }

        [Test]
        public void StopInertia_StopsImmediately()
        {
            var camera = Create();
            camera.SetRotationVelocity(90f, 30f);
            camera.StopInertia();
            camera.Tick(0.1f, 5f);
            Assert.AreEqual(0f, camera.Yaw);
            Assert.IsFalse(camera.HasInertia);
        }

        [Test]
        public void Limits_RejectInvalidValues()
        {
            Assert.Throws<ArgumentException>(() => new OrbitCameraLimits(50f, 10f, 4f, 40f, 20f));
            Assert.Throws<ArgumentException>(() => new OrbitCameraLimits(10f, 80f, 0f, 40f, 20f));
            Assert.Throws<ArgumentException>(() => new OrbitCameraLimits(10f, 80f, 4f, 40f, -1f));
        }
    }
}
