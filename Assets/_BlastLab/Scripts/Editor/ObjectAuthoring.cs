using System.Collections.Generic;
using BlastLab.Domain;
using BlastLab.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// Adds a new object to the sandbox catalog in one step: prefab (model fitted to the footprint, pivot at the
    /// bottom centre, box collider), config, catalog entry, fracture set and icon. Used by BlastLab ▸ New Object…
    /// and callable from code.
    /// </summary>
    public static class ObjectAuthoring
    {
        public const string PrefabDir = "Assets/_BlastLab/Prefabs/Objects";
        public const string CatalogDir = "Assets/_BlastLab/ScriptableObjects/Catalog";
        public const string CatalogPath = CatalogDir + "/ObjectCatalog.asset";
        public const float CellSize = 0.5f;

        /// <summary>Problems that stop the request; empty when it can be created.</summary>
        public static List<string> Validate(ObjectRequest request)
        {
            var problems = new List<string>();
            if (request.Model == null) problems.Add("Choose a model (FBX or prefab).");
            else if (request.Model.GetComponentsInChildren<MeshRenderer>(true).Length == 0) problems.Add("The model has no MeshRenderer.");

            if (!ObjectId.IsValid(request.Id)) problems.Add("Id: lowercase letters, digits and '_' only (e.g. block_oil_tank).");
            else if (IdExists(request.Id)) problems.Add($"Id '{request.Id}' is already used.");

            if (string.IsNullOrWhiteSpace(request.DisplayName)) problems.Add("Enter a display name.");
            if (request.SizeInCells.x < 1 || request.SizeInCells.y < 1 || request.SizeInCells.z < 1) problems.Add("Size must be at least 1 cell on every axis.");
            if (request.Category == ObjectCategory.Charge && (request.ChargePowerLevel < 1 || request.ChargePowerLevel > 5)) problems.Add("Charge power level must be 1–5.");
            return problems;
        }

        public static bool IdExists(string id)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>($"{CatalogDir}/{id}.asset") != null) return true;
            if (AssetDatabase.LoadAssetAtPath<Object>($"{PrefabDir}/{id}.prefab") != null) return true;
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(CatalogPath);
            if (catalog == null) return false;
            foreach (var config in catalog.Objects)
                if (config != null && config.Id == id) return true;
            return false;
        }

        /// <summary>Suggests a footprint from the model's size (rounded to whole 0.5 m cells, at least one).</summary>
        public static Vector3Int SuggestCells(GameObject model)
        {
            var size = ModelSize(model);
            return new Vector3Int(
                Mathf.Max(1, Mathf.RoundToInt(size.x / CellSize)),
                Mathf.Max(1, Mathf.RoundToInt(size.y / CellSize)),
                Mathf.Max(1, Mathf.RoundToInt(size.z / CellSize)));
        }

        /// <summary>Creates everything for the request. Throws with a readable message if the request is invalid.</summary>
        public static SandboxObjectConfig Create(ObjectRequest request)
        {
            var problems = Validate(request);
            if (problems.Count > 0) throw new System.ArgumentException(string.Join("\n", problems));

            var prefab = BuildPrefab(request);
            var config = CreateConfig(request, prefab);
            AddToCatalog(config);
            if (request.Category != ObjectCategory.Charge) FractureGenerator.Generate(config);
            CatalogIconRenderer.Render(config);
            AssetDatabase.SaveAssets();
            return config;
        }

        /// <summary>Removes an object created by <see cref="Create"/> (prefab, config, icon, fracture set, catalog entry).</summary>
        public static void Delete(string id)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(CatalogPath);
            var so = new SerializedObject(catalog);
            var list = so.FindProperty("objects");
            for (var i = list.arraySize - 1; i >= 0; i--)
            {
                var entry = list.GetArrayElementAtIndex(i).objectReferenceValue as SandboxObjectConfig;
                if (entry == null || entry.Id == id) list.DeleteArrayElementAtIndex(i);
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.DeleteAsset($"{CatalogDir}/{id}.asset");
            AssetDatabase.DeleteAsset($"{PrefabDir}/{id}.prefab");
            AssetDatabase.DeleteAsset($"{CatalogIconRenderer.IconDir}/{id}.png");
            AssetDatabase.DeleteAsset($"Assets/_BlastLab/ScriptableObjects/Fracture/{id}_Fracture.asset");
            AssetDatabase.SaveAssets();
        }

        // ---------- Prefab ----------

        private static GameObject BuildPrefab(ObjectRequest request)
        {
            var footprint = (Vector3)request.SizeInCells * CellSize;
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(request.Id);
                SceneManager_Move(root, scene);
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(request.Model, scene);
                if (PrefabUtility.IsPartOfPrefabInstance(visual))
                    PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                visual.name = "Visual";
                visual.transform.SetParent(root.transform, false);

                // Drop colliders and other behaviour from the model: the root collider is the footprint.
                foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
                if (request.MaterialOverride != null)
                {
                    foreach (var renderer in visual.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var materials = new Material[renderer.sharedMaterials.Length];
                        for (var i = 0; i < materials.Length; i++) materials[i] = request.MaterialOverride;
                        renderer.sharedMaterials = materials;
                    }
                }

                Fit(root.transform, visual.transform, footprint, request.KeepProportions);

                var box = root.AddComponent<BoxCollider>();
                box.size = footprint;
                box.center = new Vector3(0f, footprint.y * 0.5f, 0f);
                return PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{request.Id}.prefab");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static void SceneManager_Move(GameObject go, UnityEngine.SceneManagement.Scene scene) =>
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);

        /// <summary>Scales and moves the visual so it fits the footprint with its bottom centre at the pivot.</summary>
        public static void Fit(Transform root, Transform visual, Vector3 footprint, bool keepProportions)
        {
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            visual.localScale = Vector3.one;
            var bounds = WorldBounds(visual);

            // Line the long horizontal side up with the long side of the footprint.
            if ((bounds.size.x > bounds.size.z) != (footprint.x > footprint.z) && Mathf.Abs(footprint.x - footprint.z) > 0.01f)
            {
                visual.localRotation = Quaternion.Euler(0f, 90f, 0f);
                bounds = WorldBounds(visual);
            }

            var ratio = new Vector3(footprint.x / bounds.size.x, footprint.y / bounds.size.y, footprint.z / bounds.size.z) * 0.98f;
            if (keepProportions)
            {
                var uniform = Mathf.Min(ratio.x, Mathf.Min(ratio.y, ratio.z));
                ratio = Vector3.one * uniform;
            }
            visual.localScale = ratio;
            bounds = WorldBounds(visual);
            visual.localPosition = -new Vector3(bounds.center.x - root.position.x, bounds.min.y - root.position.y, bounds.center.z - root.position.z);
        }

        private static Bounds WorldBounds(Transform visual)
        {
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            var bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(visual.position, Vector3.one * 0.01f);
            for (var i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static Vector3 ModelSize(GameObject model)
        {
            if (model == null) return Vector3.one * CellSize;
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
                return WorldBounds(instance.transform).size;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        // ---------- Config and catalog ----------

        private static SandboxObjectConfig CreateConfig(ObjectRequest request, GameObject prefab)
        {
            var config = ScriptableObject.CreateInstance<SandboxObjectConfig>();
            var so = new SerializedObject(config);
            so.FindProperty("id").stringValue = request.Id;
            so.FindProperty("displayName").stringValue = request.DisplayName.Trim();
            so.FindProperty("category").intValue = (int)request.Category;
            so.FindProperty("durability").intValue = (int)request.Durability;
            so.FindProperty("sizeInCells").vector3IntValue = request.SizeInCells;
            so.FindProperty("prefab").objectReferenceValue = prefab;
            so.FindProperty("chargePowerLevel").intValue = Mathf.Clamp(request.ChargePowerLevel, 1, 5);
            so.FindProperty("materialKind").intValue = (int)request.MaterialKind;
            so.FindProperty("fractureStyle").intValue = (int)request.FractureStyle;
            so.FindProperty("group").intValue = (int)request.Group;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(config, $"{CatalogDir}/{request.Id}.asset");
            return config;
        }

        /// <summary>Adds <paramref name="config"/> to the catalog (before the charges) unless it is already listed.</summary>
        public static void EnsureInCatalog(SandboxObjectConfig config)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(CatalogPath);
            foreach (var entry in catalog.Objects)
                if (entry == config) return;
            AddToCatalog(config);
        }

        // Blocks and props go before the first charge, charges at the end (the order shown in the catalog panel).
        private static void AddToCatalog(SandboxObjectConfig config)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(CatalogPath);
            var so = new SerializedObject(catalog);
            var list = so.FindProperty("objects");
            var index = list.arraySize;
            if (config.Category != ObjectCategory.Charge)
            {
                for (var i = 0; i < list.arraySize; i++)
                {
                    var entry = list.GetArrayElementAtIndex(i).objectReferenceValue as SandboxObjectConfig;
                    if (entry != null && entry.Category == ObjectCategory.Charge)
                    {
                        index = i;
                        break;
                    }
                }
            }
            list.InsertArrayElementAtIndex(index);
            list.GetArrayElementAtIndex(index).objectReferenceValue = config;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
