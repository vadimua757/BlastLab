using System;
using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Sets off Blast Orbs in launch mode and applies their abstract game effect:
    /// first integrity damage to blocks in reach, then a push to everything that can move (including the
    /// debris those blocks just broke into). Orbs caught in reach go off after a short delay (chain reaction).
    /// </summary>
    public sealed class BlastController : MonoBehaviour
    {
        private const int MaxHits = 256;
        private static readonly Collider[] Hits = new Collider[MaxHits]; // shared scratch, main thread only

        private readonly DetonationQueue queue = new DetonationQueue();
        private readonly Dictionary<int, BlastCharge> scheduled = new Dictionary<int, BlastCharge>();
        private readonly List<int> due = new List<int>(16);
        private readonly BlastProfile[] profiles = new BlastProfile[BlastSettings.MaxLevel];

        private SandboxBuilder builder;
        private BlastSettings settings;

        /// <summary>Raised when an orb goes off: layout instance id, centre, power level and the profile used.</summary>
        public event Action<int, Vector3, int, BlastProfile> ChargeDetonated;

        public void Initialize(SandboxBuilder sandboxBuilder, BlastSettings blastSettings)
        {
            builder = sandboxBuilder;
            settings = blastSettings;
            for (var level = BlastSettings.MinLevel; level <= BlastSettings.MaxLevel; level++)
                profiles[level - 1] = settings.CreateProfile(level);

            builder.ModeChanged += OnModeChanged;
            builder.LaunchRestarted += OnLaunchRestarted;
        }

        private void OnDestroy()
        {
            if (builder == null) return;
            builder.ModeChanged -= OnModeChanged;
            builder.LaunchRestarted -= OnLaunchRestarted;
        }

        /// <summary>True while an orb is scheduled to go off (chain reaction delay).</summary>
        public bool HasPendingDetonations => queue.PendingCount > 0;

        /// <summary>Sets the orb off now. Ignored outside launch mode or if it already went off.</summary>
        public void Detonate(BlastCharge charge) => Schedule(charge, Time.time);

        /// <summary>Profile used for an orb of the given power level.</summary>
        public BlastProfile ProfileFor(int powerLevel) =>
            profiles[Mathf.Clamp(powerLevel, BlastSettings.MinLevel, BlastSettings.MaxLevel) - 1];

        private void Update()
        {
            if (builder == null || builder.Mode != SandboxMode.Launch || queue.PendingCount == 0) return;

            queue.CollectDue(Time.time, due);
            for (var i = 0; i < due.Count; i++)
            {
                if (scheduled.TryGetValue(due[i], out var charge)) Explode(charge);
            }
        }

        private void Schedule(BlastCharge charge, float time)
        {
            if (builder == null || builder.Mode != SandboxMode.Launch || charge == null || charge.IsDetonated) return;
            if (!queue.Schedule(charge.InstanceId, time)) return;
            scheduled[charge.InstanceId] = charge;
        }

        private void Explode(BlastCharge charge)
        {
            if (charge.IsDetonated) return;

            var profile = ProfileFor(charge.PowerLevel);
            var center = charge.Center;
            charge.MarkDetonated();

            // Pass 1: damage blocks and catch other orbs.
            var count = Physics.OverlapSphereNonAlloc(center, profile.Radius, Hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var hit = Hits[i];
                Hits[i] = null;

                if (hit.TryGetComponent<BlastCharge>(out var other))
                {
                    Schedule(other, Time.time + settings.ChainDelay);
                    continue;
                }

                var body = hit.attachedRigidbody;
                if (body == null || !body.TryGetComponent<DestructibleBlock>(out var block)) continue;

                BlastResolver.Evaluate(profile, center, hit.ClosestPoint(center), out var damage, out _);
                block.ApplyDamage(damage);
            }

            // Pass 2: push everything that moves now, including fresh debris.
            Physics.SyncTransforms();
            count = Physics.OverlapSphereNonAlloc(center, profile.Radius, Hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var hit = Hits[i];
                Hits[i] = null;

                var body = hit.attachedRigidbody;
                if (body == null || body.isKinematic) continue;

                if (BlastResolver.Evaluate(profile, center, hit.ClosestPoint(center), out _, out var push))
                    body.AddForce(push, ForceMode.VelocityChange);
            }

            ChargeDetonated?.Invoke(charge.InstanceId, center, charge.PowerLevel, profile);
        }

        private void OnLaunchRestarted() => OnModeChanged(SandboxMode.Launch);

        private void OnModeChanged(SandboxMode mode)
        {
            queue.Clear();
            scheduled.Clear();
        }
    }
}
