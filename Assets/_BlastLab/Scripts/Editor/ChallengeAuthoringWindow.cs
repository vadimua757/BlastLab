using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Presentation;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// Building a challenge level from the sandbox (BlastLab ▸ Challenges ▸ Authoring…):
    /// 1. enter Play mode (free sandbox) and build the structure; 2. Capture copies the layout into the chosen
    /// <see cref="ChallengeConfig"/> (charges are left out; target flags of objects that stayed in place are kept);
    /// 3. select placed objects in the Hierarchy or Scene view and mark them as targets. Problems are shown live.
    /// </summary>
    public sealed class ChallengeAuthoringWindow : EditorWindow
    {
        [SerializeField] private ChallengeConfig level;
        private Vector2 scroll;
        private List<string> problems = new List<string>();
        private List<string> warnings = new List<string>();

        [MenuItem("BlastLab/Challenges/Authoring…")]
        public static void Open() => GetWindow<ChallengeAuthoringWindow>("Challenge Authoring");

        private void OnEnable() => Revalidate();

        private void OnSelectionChange() => Repaint();

        private void OnGUI()
        {
            EditorGUI.BeginChangeCheck();
            level = (ChallengeConfig)EditorGUILayout.ObjectField("Level", level, typeof(ChallengeConfig), false);
            if (EditorGUI.EndChangeCheck()) Revalidate();
            if (level == null)
            {
                EditorGUILayout.HelpBox("Pick a level asset (ScriptableObjects/Challenges) or create one: Assets ▸ Create ▸ BlastLab ▸ Challenge.",
                    MessageType.Info);
                return;
            }

            var targets = 0;
            foreach (var entry in level.StartObjects)
                if (entry.isTarget) targets++;
            EditorGUILayout.LabelField("Start objects", $"{level.StartObjects.Count} ({targets} targets)");

            var view = UnityEngine.Application.isPlaying ? FindSandboxView() : null;
            using (new EditorGUI.DisabledScope(view == null))
            {
                if (GUILayout.Button("Capture layout from Play mode")) Capture(view);
                var selected = SelectedInstanceIds(view);
                if (GUILayout.Button($"Mark selected as targets ({selected.Count})")) MarkTargets(view, selected, true);
                if (GUILayout.Button($"Unmark selected ({selected.Count})")) MarkTargets(view, selected, false);
            }
            if (view == null)
                EditorGUILayout.HelpBox("Capture and marking work in Play mode with the Sandbox scene loaded.", MessageType.None);

            if (GUILayout.Button("Validate")) Revalidate();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (problems.Count == 0) EditorGUILayout.HelpBox("Level is valid.", MessageType.Info);
            foreach (var problem in problems) EditorGUILayout.HelpBox(problem, MessageType.Warning);
            foreach (var warning in warnings) EditorGUILayout.HelpBox(warning, MessageType.Info);
            EditorGUILayout.EndScrollView();
        }

        private void Revalidate()
        {
            problems = level != null ? ChallengeCatalogValidator.ValidateLevel(level) : new List<string>();
            warnings = level != null ? ChallengeCatalogValidator.LevelWarnings(level) : new List<string>();
        }

        // Editor tool only: runtime code never searches the scene.
        private static SandboxView FindSandboxView() => Object.FindAnyObjectByType<SandboxView>();

        private void Capture(SandboxView view)
        {
            var layout = view.CurrentLayout;
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(ObjectAuthoring.CatalogPath);
            if (layout == null || catalog == null) return;

            // Targets are remembered by (item, cell): an object that did not move keeps its flag.
            var oldTargets = new HashSet<(string, Vector3Int)>();
            foreach (var entry in level.StartObjects)
                if (entry.isTarget) oldTargets.Add((entry.objectId, entry.cell));

            var entries = new List<ChallengeObjectEntry>();
            foreach (var placed in layout.Objects)
            {
                if (catalog.TryGetConfig(placed.ObjectId, out var config) && config.Category == ObjectCategory.Charge) continue;
                var cell = new Vector3Int(placed.Position.X, placed.Position.Y, placed.Position.Z);
                var id = placed.ObjectId.Value;
                entries.Add(new ChallengeObjectEntry(id, cell, placed.Rotation, oldTargets.Contains((id, cell))));
            }

            Undo.RecordObject(level, "Capture challenge layout");
            level.EditorSetStartObjects(entries);
            Save();
        }

        private void MarkTargets(SandboxView view, List<int> instanceIds, bool isTarget)
        {
            var layout = view.CurrentLayout;
            if (layout == null || instanceIds.Count == 0) return;

            var entries = new List<ChallengeObjectEntry>(level.StartObjects);
            var changed = 0;
            foreach (var instanceId in instanceIds)
            {
                if (!layout.TryGet(instanceId, out var placed)) continue;
                var cell = new Vector3Int(placed.Position.X, placed.Position.Y, placed.Position.Z);
                for (var i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (entry.objectId != placed.ObjectId.Value || entry.cell != cell) continue;
                    entry.isTarget = isTarget;
                    entries[i] = entry;
                    changed++;
                }
            }
            if (changed == 0)
            {
                Debug.LogWarning("Challenge authoring: the selected objects are not in the level yet. Capture the layout first.");
                return;
            }

            Undo.RecordObject(level, isTarget ? "Mark challenge targets" : "Unmark challenge targets");
            level.EditorSetStartObjects(entries);
            Save();
        }

        private static List<int> SelectedInstanceIds(SandboxView view)
        {
            var ids = new List<int>();
            if (view == null) return ids;
            foreach (var go in Selection.gameObjects)
            {
                var placed = go.GetComponentInParent<PlacedObjectView>();
                if (placed != null && !ids.Contains(placed.InstanceId)) ids.Add(placed.InstanceId);
            }
            return ids;
        }

        private void Save()
        {
            EditorUtility.SetDirty(level);
            AssetDatabase.SaveAssetIfDirty(level);
            Revalidate();
            Repaint();
        }
    }
}
