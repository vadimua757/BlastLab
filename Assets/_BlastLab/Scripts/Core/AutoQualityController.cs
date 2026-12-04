using System;
using BlastLab.Application;
using UnityEngine;

namespace BlastLab.Core
{
    /// <summary>
    /// Runs <see cref="AutoQualityPolicy"/> in the sandbox when the player chose Auto quality: on a sustained low
    /// frame rate it moves one level down and saves that level for this device, so the next start begins there.
    /// </summary>
    public sealed class AutoQualityController
    {
        private readonly IPreferencesRepository repository;
        private readonly AutoQualityPolicy policy;
        private readonly Func<bool> suspended;
        private bool finished;

        /// <param name="suspended">True while measurements must not count (the dev benchmark switches levels itself).</param>
        public AutoQualityController(IPreferencesRepository repository, AutoQualityPolicy policy, Func<bool> suspended)
        {
            this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
            this.policy = policy ?? throw new ArgumentNullException(nameof(policy));
            this.suspended = suspended ?? (() => false);
        }

        public void Tick(float unscaledDeltaTime)
        {
            if (finished) return;
            if (suspended())
            {
                policy.Restart();
                return;
            }
            if (!policy.AddFrame(unscaledDeltaTime)) return;

            var current = PreferencesApplier.CurrentLevel;
            var lower = QualityLevels.Lower(QualitySettings.names, current);
            var preferences = repository.Load();
            if (lower == null || !preferences.IsAutoQuality)
            {
                finished = true; // already at the cheapest level, or the player picked a level by hand
                return;
            }

            PreferencesApplier.SetQualityLevel(lower);
            if (!repository.TrySave(preferences.With(detectedQuality: lower), out var error))
                Debug.LogWarning("Auto quality: " + error);
            Debug.Log($"Auto quality: {current} -> {lower} (below {policy.MinFps:0} fps)");
        }
    }
}
