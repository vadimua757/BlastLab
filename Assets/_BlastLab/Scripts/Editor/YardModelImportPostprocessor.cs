using UnityEditor;

namespace BlastLab.Editor
{
    /// <summary>
    /// Applies <see cref="YardModelImportRules"/> to every model in <see cref="YardModelImportRules.SourceFolder"/> before
    /// it is imported, so a fresh clone (or a re-export from Blender) always gets the same meshes. Bump
    /// <see cref="Version"/> whenever the rules change: Unity then re-imports the affected models.
    /// </summary>
    public class YardModelImportPostprocessor : AssetPostprocessor
    {
        public const uint Version = 1;

        public override uint GetVersion() => Version;

        private void OnPreprocessModel()
        {
            if (!YardModelImportRules.IsSourceModel(assetPath)) return;
            if (assetImporter is ModelImporter importer) YardModelImportRules.Apply(importer);
        }
    }
}
