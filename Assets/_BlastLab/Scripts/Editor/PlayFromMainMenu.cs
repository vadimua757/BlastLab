using UnityEditor;
using UnityEngine.SceneManagement;

namespace BlastLab.Editor
{
    /// <summary>
    /// Editor only. If Play is pressed while a content scene from Build Settings (e.g. Sandbox) is open, loads the
    /// first Build Settings scene (MainMenu) instead, because the services are created there.
    /// Any scene that is not in Build Settings, such as the Test Runner's InitTestScene, is left alone.
    /// </summary>
    /// <remarks>
    /// Compares paths, not <c>buildIndex</c>: in the Editor a scene outside Build Settings gets
    /// buildIndex = number of build scenes, so a buildIndex check would also hit the Test Runner scene
    /// and unload its controller, which hangs PlayMode tests.
    /// </remarks>
    [InitializeOnLoad]
    internal static class PlayFromMainMenu
    {
        static PlayFromMainMenu() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode) return;

            var buildScenes = EditorBuildSettings.scenes;
            if (buildScenes.Length == 0) return;

            var activePath = SceneManager.GetActiveScene().path;
            if (activePath == buildScenes[0].path) return;

            for (var i = 1; i < buildScenes.Length; i++)
            {
                if (buildScenes[i].path == activePath)
                {
                    SceneManager.LoadScene(buildScenes[0].path);
                    return;
                }
            }
        }
    }
}
