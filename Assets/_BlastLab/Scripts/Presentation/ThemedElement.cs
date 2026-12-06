using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Base of the UI kit components: takes its look from a <see cref="UiTheme"/>.
    /// In play mode the theme is applied once in Awake; in the editor it is reapplied when the theme asset changes.
    /// Values are written only when they differ, so restyling an already styled scene does not mark it dirty;
    /// an actual change in the editor (not playing) marks the object dirty so the scene or prefab saves it.
    /// </summary>
    [ExecuteAlways]
    public abstract class ThemedElement : MonoBehaviour
    {
        [SerializeField] private UiTheme theme;

#if UNITY_EDITOR
        private UiTheme subscribedTheme;
#endif

        public UiTheme Theme
        {
            get => theme;
            set
            {
                AssignTheme(value);
                Apply();
            }
        }

        /// <summary>Restyles the element from the theme. Does nothing without a theme.</summary>
        public void Apply()
        {
            if (theme != null) ApplyTheme(theme);
        }

        protected abstract void ApplyTheme(UiTheme uiTheme);

        /// <summary>Sets the theme without restyling; the caller applies once after its other changes.</summary>
        protected void AssignTheme(UiTheme value)
        {
            theme = value;
#if UNITY_EDITOR
            Resubscribe();
#endif
        }

        protected virtual void Awake()
        {
            if (UnityEngine.Application.isPlaying) Apply();
        }

#if UNITY_EDITOR
        protected virtual void OnEnable()
        {
            if (UnityEngine.Application.isPlaying) return;
            Resubscribe();
            Apply();
        }

        protected virtual void OnDisable() => Unsubscribe();

        protected virtual void OnValidate()
        {
            if (UnityEngine.Application.isPlaying) return;
            Resubscribe();
            // Graphics must not be changed inside OnValidate itself.
            UnityEditor.EditorApplication.delayCall += DelayedApply;
        }

        private void DelayedApply()
        {
            if (this != null && isActiveAndEnabled) Apply();
        }

        private void OnThemeChanged() => UnityEditor.EditorApplication.delayCall += DelayedApply;

        private void Resubscribe()
        {
            if (subscribedTheme == theme) return;
            Unsubscribe();
            if (theme == null || UnityEngine.Application.isPlaying) return;
            subscribedTheme = theme;
            subscribedTheme.Changed += OnThemeChanged;
        }

        private void Unsubscribe()
        {
            if (subscribedTheme != null) subscribedTheme.Changed -= OnThemeChanged;
            subscribedTheme = null;
        }
#endif

        /// <summary>
        /// Call after a value of <paramref name="target"/> was actually changed. In the editor (not playing) the object
        /// is marked dirty so the change is saved. Prefab assets that are not open in a prefab stage are skipped:
        /// they are restyled only through the prefab tools. Does nothing in play mode and in players.
        /// </summary>
        protected static void MarkChanged(Object target)
        {
#if UNITY_EDITOR
            if (target == null || UnityEngine.Application.isPlaying) return;
            if (UnityEditor.EditorUtility.IsPersistent(target)) return;
            UnityEditor.EditorUtility.SetDirty(target);
            if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(target))
                UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            var go = target is Component component ? component.gameObject : target as GameObject;
            if (go == null) return;
            var scene = go.scene;
            if (scene.IsValid() && !UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(scene))
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
#endif
        }

        protected static void SetColor(Graphic graphic, Color color)
        {
            if (graphic == null || graphic.color == color) return;
            graphic.color = color;
            MarkChanged(graphic);
        }

        protected static void SetRaycast(Graphic graphic, bool value)
        {
            if (graphic == null || graphic.raycastTarget == value) return;
            graphic.raycastTarget = value;
            MarkChanged(graphic);
        }

        protected static void SetSprite(Image image, Sprite sprite, Image.Type type)
        {
            if (image == null || sprite == null) return;
            if (image.sprite != sprite)
            {
                image.sprite = sprite;
                MarkChanged(image);
            }
            if (image.type != type)
            {
                image.type = type;
                MarkChanged(image);
            }
        }

        /// <summary>Plain rectangle: no sprite, simple type (a white rect tinted by the colour).</summary>
        protected static void ClearSprite(Image image)
        {
            if (image == null) return;
            if (image.sprite != null)
            {
                image.sprite = null;
                MarkChanged(image);
            }
            if (image.type != Image.Type.Simple)
            {
                image.type = Image.Type.Simple;
                MarkChanged(image);
            }
        }

        protected static void SetActive(GameObject go, bool active)
        {
            if (go == null || go.activeSelf == active) return;
            go.SetActive(active);
            MarkChanged(go);
        }
    }
}
