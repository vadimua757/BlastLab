using System;
using System.Collections.Generic;

namespace BlastLab.Application
{
    /// <summary>
    /// Object pool with a hard size limit, for effects and sounds. Never creates more than <see cref="Capacity"/>
    /// items. When every item is in use, <see cref="Get"/> takes over the oldest one (so the newest effect always
    /// shows). Plain C#: the create/get/release callbacks decide what "using" an item means.
    /// </summary>
    public sealed class BoundedPool<T> where T : class
    {
        private readonly Func<T> create;
        private readonly Action<T> onGet;
        private readonly Action<T> onRelease;
        private readonly Stack<T> free;
        private readonly List<T> active; // oldest first

        public BoundedPool(Func<T> create, Action<T> onGet, Action<T> onRelease, int capacity, bool prewarm = true)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            this.create = create ?? throw new ArgumentNullException(nameof(create));
            this.onGet = onGet;
            this.onRelease = onRelease;
            Capacity = capacity;
            free = new Stack<T>(capacity);
            active = new List<T>(capacity);

            if (!prewarm) return;
            for (var i = 0; i < capacity; i++)
            {
                var item = create();
                CreatedCount++;
                onRelease?.Invoke(item);
                free.Push(item);
            }
        }

        public int Capacity { get; }
        public int CreatedCount { get; private set; }
        public int ActiveCount => active.Count;

        /// <summary>Items in use, oldest first. Do not modify.</summary>
        public IReadOnlyList<T> Active => active;

        /// <summary>Returns a ready item: a free one, a new one (below capacity), or the oldest active one.</summary>
        public T Get()
        {
            T item;
            if (free.Count > 0)
            {
                item = free.Pop();
            }
            else if (CreatedCount < Capacity)
            {
                item = create();
                CreatedCount++;
            }
            else
            {
                item = active[0];
                active.RemoveAt(0);
                onRelease?.Invoke(item);
            }

            active.Add(item);
            onGet?.Invoke(item);
            return item;
        }

        /// <summary>Gives an item back. Items that are not active (already released, or foreign) are ignored.</summary>
        public void Release(T item)
        {
            if (!active.Remove(item)) return;
            onRelease?.Invoke(item);
            free.Push(item);
        }

        /// <summary>Releases every active item.</summary>
        public void ReleaseAll()
        {
            for (var i = active.Count - 1; i >= 0; i--) Release(active[i]);
        }
    }
}
