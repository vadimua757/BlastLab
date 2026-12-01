using BlastLab.Application;
using UnityEngine;

namespace BlastLab.Core
{
    /// <summary>Applies game time settings to Unity's global <see cref="Time"/>.</summary>
    public sealed class UnityTimeTarget : ITimeTarget
    {
        public void Apply(float timeScale, float fixedDeltaTime)
        {
            Time.timeScale = timeScale;
            Time.fixedDeltaTime = fixedDeltaTime;
        }
    }
}
