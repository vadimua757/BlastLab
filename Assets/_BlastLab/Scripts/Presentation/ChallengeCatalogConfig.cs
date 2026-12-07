using System.Collections.Generic;
using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>The challenge levels in play order (each next level opens after a star on the previous one).</summary>
    [CreateAssetMenu(fileName = "ChallengeCatalog", menuName = "BlastLab/Challenge Catalog")]
    public sealed class ChallengeCatalogConfig : ScriptableObject
    {
        [SerializeField] private List<ChallengeConfig> levels = new List<ChallengeConfig>();

        public IReadOnlyList<ChallengeConfig> Levels => levels;

        /// <summary>Builds the Domain catalog. Throws on empty slots, invalid levels or duplicate ids.</summary>
        public ChallengeCatalog BuildCatalog()
        {
            var specs = new List<ChallengeSpec>(levels.Count);
            foreach (var level in levels)
            {
                if (level == null) throw new System.ArgumentException($"{name}: the challenge catalog has an empty slot.");
                specs.Add(level.ToSpec());
            }
            return new ChallengeCatalog(specs);
        }

        /// <summary>Finds a level's config (name for the UI). Linear search; the list is small.</summary>
        public bool TryGetConfig(string challengeId, out ChallengeConfig config)
        {
            foreach (var level in levels)
            {
                if (level != null && level.Id == challengeId)
                {
                    config = level;
                    return true;
                }
            }
            config = null;
            return false;
        }

#if UNITY_EDITOR
        /// <summary>Editor tools only: replaces the level list.</summary>
        public void EditorSetLevels(IEnumerable<ChallengeConfig> configs) => levels = new List<ChallengeConfig>(configs);
#endif
    }
}
