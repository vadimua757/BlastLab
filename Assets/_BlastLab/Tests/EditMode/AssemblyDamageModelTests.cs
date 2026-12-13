using System;
using System.Collections.Generic;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>TASK 014b: gradual damage of multi-part objects (body stages, parts that shatter or come off).</summary>
    public class AssemblyDamageModelTests
    {
        private const int Glass = 0;
        private const int FrontWheel = 1; // forced off at body stage 2
        private const int RearWheel = 2;  // only by its own damage or when the body breaks

        private static readonly Vector3 BodyCenter = new Vector3(0f, 0.5f, 0f);
        private static readonly Vector3 BodyExtents = new Vector3(2f, 0.5f, 1f);

        private BlockIntegrity body;
        private AssemblyDamageModel model;

        [SetUp]
        public void SetUp()
        {
            body = new BlockIntegrity(100f);
            model = new AssemblyDamageModel(body, BodyCenter, BodyExtents, new[]
            {
                new AssemblyPart(AssemblyPartKind.Glass, new Vector3(0f, 1.1f, 0f), new Vector3(0.5f, 0.1f, 0.5f), 10f, 0),
                new AssemblyPart(AssemblyPartKind.Detachable, new Vector3(1.5f, 0.2f, 1f), new Vector3(0.2f, 0.2f, 0.1f), 30f, 2),
                new AssemblyPart(AssemblyPartKind.Detachable, new Vector3(-1.5f, 0.2f, -1f), new Vector3(0.2f, 0.2f, 0.1f), 30f, 0),
            }, new[] { 0.75f, 0.4f });
        }

        // Linear fade: factor = 1 - distance / radius.
        private static BlastProfile Profile(float damage, float radius = 3f) =>
            new BlastProfile(radius, damage, 5f, 0f, new[] { 1f, 0.75f, 0.5f, 0.25f, 0f });

        private List<AssemblyEvent> Events(int count)
        {
            Assert.AreEqual(count, model.EventCount);
            var list = new List<AssemblyEvent>();
            for (var i = 0; i < count; i++) list.Add(model.GetEvent(i));
            return list;
        }

        private static string Describe(List<AssemblyEvent> events)
        {
            var parts = new List<string>();
            foreach (var e in events) parts.Add($"{e.Kind}(part {e.PartIndex}, stage {e.Stage})");
            return string.Join(", ", parts);
        }

        [Test]
        public void Blast_DamagesEachPartByItsOwnDistance()
        {
            var profile = Profile(20f);
            var center = new Vector3(3.5f, 0.2f, 1f); // next to the front wheel, far from the rear one

            model.ApplyBlast(profile, center);

            BlastResolver.Evaluate(profile, center, new Vector3(1.7f, 0.2f, 1f), out var wheelDamage, out _);
            Assert.AreEqual(1f - wheelDamage / 30f, model.PartFraction(FrontWheel), 1e-4f, "front wheel: closest point of its box");
            Assert.AreEqual(1f, model.PartFraction(RearWheel), "rear wheel is out of reach");
            Assert.AreEqual(1f, model.PartFraction(Glass), "glass is out of reach");

            BlastResolver.Evaluate(profile, center, new Vector3(2f, 0.2f, 1f), out var bodyDamage, out _);
            Assert.AreEqual(100f - bodyDamage, body.Current, 1e-4f, "body: closest point of its box");
        }

        [Test]
        public void NearerBlast_DoesMoreDamage_ThanFartherOne()
        {
            model.ApplyBlast(Profile(20f), new Vector3(2.5f, 0.2f, 1f));
            var near = model.PartFraction(FrontWheel);
            var nearBody = body.Fraction;

            model.Reset();
            model.ApplyBlast(Profile(20f), new Vector3(3.8f, 0.2f, 1f));
            Assert.Less(near, model.PartFraction(FrontWheel));
            Assert.Less(nearBody, body.Fraction);
        }

        [Test]
        public void BlastOutOfReach_ChangesNothing()
        {
            Assert.AreEqual(0, model.ApplyBlast(Profile(1000f), new Vector3(10f, 0f, 0f)));
            Assert.AreEqual(100f, body.Current);
            Assert.AreEqual(0, model.BodyStage);
            for (var i = 0; i < model.PartCount; i++)
            {
                Assert.IsFalse(model.IsGone(i));
                Assert.AreEqual(1f, model.PartFraction(i));
            }
        }

        [Test]
        public void WeakBlastNearGlass_ShattersGlass_AndOnlyDentsBody()
        {
            var count = model.ApplyBlast(Profile(30f, 2f), new Vector3(0f, 1.3f, 0f)); // just above the window
            var events = Events(count);

            Assert.IsTrue(model.IsGone(Glass));
            Assert.AreEqual(AssemblyEventKind.GlassShattered, events[0].Kind, Describe(events));
            Assert.AreEqual(Glass, events[0].PartIndex);
            Assert.IsFalse(body.IsBroken);
            Assert.AreEqual(1, model.BodyStage, "74.5 of 100 left: first dent stage");
            Assert.AreEqual(AssemblyEventKind.BodyStageChanged, events[1].Kind, "parts first, then the body");
            Assert.AreEqual(1, events[1].Stage);
            Assert.AreEqual(2, count, Describe(events));
        }

        [Test]
        public void Stages_DentThenForcedDetach_ThenBreak()
        {
            var events = Events(model.ApplyBodyDamage(30f));
            Assert.AreEqual(1, events.Count, Describe(events));
            Assert.AreEqual(AssemblyEventKind.BodyStageChanged, events[0].Kind);
            Assert.AreEqual(1, events[0].Stage);
            Assert.IsFalse(model.IsGone(FrontWheel), "stage 1 only dents");

            events = Events(model.ApplyBodyDamage(31f)); // 39 of 100 left
            Assert.AreEqual(2, events.Count, Describe(events));
            Assert.AreEqual(AssemblyEventKind.BodyStageChanged, events[0].Kind);
            Assert.AreEqual(2, events[0].Stage);
            Assert.AreEqual(AssemblyEventKind.PartDetached, events[1].Kind);
            Assert.AreEqual(FrontWheel, events[1].PartIndex, "front wheel is forced off at stage 2");
            Assert.IsFalse(model.IsGone(RearWheel));
            Assert.IsFalse(model.IsGone(Glass));

            events = Events(model.ApplyBodyDamage(50f));
            Assert.AreEqual(3, events.Count, Describe(events));
            Assert.AreEqual(AssemblyEventKind.GlassShattered, events[0].Kind);
            Assert.AreEqual(Glass, events[0].PartIndex);
            Assert.AreEqual(AssemblyEventKind.PartDetached, events[1].Kind);
            Assert.AreEqual(RearWheel, events[1].PartIndex);
            Assert.AreEqual(AssemblyEventKind.BodyBroken, events[2].Kind, "broken is the last event");
            Assert.IsTrue(model.IsBroken);
            Assert.IsTrue(body.IsBroken);
        }

        [Test]
        public void StageJump_ReportsOneStageEvent_AndForcesParts()
        {
            var events = Events(model.ApplyBodyDamage(70f));
            Assert.AreEqual(2, events.Count, Describe(events));
            Assert.AreEqual(AssemblyEventKind.BodyStageChanged, events[0].Kind);
            Assert.AreEqual(2, events[0].Stage);
            Assert.AreEqual(FrontWheel, events[1].PartIndex);
        }

        [Test]
        public void RepeatedAndStrongerBlasts_AreMonotonic_AndNothingComesBack()
        {
            var random = new System.Random(14);
            var fractions = new float[model.PartCount];
            for (var i = 0; i < fractions.Length; i++) fractions[i] = 1f;
            var bodyLeft = body.Current;
            var stage = 0;
            var goneCount = 0;

            for (var step = 0; step < 200 && !model.IsBroken; step++)
            {
                var center = new Vector3((float)random.NextDouble() * 8f - 4f, (float)random.NextDouble() * 2f, (float)random.NextDouble() * 4f - 2f);
                model.ApplyBlast(Profile(2f + step * 0.1f), center);

                Assert.LessOrEqual(body.Current, bodyLeft, "body integrity never grows");
                Assert.GreaterOrEqual(model.BodyStage, stage, "stages never go back");
                var nowGone = 0;
                for (var i = 0; i < fractions.Length; i++)
                {
                    Assert.LessOrEqual(model.PartFraction(i), fractions[i] + 1e-6f, $"part {i} integrity never grows");
                    if (fractions[i] <= 0f) Assert.IsTrue(model.IsGone(i), $"part {i} does not come back");
                    fractions[i] = model.PartFraction(i);
                    if (model.IsGone(i)) nowGone++;
                }
                Assert.GreaterOrEqual(nowGone, goneCount);
                goneCount = nowGone;
                bodyLeft = body.Current;
                stage = model.BodyStage;
            }
        }

        [Test]
        public void StrongerBlast_TakesMoreParts_ThanWeakerOne()
        {
            var center = new Vector3(0f, 1.5f, 0f);
            model.ApplyBlast(Profile(25f, 2f), center);
            var weak = CountGone();

            model.Reset();
            model.ApplyBlast(Profile(70f, 4f), center);
            Assert.Greater(CountGone(), weak);
        }

        private int CountGone()
        {
            var gone = 0;
            for (var i = 0; i < model.PartCount; i++)
                if (model.IsGone(i)) gone++;
            return gone;
        }

        [Test]
        public void EachPartGoesOnce_AndBodyBrokenOnce()
        {
            var perPart = new int[model.PartCount];
            var broken = 0;
            var random = new System.Random(7);

            for (var step = 0; step < 100; step++)
            {
                var center = new Vector3((float)random.NextDouble() * 6f - 3f, (float)random.NextDouble() * 2f, (float)random.NextDouble() * 3f - 1.5f);
                var count = step % 3 == 2 ? model.ApplyBodyDamage(6f) : model.ApplyBlast(Profile(12f), center);
                for (var i = 0; i < count; i++)
                {
                    var e = model.GetEvent(i);
                    if (e.Kind == AssemblyEventKind.BodyBroken)
                    {
                        broken++;
                        Assert.AreEqual(count - 1, i, "BodyBroken is the last event");
                    }
                    else if (e.Kind != AssemblyEventKind.BodyStageChanged) perPart[e.PartIndex]++;
                }
            }
            Assert.AreEqual(0, model.BreakAll(), "already broken: nothing more");

            Assert.AreEqual(1, broken, "exactly one BodyBroken");
            for (var i = 0; i < perPart.Length; i++) Assert.AreEqual(1, perPart[i], $"part {i} goes exactly once");
            Assert.AreEqual(0, model.ApplyBlast(Profile(1000f), BodyCenter));
            Assert.AreEqual(0, model.ApplyBodyDamage(1000f));
        }

        [Test]
        public void BreakAll_RemovesRemainingParts_ThenBodyBroken()
        {
            model.ApplyBodyDamage(70f); // front wheel already off
            var events = Events(model.BreakAll());

            Assert.AreEqual(3, events.Count, Describe(events));
            Assert.AreEqual(AssemblyEventKind.GlassShattered, events[0].Kind);
            Assert.AreEqual(RearWheel, events[1].PartIndex);
            Assert.AreEqual(AssemblyEventKind.BodyBroken, events[2].Kind);
            Assert.IsTrue(body.IsBroken);
            Assert.AreEqual(0, model.BreakAll());
        }

        [Test]
        public void BreakAll_AfterSharedIntegrityWasBrokenElsewhere_StillReportsOnce()
        {
            body.ApplyDamage(body.Current); // the block broke itself (tap in launch, challenge)
            Assert.AreEqual(0, model.ApplyBlast(Profile(50f), BodyCenter), "a broken body takes no more blasts");

            var events = Events(model.BreakAll());
            Assert.AreEqual(model.PartCount + 1, events.Count, Describe(events));
            Assert.AreEqual(AssemblyEventKind.BodyBroken, events[events.Count - 1].Kind);
            Assert.AreEqual(0, model.BreakAll());
        }

        [Test]
        public void Reset_MakesEverythingWhole_AndItCanBreakAgain()
        {
            model.ApplyBlast(Profile(80f), BodyCenter);
            model.BreakAll();
            Assert.IsTrue(model.IsBroken);

            model.Reset();
            Assert.IsFalse(model.IsBroken);
            Assert.IsFalse(body.IsBroken);
            Assert.AreEqual(body.Max, body.Current);
            Assert.AreEqual(0, model.BodyStage);
            Assert.AreEqual(0, model.EventCount);
            for (var i = 0; i < model.PartCount; i++)
            {
                Assert.IsFalse(model.IsGone(i));
                Assert.AreEqual(1f, model.PartFraction(i));
            }

            var events = Events(model.BreakAll());
            Assert.AreEqual(AssemblyEventKind.BodyBroken, events[events.Count - 1].Kind, "breaks again after reset");
        }

        [Test]
        public void DamagePath_DoesNotAllocate()
        {
            var profile = Profile(15f);
            var center = new Vector3(1f, 0.5f, 0.5f);
            void Cycle()
            {
                for (var step = 0; step < 12; step++)
                {
                    var count = model.ApplyBlast(profile, center);
                    for (var i = 0; i < count; i++) model.GetEvent(i);
                    model.ApplyBodyDamage(1f);
                }
                model.BreakAll();
                model.Reset();
            }

            Cycle(); // warm-up (JIT)
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var n = 0; n < 50; n++) Cycle();
            Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before, "bytes allocated by the damage path");
        }

        [Test]
        public void Constructor_RejectsBadInput()
        {
            var parts = Array.Empty<AssemblyPart>();
            Assert.Throws<ArgumentNullException>(() => new AssemblyDamageModel(null, BodyCenter, BodyExtents, parts, new[] { 0.5f }));
            Assert.Throws<ArgumentNullException>(() => new AssemblyDamageModel(body, BodyCenter, BodyExtents, null, new[] { 0.5f }));
            Assert.Throws<ArgumentException>(() => new AssemblyDamageModel(body, BodyCenter, BodyExtents, parts, new[] { 0.4f, 0.75f }));
            Assert.Throws<ArgumentException>(() => new AssemblyDamageModel(body, BodyCenter, BodyExtents, parts, new[] { 1f }));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new AssemblyPart(AssemblyPartKind.Detachable, Vector3.zero, Vector3.one, 0f, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new AssemblyPart(AssemblyPartKind.Detachable, Vector3.zero, -Vector3.one, 1f, 0));
        }

        [Test]
        public void NoStages_AndNoParts_StillBreakOnce()
        {
            var plain = new AssemblyDamageModel(new BlockIntegrity(10f), BodyCenter, BodyExtents, Array.Empty<AssemblyPart>(), Array.Empty<float>());
            Assert.AreEqual(0, plain.ApplyBodyDamage(5f));
            Assert.AreEqual(1, plain.ApplyBodyDamage(5f));
            Assert.AreEqual(AssemblyEventKind.BodyBroken, plain.GetEvent(0).Kind);
            Assert.AreEqual(0, plain.BreakAll());
        }
    }
}
