using BlastLab.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BlastLab.Editor
{
    /// <summary>
    /// Adds the splinter particles (TASK 015) to the Sandbox scene (BlastLab ▸ Set Up Splinter Bursts): a "Splinters"
    /// object with a <see cref="SplinterBurstView"/>, its emitter template (<see cref="SplinterBurstView.TemplatePath"/>,
    /// when it exists) and the bootstrapper references. Safe to run again: it reuses what is there and saves only on change.
    /// Batch mode: <c>-executeMethod BlastLab.Editor.SplinterSceneSetup.Apply</c>.
    /// </summary>
    public static class SplinterSceneSetup
    {
        public const string ScenePath = "Assets/_BlastLab/Scenes/Sandbox.unity";
        public const string ObjectName = "Splinters";

        // Found by name: the Editor assembly does not reference Core (see AGENTS.md).
        private const string SandboxBootstrapperType = "SandboxBootstrapper";

        [MenuItem("BlastLab/Set Up Splinter Bursts")]
        public static void ApplyFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Apply();
        }

        public static void Apply()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); // FIRST (objects loaded earlier would unload)
            var changed = Configure(scene);
            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            Debug.Log(changed ? "BlastLab: splinter bursts set up in the Sandbox scene." : "BlastLab: splinter bursts already set up.");
        }

        /// <summary>Adds or updates the splinter view in <paramref name="scene"/>; true when something changed.</summary>
        public static bool Configure(Scene scene)
        {
            MonoBehaviour bootstrapper = null;
            SplinterBurstView view = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (view == null) view = root.GetComponentInChildren<SplinterBurstView>(true);
                if (bootstrapper != null) continue;
                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour != null && behaviour.GetType().Name == SandboxBootstrapperType)
                    {
                        bootstrapper = behaviour;
                        break;
                    }
            }
            if (bootstrapper == null)
            {
                Debug.LogError($"BlastLab: {scene.name} has no SandboxBootstrapper.");
                return false;
            }

            var changed = false;
            if (view == null)
            {
                var go = new GameObject(ObjectName);
                SceneManager.MoveGameObjectToScene(go, scene);
                view = go.AddComponent<SplinterBurstView>();
                changed = true;
            }

            var template = AssetDatabase.LoadAssetAtPath<GameObject>(SplinterBurstView.TemplatePath);
            if (template != null) changed |= SetReference(view, "emitterTemplate", template);

            var vfx = AssetDatabase.LoadAssetAtPath<VfxSettings>(CatalogValidator.VfxSettingsPath);
            changed |= SetReference(bootstrapper, "splinters", view);
            if (vfx != null) changed |= SetReference(bootstrapper, "vfxSettings", vfx);
            return changed;
        }

        private static bool SetReference(Object target, string property, Object value)
        {
            var serialized = new SerializedObject(target);
            var field = serialized.FindProperty(property);
            if (field == null)
            {
                Debug.LogError($"BlastLab: {target.GetType().Name} has no field {property}.");
                return false;
            }
            if (field.objectReferenceValue == value) return false;
            field.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }
    }
}
