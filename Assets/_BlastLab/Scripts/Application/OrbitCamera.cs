using System;

namespace BlastLab.Application
{
    /// <summary>
    /// State of an orbit camera around a target on the ground plane: yaw, pitch, distance and target position,
    /// always kept inside <see cref="OrbitCameraLimits"/>. Plain C#, so the rules are tested without Unity.
    /// Yaw 0 looks along +Z; positive yaw turns clockwise seen from above (same as Unity's Euler Y).
    /// </summary>
    public sealed class OrbitCamera
    {
        private const float StopSpeed = 0.5f; // deg/s; slower inertia than this is treated as stopped

        private readonly OrbitCameraLimits limits;
        private float yawVelocity;
        private float pitchVelocity;

        public OrbitCamera(OrbitCameraLimits limits, float yaw, float pitch, float distance)
        {
            this.limits = limits;
            Yaw = WrapAngle(yaw);
            Pitch = Clamp(pitch, limits.MinPitch, limits.MaxPitch);
            Distance = Clamp(distance, limits.MinDistance, limits.MaxDistance);
        }

        public float Yaw { get; private set; }
        public float Pitch { get; private set; }
        public float Distance { get; private set; }
        public float TargetX { get; private set; }
        public float TargetZ { get; private set; }

        /// <summary>True while the camera is still turning after the finger was lifted.</summary>
        public bool HasInertia => yawVelocity != 0f || pitchVelocity != 0f;

        /// <summary>Turns the camera by the given angles (degrees). Pitch is clamped.</summary>
        public void Rotate(float deltaYaw, float deltaPitch)
        {
            Yaw = WrapAngle(Yaw + deltaYaw);
            Pitch = Clamp(Pitch + deltaPitch, limits.MinPitch, limits.MaxPitch);
        }

        /// <summary>Multiplies the distance by <paramref name="factor"/> (&lt; 1 moves closer). Clamped.</summary>
        public void Zoom(float factor)
        {
            if (factor <= 0f || float.IsNaN(factor)) return;
            Distance = Clamp(Distance * factor, limits.MinDistance, limits.MaxDistance);
        }

        /// <summary>Moves the target along the ground, relative to where the camera looks (world units). Clamped.</summary>
        public void Pan(float right, float forward)
        {
            var yawRad = Yaw * (MathF.PI / 180f);
            var sin = MathF.Sin(yawRad);
            var cos = MathF.Cos(yawRad);

            // Camera right = (cos, -sin), camera forward on the ground = (sin, cos), as (x, z).
            TargetX = Clamp(TargetX + right * cos + forward * sin, -limits.PanExtent, limits.PanExtent);
            TargetZ = Clamp(TargetZ - right * sin + forward * cos, -limits.PanExtent, limits.PanExtent);
        }

        /// <summary>
        /// Looks at a ground point from a given distance (level framing). Target and distance are clamped to the
        /// limits; the angles stay; inertia stops.
        /// </summary>
        public void Frame(float targetX, float targetZ, float distance)
        {
            TargetX = Clamp(targetX, -limits.PanExtent, limits.PanExtent);
            TargetZ = Clamp(targetZ, -limits.PanExtent, limits.PanExtent);
            if (!float.IsNaN(distance)) Distance = Clamp(distance, limits.MinDistance, limits.MaxDistance);
            StopInertia();
        }

        /// <summary>Like <see cref="Frame(float, float, float)"/>, and also turns the camera to <paramref name="yaw"/> (degrees). Pitch stays.</summary>
        public void Frame(float targetX, float targetZ, float distance, float yaw)
        {
            Yaw = WrapAngle(yaw);
            Frame(targetX, targetZ, distance);
        }

        /// <summary>
        /// Distance at which a sphere of <paramref name="radius"/> around the look-at point fits a perspective view
        /// with the given vertical field of view (degrees) and aspect (width / height), times <paramref name="margin"/>
        /// (≥ 1 leaves room around it). The narrower of the two view angles decides. Not clamped.
        /// </summary>
        public static float FitDistance(float radius, float verticalFovDegrees, float aspect, float margin)
        {
            if (radius < 0f) throw new ArgumentOutOfRangeException(nameof(radius));
            if (!(verticalFovDegrees > 0f && verticalFovDegrees < 180f)) throw new ArgumentOutOfRangeException(nameof(verticalFovDegrees));
            if (!(aspect > 0f)) throw new ArgumentOutOfRangeException(nameof(aspect));
            if (!(margin > 0f)) throw new ArgumentOutOfRangeException(nameof(margin));

            var halfVertical = verticalFovDegrees * 0.5f * (MathF.PI / 180f);
            var halfHorizontal = MathF.Atan(MathF.Tan(halfVertical) * aspect);
            var halfAngle = MathF.Min(halfVertical, halfHorizontal);
            return radius * margin / MathF.Sin(halfAngle);
        }

        /// <summary>Starts inertia: the camera keeps turning at this speed (deg/s) and slows down in <see cref="Tick"/>.</summary>
        public void SetRotationVelocity(float yawPerSecond, float pitchPerSecond)
        {
            yawVelocity = yawPerSecond;
            pitchVelocity = pitchPerSecond;
        }

        /// <summary>Stops inertia immediately (for example, when a new drag starts).</summary>
        public void StopInertia() => SetRotationVelocity(0f, 0f);

        /// <summary>Applies inertia for <paramref name="deltaTime"/> seconds; <paramref name="damping"/> is the decay rate per second.</summary>
        public void Tick(float deltaTime, float damping)
        {
            if (!HasInertia || deltaTime <= 0f) return;

            var pitchBefore = Pitch;
            Rotate(yawVelocity * deltaTime, pitchVelocity * deltaTime);
            if (Pitch == pitchBefore) pitchVelocity = 0f; // hit a pitch limit

            var decay = MathF.Exp(-MathF.Max(0f, damping) * deltaTime);
            yawVelocity = MathF.Abs(yawVelocity * decay) < StopSpeed ? 0f : yawVelocity * decay;
            pitchVelocity = MathF.Abs(pitchVelocity * decay) < StopSpeed ? 0f : pitchVelocity * decay;
        }

        private static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;

        private static float WrapAngle(float degrees)
        {
            degrees %= 360f;
            return degrees < 0f ? degrees + 360f : degrees;
        }
    }
}
