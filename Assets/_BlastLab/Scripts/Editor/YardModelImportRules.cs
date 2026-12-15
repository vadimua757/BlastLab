using System.Collections.Generic;
using UnityEditor;

namespace BlastLab.Editor
{
    /// <summary>
    /// Import settings of the Blender yard models (TASK 016) in <see cref="SourceFolder"/>. The FBX is a geometry source
    /// only: BlastLab ▸ Build Yard Props reads its meshes, so the import must keep the file's metres, axes, vertex order
    /// (no welding or optimisation — dent stages are matched vertex by vertex) and flat normals, and must not bring in
    /// animation, cameras or lights. <see cref="Apply"/> sets the rules; <see cref="Check"/> lists every broken one.
    /// </summary>
    public static class YardModelImportRules
    {
        /// <summary>Folder of the Blender exports (.fbx + .parts.json), with a trailing slash.</summary>
        public const string SourceFolder = "Assets/_BlastLab/Art/Models/Yard/Source/";

        /// <summary>True when <paramref name="assetPath"/> is a model in <see cref="SourceFolder"/>.</summary>
        public static bool IsSourceModel(string assetPath) =>
            !string.IsNullOrEmpty(assetPath) &&
            assetPath.Replace('\\', '/').StartsWith(SourceFolder, System.StringComparison.OrdinalIgnoreCase) &&
            assetPath.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase);

        public static void Apply(ModelImporter importer)
        {
            // Scale and axes: 1 FBX unit = 1 m (Blender exports with FBX_SCALE_UNITS), axis conversion baked into vertices.
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = true;

            // Only meshes.
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.importBlendShapes = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;

            // Geometry exactly as exported.
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.meshOptimizationFlags = 0;
            importer.weldVertices = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.generateSecondaryUV = false;
            importer.keepQuads = false;
            importer.isReadable = true;

            // Materials only carry the slot names (Paint, Rubber, Accent / Main, Trim); hierarchy kept for the part names.
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.preserveHierarchy = true;
        }

        /// <summary>Adds one line to <paramref name="problems"/> per setting that differs from <see cref="Apply"/>.</summary>
        public static void Check(ModelImporter importer, List<string> problems)
        {
            if (importer == null)
            {
                problems.Add("no ModelImporter");
                return;
            }

            var path = importer.assetPath;
            void Expect<T>(string setting, T actual, T expected)
            {
                if (!EqualityComparer<T>.Default.Equals(actual, expected))
                    problems.Add($"{path}: {setting} is {actual}, expected {expected}");
            }

            Expect("globalScale", importer.globalScale, 1f);
            Expect("useFileScale", importer.useFileScale, true);
            Expect("bakeAxisConversion", importer.bakeAxisConversion, true);
            Expect("animationType", importer.animationType, ModelImporterAnimationType.None);
            Expect("importAnimation", importer.importAnimation, false);
            Expect("importBlendShapes", importer.importBlendShapes, false);
            Expect("importCameras", importer.importCameras, false);
            Expect("importLights", importer.importLights, false);
            Expect("importVisibility", importer.importVisibility, false);
            Expect("meshCompression", importer.meshCompression, ModelImporterMeshCompression.Off);
            Expect("meshOptimizationFlags", importer.meshOptimizationFlags, (MeshOptimizationFlags)0);
            Expect("weldVertices", importer.weldVertices, false);
            Expect("importNormals", importer.importNormals, ModelImporterNormals.Import);
            Expect("importTangents", importer.importTangents, ModelImporterTangents.None);
            Expect("generateSecondaryUV", importer.generateSecondaryUV, false);
            Expect("keepQuads", importer.keepQuads, false);
            Expect("isReadable", importer.isReadable, true);
            Expect("materialImportMode", importer.materialImportMode, ModelImporterMaterialImportMode.ImportViaMaterialDescription);
            Expect("materialLocation", importer.materialLocation, ModelImporterMaterialLocation.InPrefab);
            Expect("preserveHierarchy", importer.preserveHierarchy, true);
        }
    }
}
