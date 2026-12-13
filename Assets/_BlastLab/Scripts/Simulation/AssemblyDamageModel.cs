using System;
using UnityEngine;

namespace BlastLab.Simulation
{
    /// <summary>
    /// Gradual damage of a multi-part object (a car: body + wheels, doors, windows). Abstract game logic only:
    /// each Blast Orb hit is shared out by distance, using the closest point of every part's box and of the body's box
    /// (same <see cref="BlastResolver"/> falloff as single blocks). Parts take damage first, then the body.
    /// <list type="bullet">
    /// <item>Integrity only goes down; a gone part never comes back until <see cref="Reset"/>.</item>
    /// <item>A part goes exactly once: glass shatters, anything else detaches.</item>
    /// <item>The body passes damage stages (dents) at the descending <c>stageFractions</c>; a stage can force parts off.</item>
    /// <item>When the body breaks, every remaining part goes and exactly one <see cref="AssemblyEventKind.BodyBroken"/> is
    /// reported, as the last event.</item>
    /// </list>
    /// Every damage call returns the number of events it wrote; read them with <see cref="GetEvent"/> before the next call.
    /// Nothing is allocated after construction.
    /// </summary>
    public sealed class AssemblyDamageModel
    {
        private readonly BlockIntegrity body;
        private readonly Vector3 bodyMin;
        private readonly Vector3 bodyMax;
        private readonly AssemblyPart[] parts;
        private readonly float[] partIntegrity;
        private readonly bool[] gone;
        private readonly float[] stageFractions;
        private readonly AssemblyEvent[] events;
        private int eventCount;
        private bool broken;

        /// <param name="bodyIntegrity">The body's integrity; may be shared with the object's own break logic.</param>
        /// <param name="bodyCenter">Centre of the body's box, relative to the pivot.</param>
        /// <param name="bodyExtents">Half size of the body's box.</param>
        /// <param name="parts">Parts; the model keeps its own copy.</param>
        /// <param name="stageFractions">
        /// Body integrity shares (0..1, strictly descending) at which damage stages 1, 2… begin, e.g. 0.75, 0.4.
        /// </param>
        public AssemblyDamageModel(BlockIntegrity bodyIntegrity, Vector3 bodyCenter, Vector3 bodyExtents, AssemblyPart[] parts,
            float[] stageFractions)
        {
            body = bodyIntegrity ?? throw new ArgumentNullException(nameof(bodyIntegrity));
            if (parts == null) throw new ArgumentNullException(nameof(parts));
            if (stageFractions == null) throw new ArgumentNullException(nameof(stageFractions));
            if (bodyExtents.x < 0f || bodyExtents.y < 0f || bodyExtents.z < 0f)
                throw new ArgumentOutOfRangeException(nameof(bodyExtents), "Extents must not be negative.");

            for (var i = 0; i < stageFractions.Length; i++)
            {
                var fraction = stageFractions[i];
                if (!(fraction > 0f && fraction < 1f))
                    throw new ArgumentException($"Stage fraction {i} must be between 0 and 1.", nameof(stageFractions));
                if (i > 0 && !(fraction < stageFractions[i - 1]))
                    throw new ArgumentException("Stage fractions must be strictly descending.", nameof(stageFractions));
            }

            bodyMin = bodyCenter - bodyExtents;
            bodyMax = bodyCenter + bodyExtents;
            this.parts = (AssemblyPart[])parts.Clone();
            this.stageFractions = (float[])stageFractions.Clone();
            partIntegrity = new float[parts.Length];
            gone = new bool[parts.Length];
            // Per call: each part at most once, one stage change, one BodyBroken. Sized generously, never grows.
            events = new AssemblyEvent[2 * parts.Length + stageFractions.Length + 1];
            Reset();
        }

        public int PartCount => parts.Length;

        /// <summary>Number of body damage stages (not counting stage 0, intact).</summary>
        public int StageCount => stageFractions.Length;

        /// <summary>Current body damage stage: 0 = intact look, 1..<see cref="StageCount"/> = dented.</summary>
        public int BodyStage { get; private set; }

        /// <summary>True once the body broke (reported by <see cref="AssemblyEventKind.BodyBroken"/>).</summary>
        public bool IsBroken => broken;

        public BlockIntegrity Body => body;

        public AssemblyPart GetPart(int index) => parts[index];

        /// <summary>True when the part has shattered or detached.</summary>
        public bool IsGone(int index) => gone[index];

