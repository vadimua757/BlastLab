using System;
using System.Collections.Generic;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    public class BlastTests
    {
        private static BlastProfile Linear(float radius = 3f, float damage = 100f, float push = 10f, float upward = 0f) =>
            new BlastProfile(radius, damage, push, upward, new[] { 1f, 0.75f, 0.5f, 0.25f, 0f });

        [Test]
        public void OutsideRadius_HasNoEffect()
        {
            Assert.IsFalse(BlastResolver.Evaluate(Linear(), Vector3.zero, new Vector3(3f, 0f, 0f), out var damage, out var push));
            Assert.AreEqual(0f, damage);
            Assert.AreEqual(Vector3.zero, push);
        }

        [Test]
        public void Centre_GetsFullEffect_PushingUp()
        {
            BlastResolver.Evaluate(Linear(), Vector3.zero, Vector3.zero, out var damage, out var push);
            Assert.AreEqual(100f, damage, 1e-4f);
            Assert.AreEqual(10f, push.magnitude, 1e-4f);
            Assert.Greater(push.y, 9.9f);
        }

        [Test]
        public void Effect_FadesMonotonicallyWithDistance()
        {
            var profile = Linear();
            var previousDamage = float.MaxValue;
            var previousPush = float.MaxValue;
            for (var d = 0f; d < 3f; d += 0.1f)
            {
                BlastResolver.Evaluate(profile, Vector3.zero, new Vector3(d, 0f, 0f), out var damage, out var push);
                Assert.LessOrEqual(damage, previousDamage + 1e-4f, $"Damage grew at distance {d}.");
                Assert.LessOrEqual(push.magnitude, previousPush + 1e-4f, $"Push grew at distance {d}.");
                previousDamage = damage;
                previousPush = push.magnitude;
            }
        }

        [Test]
        public void HalfRadius_UsesFalloff()
        {
            BlastResolver.Evaluate(Linear(), Vector3.zero, new Vector3(1.5f, 0f, 0f), out var damage, out _);
            Assert.AreEqual(50f, damage, 1e-3f);
        }

        [Test]
        public void Push_PointsOutward_WithUpwardBias()
        {
            BlastResolver.Evaluate(Linear(upward: 1f), Vector3.zero, new Vector3(1f, 0f, 0f), out _, out var push);
            Assert.Greater(push.x, 0f);
            Assert.Greater(push.y, 0f);
            Assert.AreEqual(push.x, push.y, 1e-4f); // outward (1,0,0) + up (0,1,0), normalised
        }

        [Test]
        public void Evaluate_IsDeterministic()
        {
            var profile = Linear();
            BlastResolver.Evaluate(profile, new Vector3(1f, 2f, 3f), new Vector3(2f, 2.5f, 3.2f), out var d1, out var p1);
            BlastResolver.Evaluate(profile, new Vector3(1f, 2f, 3f), new Vector3(2f, 2.5f, 3.2f), out var d2, out var p2);
            Assert.AreEqual(d1, d2);
            Assert.AreEqual(p1, p2);
        }

        [Test]
        public void Profile_ForcesNonIncreasingFalloff_AndRejectsBadInput()
        {
            var bumpy = new BlastProfile(2f, 10f, 1f, 0f, new[] { 1f, 0.3f, 0.9f, 0f });
            Assert.LessOrEqual(bumpy.FalloffAt(0.67f), 0.3f + 1e-4f, "A rising falloff is flattened.");

            Assert.Throws<ArgumentOutOfRangeException>(() => new BlastProfile(0f, 10f, 1f, 0f, new[] { 1f, 0f }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BlastProfile(1f, -1f, 1f, 0f, new[] { 1f, 0f }));
            Assert.Throws<ArgumentException>(() => new BlastProfile(1f, 1f, 1f, 0f, new[] { 1f }));
        }

        [Test]
        public void Queue_ReleasesDueChargesInOrder_OncePerLaunch()
        {
            var queue = new DetonationQueue();
            var due = new List<int>();
            Assert.IsTrue(queue.Schedule(2, 0.5f));
            Assert.IsTrue(queue.Schedule(1, 0.1f));
            Assert.IsFalse(queue.Schedule(1, 0.2f), "A charge is scheduled only once.");

            queue.CollectDue(0.05f, due);
            Assert.AreEqual(0, due.Count);

            queue.CollectDue(1f, due);
            CollectionAssert.AreEqual(new[] { 1, 2 }, due);
            Assert.IsFalse(queue.Schedule(2, 2f), "A charge that went off cannot be scheduled again.");

            queue.Clear();
            Assert.IsTrue(queue.Schedule(2, 2f), "A new launch starts fresh.");
        }

        [Test]
        public void ChainReaction_ReachesOnlyChargesInRange()
        {
            // Charges on a line 2 units apart; each reaches 3 units, so 0 -> 1 -> 2, but 3 is 5 units from 2.
            var positions = new[] { new Vector3(0f, 0f, 0f), new Vector3(2f, 0f, 0f), new Vector3(4f, 0f, 0f), new Vector3(9f, 0f, 0f) };
            var profile = Linear();
            var queue = new DetonationQueue();
            var due = new List<int>();
            var fired = new List<int>();

            queue.Schedule(0, 0f);
            for (var time = 0f; time < 5f; time += 0.1f)
            {
                queue.CollectDue(time, due);
                foreach (var id in due)
                {
                    fired.Add(id);
                    for (var other = 0; other < positions.Length; other++)
                        if (BlastResolver.Evaluate(profile, positions[id], positions[other], out _, out _))
                            queue.Schedule(other, time + 0.25f);
                }
            }

            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, fired);
        }

        [Test]
        public void SettingsAsset_IsValid_AndLevelsGrow()
        {
            var settings = UnityEditor.AssetDatabase.LoadAssetAtPath<BlastSettings>("Assets/_BlastLab/ScriptableObjects/BlastSettings.asset");
            Assert.IsNotNull(settings, "BlastSettings asset is missing.");
            Assert.DoesNotThrow(settings.Validate);

            var weak = settings.CreateProfile(1);
            var strong = settings.CreateProfile(5);
            Assert.LessOrEqual(weak.Radius, strong.Radius);
            Assert.LessOrEqual(weak.DamageAtCenter, strong.DamageAtCenter);
            Assert.AreEqual(settings.CreateProfile(5).Radius, settings.CreateProfile(99).Radius, "Levels are clamped to 1-5.");
        }
    }
}
