using System;
using System.Collections.Generic;

namespace BlastLab.Domain
{
    /// <summary>
    /// The objects placed on the sandbox. Stores data only; whether a placement is allowed is decided by
    /// <see cref="PlacementRules"/>. Saved and restored as a whole in later tasks.
    /// </summary>
    public sealed class SandboxLayout
    {
        private readonly List<PlacedObject> objects = new List<PlacedObject>();
        private int nextInstanceId = 1;

        public IReadOnlyList<PlacedObject> Objects => objects;

        public int Count => objects.Count;

        /// <summary>Returns a new instance id that has not been used in this layout.</summary>
        public int ReserveInstanceId() => nextInstanceId++;

        /// <summary>Adds an object. Its InstanceId must be unique (undo re-adds removed objects with their old id).</summary>
        public void Add(PlacedObject placed)
        {
            if (placed.InstanceId < 1)
                throw new ArgumentException("InstanceId must be 1 or greater; use ReserveInstanceId().", nameof(placed));
            if (IndexOf(placed.InstanceId) >= 0)
                throw new InvalidOperationException($"Instance {placed.InstanceId} is already in the layout.");

            objects.Add(placed);
            if (placed.InstanceId >= nextInstanceId) nextInstanceId = placed.InstanceId + 1;
        }

        /// <summary>Replaces the stored object with the same InstanceId. Returns false if it is not in the layout.</summary>
        public bool Replace(PlacedObject placed)
        {
            var index = IndexOf(placed.InstanceId);
            if (index < 0) return false;
            objects[index] = placed;
            return true;
        }

        public bool Remove(int instanceId, out PlacedObject removed)
        {
            var index = IndexOf(instanceId);
            if (index < 0)
            {
                removed = default;
                return false;
            }

            removed = objects[index];
            objects.RemoveAt(index);
            return true;
        }

        public bool TryGet(int instanceId, out PlacedObject placed)
        {
            var index = IndexOf(instanceId);
            placed = index >= 0 ? objects[index] : default;
            return index >= 0;
        }

        public void Clear()
        {
            objects.Clear();
            nextInstanceId = 1;
        }

        private int IndexOf(int instanceId)
        {
            for (var i = 0; i < objects.Count; i++)
                if (objects[i].InstanceId == instanceId) return i;
            return -1;
        }
    }
}
