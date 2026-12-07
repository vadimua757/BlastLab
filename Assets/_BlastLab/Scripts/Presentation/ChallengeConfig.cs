using System.Collections.Generic;
using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// One challenge level: the start structure (with targets), the charge limit, the share of targets to knock down,
    /// the star thresholds and the charges the player may use. Built with BlastLab ▸ Challenges ▸ Authoring…
    /// and checked with BlastLab ▸ Validate Challenges. Abstract game values only.
    /// </summary>
    [CreateAssetMenu(fileName = "challenge_new", menuName = "BlastLab/Challenge")]
    public sealed class ChallengeConfig : ScriptableObject
    {
        public const int MinCharges = 1;
        public const int MaxChargeLimit = 5;

        [Tooltip("Stable id saved in the progress file. Lowercase letters, digits and '_'. Do not rename after release.")]
        [SerializeField] private string id = "challenge_new";
        [SerializeField] private string displayName = "New Challenge";
        [SerializeField] private List<ChallengeObjectEntry> startObjects = new List<ChallengeObjectEntry>();
        [SerializeField, Range(MinCharges, MaxChargeLimit)] private int maxCharges = 3;
        [Tooltip("Share of the targets that must be knocked down (rounded up).")]
        [SerializeField, Range(0.5f, 1f)] private float requiredTargetShare = 1f;
        [Tooltip("Completing with this many charges or fewer earns 2 stars (3-star ≤ 2-star ≤ max).")]
        [SerializeField, Range(MinCharges, MaxChargeLimit)] private int twoStarCharges = 2;
        [Tooltip("Completing with this many charges or fewer earns 3 stars.")]
        [SerializeField, Range(MinCharges, MaxChargeLimit)] private int threeStarCharges = 1;
        [Tooltip("Charges shown in the catalog during this level. Empty = every charge.")]
        [SerializeField] private List<SandboxObjectConfig> allowedCharges = new List<SandboxObjectConfig>();

        public string Id => id;
        public string DisplayName => displayName;
        public IReadOnlyList<ChallengeObjectEntry> StartObjects => startObjects;
        public int MaxCharges => maxCharges;
        public float RequiredTargetShare => requiredTargetShare;
        public int TwoStarCharges => twoStarCharges;
        public int ThreeStarCharges => threeStarCharges;
        public IReadOnlyList<SandboxObjectConfig> AllowedCharges => allowedCharges;

        /// <summary>
        /// Game description for the Domain layer: start objects get instance ids 1, 2, 3… in list order.
        /// Throws if the data is invalid (no targets, thresholds out of order, empty entries).
        /// </summary>
        public ChallengeSpec ToSpec()
        {
            var objects = new List<PlacedObject>(startObjects.Count);
            for (var i = 0; i < startObjects.Count; i++)
            {
                var entry = startObjects[i];
                if (!ObjectId.IsValid(entry.objectId))
                    throw new System.ArgumentException($"{name}: start object {i} has an invalid id '{entry.objectId}'.");
                objects.Add(new PlacedObject(i + 1, new ObjectId(entry.objectId),
                    new GridVector(entry.cell.x, entry.cell.y, entry.cell.z), entry.rotation, entry.isTarget));
            }

            var charges = new List<ObjectId>(allowedCharges.Count);
            foreach (var charge in allowedCharges)
            {
                if (charge == null) throw new System.ArgumentException($"{name}: the allowed charges list has an empty slot.");
                charges.Add(new ObjectId(charge.Id));
            }

            return new ChallengeSpec(id, objects, maxCharges, requiredTargetShare, twoStarCharges, threeStarCharges, charges);
        }

#if UNITY_EDITOR
        /// <summary>Editor tools only: replaces the level data (placeholder generator, authoring window).</summary>
        public void EditorSetup(string levelId, string levelName, IEnumerable<ChallengeObjectEntry> objects, int chargeLimit,
            float targetShare, int twoStar, int threeStar, IEnumerable<SandboxObjectConfig> charges)
        {
            id = levelId;
            displayName = levelName;
            startObjects = new List<ChallengeObjectEntry>(objects);
            maxCharges = chargeLimit;
            requiredTargetShare = targetShare;
            twoStarCharges = twoStar;
            threeStarCharges = threeStar;
            allowedCharges = new List<SandboxObjectConfig>(charges);
        }

        /// <summary>Editor tools only: replaces the start structure.</summary>
        public void EditorSetStartObjects(IEnumerable<ChallengeObjectEntry> objects) =>
            startObjects = new List<ChallengeObjectEntry>(objects);
#endif

        private void OnValidate()
        {
            if (!ObjectId.IsValid(id))
                Debug.LogWarning($"{name}: id '{id}' is invalid. Use lowercase letters, digits and '_'.", this);
            maxCharges = Mathf.Clamp(maxCharges, MinCharges, MaxChargeLimit);
            twoStarCharges = Mathf.Clamp(twoStarCharges, MinCharges, maxCharges);
            threeStarCharges = Mathf.Clamp(threeStarCharges, MinCharges, twoStarCharges);
        }
    }
}
