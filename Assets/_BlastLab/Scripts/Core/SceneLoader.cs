using System;
using BlastLab.Application;
using UnityEngine.SceneManagement;

namespace BlastLab.Core
{
    /// <summary><see cref="ISceneLoader"/> on top of Unity's async SceneManager. Scenes must be in Build Settings.</summary>
    public sealed class SceneLoader : ISceneLoader
    {
        public void LoadAdditive(string sceneName, Action onLoaded)
        {
            var operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
            if (operation == null)
                throw new InvalidOperationException($"Scene '{sceneName}' could not be loaded. Is it in Build Settings?");

            operation.completed += _ =>
            {
                // The active scene supplies lighting and environment settings.
                SceneManager.SetActiveScene(SceneManager.GetSceneByName(sceneName));
                onLoaded?.Invoke();
            };
        }

        public void Unload(string sceneName, Action onUnloaded)
        {
            var operation = SceneManager.UnloadSceneAsync(sceneName);
            if (operation == null)
                throw new InvalidOperationException($"Scene '{sceneName}' is not loaded.");

            operation.completed += _ => onUnloaded?.Invoke();
        }
    }
}
