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
        public void Frame_SetsTargetAndDistance_Clamped_KeepsAngles_StopsInertia()
        {
            var camera = Create(yaw: 30f, pitch: 40f);
            camera.SetRotationVelocity(90f, 0f);
            camera.Frame(3f, -2f, 9f);
            Assert.AreEqual(3f, camera.TargetX);
            Assert.AreEqual(-2f, camera.TargetZ);
            Assert.AreEqual(9f, camera.Distance);
            Assert.AreEqual(30f, camera.Yaw);
            Assert.AreEqual(40f, camera.Pitch);
            Assert.IsFalse(camera.HasInertia);

            camera.Frame(100f, -100f, 1f);
            Assert.AreEqual(20f, camera.TargetX, "pan extent");
            Assert.AreEqual(-20f, camera.TargetZ);
            Assert.AreEqual(4f, camera.Distance, "min distance");
            camera.Frame(0f, 0f, 1000f);
            Assert.AreEqual(40f, camera.Distance, "max distance");
        }

        [Test]
        public void Frame_WithYaw_TurnsTheCamera_KeepsPitch()
        {
            var camera = Create(yaw: 30f, pitch: 40f);
            camera.Frame(1f, 2f, 9f, -112f);
            Assert.AreEqual(248f, camera.Yaw, 1e-4f, "wrapped to 0..360");
            Assert.AreEqual(40f, camera.Pitch);
            Assert.AreEqual(1f, camera.TargetX);
            Assert.AreEqual(9f, camera.Distance);
        }

        [Test]
        public void FitDistance_SphereFitsTheNarrowerViewAngle()
        {
            // 90° vertical, square view: sin(45°) → r / 0.7071.
            Assert.AreEqual(2f / MathF.Sin(MathF.PI / 4f), OrbitCamera.FitDistance(2f, 90f, 1f, 1f), 1e-4f);
            // Wide view: the vertical angle decides; a margin scales the distance.
            Assert.AreEqual(2f * 1.2f / MathF.Sin(MathF.PI / 6f), OrbitCamera.FitDistance(2f, 60f, 2f, 1.2f), 1e-4f);
            // Portrait view: the horizontal angle is narrower and moves the camera further back.
            Assert.Greater(OrbitCamera.FitDistance(2f, 60f, 0.5f, 1f), OrbitCamera.FitDistance(2f, 60f, 1f, 1f));
            Assert.AreEqual(0f, OrbitCamera.FitDistance(0f, 60f, 1f, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => OrbitCamera.FitDistance(-1f, 60f, 1f, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => OrbitCamera.FitDistance(1f, 0f, 1f, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => OrbitCamera.FitDistance(1f, 60f, 0f, 1f));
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
