using System.Collections.Generic;

namespace BlastLab.Simulation
{
    /// <summary>
    /// Keeps track of which charges go off and when. Each charge can be scheduled once per launch,
    /// so chain reactions cannot loop. Times are plain seconds; the caller passes the clock.
    /// </summary>
    public sealed class DetonationQueue
    {
        private readonly List<(int id, float time)> pending = new List<(int id, float time)>();
        private readonly HashSet<int> seen = new HashSet<int>();

        public int PendingCount => pending.Count;

        /// <summary>True if the charge was already scheduled or has gone off in this launch.</summary>
        public bool IsScheduled(int chargeId) => seen.Contains(chargeId);

        /// <summary>Schedules a charge. Returns false if it was already scheduled or has gone off.</summary>
        public bool Schedule(int chargeId, float time)
        {
            if (!seen.Add(chargeId)) return false;
            pending.Add((chargeId, time));
            return true;
        }

        /// <summary>Moves every charge due at <paramref name="now"/> into <paramref name="due"/>, earliest first.</summary>
        public void CollectDue(float now, List<int> due)
        {
            due.Clear();
            if (pending.Count == 0) return;

            pending.Sort((a, b) => a.time.CompareTo(b.time));
            var count = 0;
            while (count < pending.Count && pending[count].time <= now)
            {
                due.Add(pending[count].id);
                count++;
            }
            if (count > 0) pending.RemoveRange(0, count);
        }

        /// <summary>Forgets everything (new launch).</summary>
        public void Clear()
        {
            pending.Clear();
            seen.Clear();
        }
    }
}
