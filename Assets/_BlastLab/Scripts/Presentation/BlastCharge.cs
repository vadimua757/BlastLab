using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>A placed Blast Orb. Holds its power level and whether it has gone off in the current launch.</summary>
    public sealed class BlastCharge : MonoBehaviour
    {
        private Collider ownCollider;

        public int InstanceId { get; private set; }

        /// <summary>Abstract power level 1–5 (see BlastSettings).</summary>
        public int PowerLevel { get; private set; }

        public bool IsDetonated { get; private set; }

        /// <summary>Centre of the orb in world space.</summary>
        public Vector3 Center => ownCollider != null ? ownCollider.bounds.center : transform.position;

        public void Initialize(int instanceId, int powerLevel)
        {
            InstanceId = instanceId;
            PowerLevel = powerLevel;
            ownCollider = GetComponent<Collider>();
        }

        /// <summary>Hides the orb; it has done its job for this launch.</summary>
        public void MarkDetonated()
        {
            IsDetonated = true;
            gameObject.SetActive(false);
        }

        /// <summary>Back to build mode: visible and ready again.</summary>
        public void ResetState()
        {
            IsDetonated = false;
            gameObject.SetActive(true);
        }
    }
}
