using System;
using System.Collections.Generic;

namespace BlastLab.Domain
{
    /// <summary>All objects the player can place. Ids are unique; the catalog is read-only after creation.</summary>
    public sealed class ObjectCatalog
    {
        private readonly Dictionary<ObjectId, ObjectSpec> specs = new Dictionary<ObjectId, ObjectSpec>();
        private readonly List<ObjectSpec> ordered = new List<ObjectSpec>();

        public ObjectCatalog(IEnumerable<ObjectSpec> objects)
        {
            if (objects == null) throw new ArgumentNullException(nameof(objects));

            foreach (var spec in objects)
            {
                if (spec == null) throw new ArgumentException("Catalog contains an empty entry.", nameof(objects));
                if (specs.ContainsKey(spec.Id)) throw new ArgumentException($"Duplicate object id '{spec.Id}'.", nameof(objects));
                specs.Add(spec.Id, spec);
                ordered.Add(spec);
            }
        }

        /// <summary>Objects in catalog order (the order shown to the player).</summary>
        public IReadOnlyList<ObjectSpec> All => ordered;

        public int Count => ordered.Count;

        public bool Contains(ObjectId id) => specs.ContainsKey(id);

        public bool TryGet(ObjectId id, out ObjectSpec spec) => specs.TryGetValue(id, out spec);
    }
}
