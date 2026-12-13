using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>TASK 014b: impact damage of multi-part objects comes from the speed change and is capped per hit.</summary>
    public class ImpactDamageTests
    {
        [Test]
        public void BelowThreshold_DoesNothing()
        {
            Assert.AreEqual(0f, ImpactDamage.FromSpeedChange(0f, 6f, 3f, 26f));
            Assert.AreEqual(0f, ImpactDamage.FromSpeedChange(6f, 6f, 3f, 26f));
            Assert.AreEqual(0f, ImpactDamage.FromSpeedChange(float.NaN, 6f, 3f, 26f));
        }

        [Test]
        public void AboveThreshold_GrowsLinearly_UpToTheCap()
        {
            Assert.AreEqual(6f, ImpactDamage.FromSpeedChange(8f, 6f, 3f, 26f), 1e-5f);
            Assert.AreEqual(15f, ImpactDamage.FromSpeedChange(11f, 6f, 3f, 26f), 1e-5f);
            Assert.AreEqual(26f, ImpactDamage.FromSpeedChange(100f, 6f, 3f, 26f), "one hit never exceeds the cap");
            Assert.AreEqual(0f, ImpactDamage.FromSpeedChange(100f, 6f, 3f, 0f));
        }

        [Test]
        public void DefaultSettings_LandingAfterLv3PushIsSmall_AndNoHitOneShotsTheBody()
        {
            var settings = ScriptableObject.CreateInstance<DestructionSettings>();
            try
            {
                var bodyMax = 175f; // sedan
                var cap = settings.AssemblyImpactMaxShare * bodyMax;
                var landing = ImpactDamage.FromSpeedChange(8f, settings.AssemblyImpactSpeedThreshold,
                    settings.AssemblyImpactDamagePerSpeed, cap); // Lv3 push at the centre is 8 m/s
                Assert.LessOrEqual(landing, 0.05f * bodyMax, "a landing after a Lv1–Lv3 push only scratches the body");

                var hardFall = ImpactDamage.FromSpeedChange(15f, settings.AssemblyImpactSpeedThreshold,
                    settings.AssemblyImpactDamagePerSpeed, cap);
                Assert.Greater(hardFall, 0.1f * bodyMax, "a really hard hit still hurts");
                Assert.LessOrEqual(hardFall, 0.15f * bodyMax + 1e-4f, "capped at 15% of the body");
            }
            finally
            {
                Object.DestroyImmediate(settings);
            }
        }
    }
}
