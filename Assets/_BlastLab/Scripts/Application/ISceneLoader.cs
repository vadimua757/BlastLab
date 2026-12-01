using System;

namespace BlastLab.Application
{
    /// <summary>Loads and unloads content scenes. Implemented in Core with Unity's SceneManager; faked in tests.</summary>
    public interface ISceneLoader
    {
        /// <summary>Loads <paramref name="sceneName"/> additively, makes it the active scene, then calls <paramref name="onLoaded"/>.</summary>
        void LoadAdditive(string sceneName, Action onLoaded);

        /// <summary>Unloads <paramref name="sceneName"/>, then calls <paramref name="onUnloaded"/>.</summary>
        void Unload(string sceneName, Action onUnloaded);
    }
}
