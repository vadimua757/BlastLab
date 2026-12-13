using UnityEngine;

namespace BlastLab.Simulation
{
    /// <summary>
    /// Game tuning for breaking blocks. All values are abstract game numbers chosen for the look and feel,
    /// not physical properties of any real material. Create via Assets ▸ Create ▸ BlastLab ▸ Destruction Settings.
    /// </summary>
    [CreateAssetMenu(fileName = "DestructionSettings", menuName = "BlastLab/Destruction Settings")]
    public sealed class DestructionSettings : ScriptableObject
    {
        [Header("Integrity (game points)")]
        [Tooltip("Tier 1 (Fragile) to tier 5 (Reinforced). Each tier must be at least as tough as the previous one.")]
        [SerializeField] private float[] integrityPerTier = { 20f, 40f, 70f, 110f, 160f };

        [Header("Impacts")]
        [Tooltip("Collision impulses below this do no damage (resting contacts, gentle bumps).")]
        [SerializeField, Min(0f)] private float impactDamageThreshold = 3f;
        [Tooltip("Game damage per unit of collision impulse above the threshold.")]
        [SerializeField, Min(0f)] private float impactDamagePerImpulse = 4f;
        [Tooltip("A resting block starts moving when something hits it faster than this (m/s).")]
        [SerializeField, Min(0f)] private float wakeSpeed = 1.5f;
        [Tooltip("Rigidbody mass per grid cell of a block.")]
        [SerializeField, Min(0.01f)] private float massPerCell = 1f;

        [Header("Impacts on multi-part objects (car, bicycle)")]
        [Tooltip("Hits that change the object's speed by less than this (m/s) do no damage. Ordinary landings after a push stay below it.")]
        [SerializeField, Min(0f)] private float assemblyImpactSpeedThreshold = 6f;
        [Tooltip("Game damage per m/s of speed change above the threshold.")]
        [SerializeField, Min(0f)] private float assemblyImpactDamagePerSpeed = 3f;
        [Tooltip("Most damage one hit can do, as a share of the body's integrity.")]
        [SerializeField, Range(0f, 1f)] private float assemblyImpactMaxShare = 0.15f;

        [Header("Debris")]
        [Tooltip("Chunks prepared at scene start. When all are in use, the oldest chunk is reused.")]
        [SerializeField, Min(8)] private int debrisCapacity = 300;
        [Tooltip("Chunk size relative to a grid cell (slightly smaller leaves visible gaps).")]
        [SerializeField, Range(0.5f, 1f)] private float debrisScale = 0.9f;
        [Tooltip("Random spread speed given to chunks when a block breaks (m/s).")]
        [SerializeField, Min(0f)] private float debrisScatter = 1.5f;
        [SerializeField, Min(0.5f)] private float debrisLifetime = 20f;
        [Tooltip("Time over which a chunk shrinks away at the end of its life.")]
        [SerializeField, Min(0.05f)] private float debrisFadeTime = 1f;

        [Header("Pieces and chips")]
        [Tooltip("Most break pieces one object may have: its break pieces, detached parts and physical chips together.")]
        [SerializeField, Min(1)] private int maxPiecesPerObject = 24;
        [Tooltip("Pieces kept free under the limit for chips (content check: biggest break + parts + this <= limit).")]
        [SerializeField, Min(0)] private int minChipReserve = 2;
        [Tooltip("Game damage of one hit that knocks chips off an object without breaking it.")]
        [SerializeField, Min(0f)] private float chipHitDamage = 8f;
        [Tooltip("Fewest physical chips one strong hit or break tries to knock off.")]
        [SerializeField, Min(0)] private int chipsPerHitMin = 2;
        [Tooltip("Most physical chips one strong hit or break tries to knock off.")]
        [SerializeField, Min(0)] private int chipsPerHitMax = 4;
        [Tooltip("Seconds before the same object can chip again.")]
        [SerializeField, Min(0f)] private float chipHitCooldown = 0.3f;
        [Tooltip("Physical chips started per frame across the scene.")]
        [SerializeField, Min(0)] private int maxChipsPerFrame = 8;
        [Tooltip("Seconds a chip lies before it shrinks away.")]
        [SerializeField, Min(0.5f)] private float chipLifetime = 5f;
        [Tooltip("Free debris pool slots chips never use, so they never push out break pieces.")]
        [SerializeField, Min(0)] private int chipPoolReserve = 24;
        [Tooltip("Fastest a chip may fly off (m/s), so small pieces do not shoot away.")]
        [SerializeField, Min(0f)] private float chipMaxSpeed = 6f;

        public float ImpactDamageThreshold => impactDamageThreshold;
        public float ImpactDamagePerImpulse => impactDamagePerImpulse;
        public float WakeSpeed => wakeSpeed;
        public float MassPerCell => massPerCell;
        public float AssemblyImpactSpeedThreshold => assemblyImpactSpeedThreshold;
        public float AssemblyImpactDamagePerSpeed => assemblyImpactDamagePerSpeed;
        public float AssemblyImpactMaxShare => assemblyImpactMaxShare;
        public int DebrisCapacity => debrisCapacity;
        public float DebrisScale => debrisScale;
        public float DebrisScatter => debrisScatter;
        public float DebrisLifetime => debrisLifetime;
        public float DebrisFadeTime => debrisFadeTime;
        public int MaxPiecesPerObject => maxPiecesPerObject;
        public int MinChipReserve => minChipReserve;
        public float ChipHitDamage => chipHitDamage;
        public int ChipsPerHitMin => Mathf.Min(chipsPerHitMin, chipsPerHitMax);
        public int ChipsPerHitMax => Mathf.Max(chipsPerHitMin, chipsPerHitMax);
        public float ChipHitCooldown => chipHitCooldown;
        public int MaxChipsPerFrame => maxChipsPerFrame;
        public float ChipLifetime => chipLifetime;
        public int ChipPoolReserve => chipPoolReserve;
        public float ChipMaxSpeed => chipMaxSpeed;

        /// <summary>Builds the per-tier integrity table. Throws if the values are invalid.</summary>
        public IntegrityTable CreateIntegrityTable() => new IntegrityTable(integrityPerTier);
    }
}
