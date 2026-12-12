using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// BlastLab ▸ New Object…: add a sandbox object from a model in one click. Fills in sensible defaults, suggests
    /// the grid size from the model and creates the prefab, config, catalog entry, break pieces and icon.
    /// </summary>
    public sealed class NewObjectWindow : EditorWindow
    {
        private readonly ObjectRequest request = new ObjectRequest();
        private string lastResult;
        private MessageType lastResultType;

        [MenuItem("BlastLab/New Object…")]
        public static void Open() => GetWindow<NewObjectWindow>(true, "New Sandbox Object").minSize = new Vector2(420f, 470f);

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "1) Import a model (FBX) into Assets/_BlastLab/Art/Models/<name>.\n" +
                "2) Drop it below, fill in the fields and press Create.\n" +
                "The object appears in the Sandbox catalog with its icon and break pieces.", MessageType.Info);

            EditorGUI.BeginChangeCheck();
            request.Model = (GameObject)EditorGUILayout.ObjectField("Model (FBX / prefab)", request.Model, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck() && request.Model != null)
            {
                request.SizeInCells = ObjectAuthoring.SuggestCells(request.Model);
                if (string.IsNullOrEmpty(request.DisplayName)) request.DisplayName = ObjectNames.NicifyVariableName(request.Model.name);
                if (string.IsNullOrEmpty(request.Id)) request.Id = SuggestId(request.Model.name, request.Category);
            }

            request.Id = EditorGUILayout.TextField(new GUIContent("Id", "Stable id saved in layouts; lowercase, digits, '_'."), request.Id);
            request.DisplayName = EditorGUILayout.TextField("Display name", request.DisplayName);
            request.Category = (ObjectCategory)EditorGUILayout.EnumPopup("Category", request.Category);
            request.Group = (CatalogGroup)EditorGUILayout.EnumPopup(new GUIContent("Catalog tab", "Auto = by category (Prop: Yard)."), request.Group);

            if (request.Category == ObjectCategory.Charge)
            {
                request.ChargePowerLevel = EditorGUILayout.IntSlider(new GUIContent("Power level", "Abstract game level 1–5 (BlastSettings)."), request.ChargePowerLevel, 1, 5);
            }
            else
            {
                request.Durability = (DurabilityTier)EditorGUILayout.EnumPopup(new GUIContent("Durability", "Abstract toughness 1–5."), request.Durability);
                request.MaterialKind = (MaterialKind)EditorGUILayout.EnumPopup(new GUIContent("Material", "Physics, dust and sound of the pieces."), request.MaterialKind);
                request.FractureStyle = (FractureStyle)EditorGUILayout.EnumPopup(new GUIContent("Break style", StyleHint(request.FractureStyle)), request.FractureStyle);
                EditorGUILayout.LabelField(" ", StyleHint(request.FractureStyle), EditorStyles.miniLabel);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                request.SizeInCells = EditorGUILayout.Vector3IntField(new GUIContent("Size (cells of 0.5 m)", "X, Y = height, Z"), request.SizeInCells);
                if (GUILayout.Button("Suggest", GUILayout.Width(70f)) && request.Model != null)
                    request.SizeInCells = ObjectAuthoring.SuggestCells(request.Model);
            }
            EditorGUILayout.LabelField(" ", $"= {request.SizeInCells.x * 0.5f} × {request.SizeInCells.y * 0.5f} × {request.SizeInCells.z * 0.5f} m", EditorStyles.miniLabel);

            request.KeepProportions = EditorGUILayout.Toggle(new GUIContent("Keep proportions", "Off: stretch the model to fill the footprint."), request.KeepProportions);
            request.MaterialOverride = (Material)EditorGUILayout.ObjectField(new GUIContent("Material (optional)", "Use when the model shows pink: its materials are not URP."), request.MaterialOverride, typeof(Material), false);

            EditorGUILayout.Space();
            var problems = ObjectAuthoring.Validate(request);
            foreach (var problem in problems) EditorGUILayout.HelpBox(problem, MessageType.Warning);

            using (new EditorGUI.DisabledScope(problems.Count > 0))
            {
                if (GUILayout.Button("Create", GUILayout.Height(32f))) CreateObject();
            }

            if (!string.IsNullOrEmpty(lastResult)) EditorGUILayout.HelpBox(lastResult, lastResultType);
        }

        private void CreateObject()
        {
            try
            {
                var config = ObjectAuthoring.Create(request);
                lastResult = $"Created '{config.DisplayName}' ({config.Id}). It is in the catalog now.";
                lastResultType = MessageType.Info;
                EditorGUIUtility.PingObject(config);
                request.Id = string.Empty;
                request.DisplayName = string.Empty;
            }
            catch (System.Exception exception)
            {
                lastResult = "Could not create the object:\n" + exception.Message;
                lastResultType = MessageType.Error;
                Debug.LogException(exception);
            }
        }

        private static string SuggestId(string modelName, ObjectCategory category)
        {
            var prefix = category == ObjectCategory.Charge ? "charge_" : category == ObjectCategory.Prop ? "prop_" : "block_";
            var chars = new System.Text.StringBuilder(prefix);
            foreach (var c in modelName.ToLowerInvariant())
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) chars.Append(c);
                else if (chars[chars.Length - 1] != '_') chars.Append('_');
            }
            return chars.ToString().TrimEnd('_');
        }

        private static string StyleHint(FractureStyle style)
        {
            switch (style)
            {
                case FractureStyle.Voronoi: return "Chunks of box parts named Box_* (procedural pieces).";
                case FractureStyle.Parts: return "The model's own parts fly apart (one piece if it is one mesh).";
                case FractureStyle.Planks: return "A plank box coming apart into boards.";
                case FractureStyle.Staves: return "A wooden barrel: staves, hoops, lids.";
                case FractureStyle.Panels: return "A thin box: six panels (cardboard).";
                case FractureStyle.Prebuilt: return "Pieces made by BlastLab ▸ Build Yard Props (not generated here).";
                default: return string.Empty;
            }
        }
    }
}