        /// <summary>Share of the part's integrity left, 0..1 (0 once gone).</summary>
        public float PartFraction(int index) => partIntegrity[index] / parts[index].MaxIntegrity;

        /// <summary>Events written by the last damage call.</summary>
        public int EventCount => eventCount;

        public AssemblyEvent GetEvent(int index)
        {
            if ((uint)index >= (uint)eventCount) throw new ArgumentOutOfRangeException(nameof(index));
            return events[index];
        }

        /// <summary>
        /// Applies one Blast Orb at <paramref name="localCenter"/> (relative to the pivot). Parts and body outside the reach
        /// are not changed. Returns the number of events.
        /// </summary>
        public int ApplyBlast(BlastProfile profile, Vector3 localCenter)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            eventCount = 0;
            if (broken || body.IsBroken) return 0;

            for (var i = 0; i < parts.Length; i++)
            {
                if (gone[i]) continue;
                var part = parts[i];
                var closest = ClosestPoint(localCenter, part.LocalCenter - part.LocalExtents, part.LocalCenter + part.LocalExtents);
                if (!BlastResolver.Evaluate(profile, localCenter, closest, out var damage, out _) || !(damage > 0f)) continue;

                partIntegrity[i] = Math.Max(0f, partIntegrity[i] - damage);
                if (partIntegrity[i] <= 0f) Remove(i);
            }

            var bodyPoint = ClosestPoint(localCenter, bodyMin, bodyMax);
            if (BlastResolver.Evaluate(profile, localCenter, bodyPoint, out var bodyDamage, out _)) DamageBody(bodyDamage);
            return eventCount;
        }

        /// <summary>Damage to the body only (impacts, falls). Returns the number of events.</summary>
        public int ApplyBodyDamage(float amount)
        {
            eventCount = 0;
            if (broken || body.IsBroken) return 0;
            DamageBody(amount);
            return eventCount;
        }

        /// <summary>
        /// The whole object breaks now: every remaining part goes, the body breaks (if it has not already, e.g. through a
        /// shared integrity), one <see cref="AssemblyEventKind.BodyBroken"/>. Does nothing once broken. Returns the number of events.
        /// </summary>
        public int BreakAll()
        {
            eventCount = 0;
            if (broken) return 0;
            if (!body.IsBroken) body.ApplyDamage(body.Current);
            FinishBreak();
            return eventCount;
        }

        /// <summary>Everything whole again: parts back, stage 0, body integrity full. Clears the events.</summary>
        public void Reset()
        {
            for (var i = 0; i < parts.Length; i++)
            {
                partIntegrity[i] = parts[i].MaxIntegrity;
                gone[i] = false;
            }
            body.Reset();
            BodyStage = 0;
            broken = false;
            eventCount = 0;
        }

        private void DamageBody(float amount)
        {
            if (!(amount > 0f)) return;
            if (body.ApplyDamage(amount))
            {
                FinishBreak();
                return;
            }

            var stage = StageFor(body.Fraction);
            if (stage <= BodyStage) return;

            BodyStage = stage;
            Add(AssemblyEventKind.BodyStageChanged, -1, stage);
            for (var i = 0; i < parts.Length; i++)
            {
                var forcedAt = parts[i].DetachAtBodyStage;
                if (!gone[i] && forcedAt > 0 && forcedAt <= stage) Remove(i);
            }
        }

        private void FinishBreak()
        {
            for (var i = 0; i < parts.Length; i++)
                if (!gone[i]) Remove(i);
            broken = true;
            Add(AssemblyEventKind.BodyBroken, -1, BodyStage);
        }

        // Stage k begins once the body's share drops to stageFractions[k - 1] (descending).
        private int StageFor(float fraction)
        {
            var stage = 0;
            while (stage < stageFractions.Length && fraction <= stageFractions[stage]) stage++;
            return stage;
        }

        private void Remove(int index)
        {
            gone[index] = true;
            partIntegrity[index] = 0f;
            Add(parts[index].Kind == AssemblyPartKind.Glass ? AssemblyEventKind.GlassShattered : AssemblyEventKind.PartDetached, index, 0);
        }

        private void Add(AssemblyEventKind kind, int partIndex, int stage) =>
            events[eventCount++] = new AssemblyEvent(kind, partIndex, stage);

        private static Vector3 ClosestPoint(Vector3 point, Vector3 min, Vector3 max) =>
            new Vector3(Mathf.Clamp(point.x, min.x, max.x), Mathf.Clamp(point.y, min.y, max.y), Mathf.Clamp(point.z, min.z, max.z));
    }
}
