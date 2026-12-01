using System.Collections.Generic;
using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>The list of objects available in the sandbox, in the order shown to the player.</summary>
    [CreateAssetMenu(fileName = "ObjectCatalog", menuName = "BlastLab/Object Catalog")]
    public sealed class ObjectCatalogConfig : ScriptableObject
    {
        [SerializeField] private List<SandboxObjectConfig> objects = new List<SandboxObjectConfig>();

        public IReadOnlyList<SandboxObjectConfig> Objects => objects;

        /// <summary>Builds the Domain catalog. Throws on empty entries, invalid data or duplicate ids.</summary>
        public ObjectCatalog BuildCatalog()
        {
            var specs = new List<ObjectSpec>(objects.Count);
            foreach (var config in objects)
            {
                if (config == null) throw new System.ArgumentException($"{name}: the catalog has an empty slot.");
                specs.Add(config.ToSpec());
            }
            return new ObjectCatalog(specs);
        }

        /// <summary>Finds the visual config for an id (prefab, icon, name). Linear search; the catalog is small.</summary>
        public bool TryGetConfig(ObjectId id, out SandboxObjectConfig config)
        {
            foreach (var candidate in objects)
            {
                if (candidate != null && candidate.Id == id.Value)
                {
                    config = candidate;
                    return true;
                }
            }

            config = null;
            return false;
        }
    }
}
