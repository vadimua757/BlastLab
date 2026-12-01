using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>Added to every spawned sandbox object, so a tapped collider can be traced back to its layout entry.</summary>
    public sealed class PlacedObjectView : MonoBehaviour
    {
        public int InstanceId { get; private set; }

        public void Bind(int instanceId) => InstanceId = instanceId;
    }
}
