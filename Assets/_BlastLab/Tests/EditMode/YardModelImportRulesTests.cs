using System.Collections.Generic;
using BlastLab.Editor;
using NUnit.Framework;
using UnityEditor;

namespace BlastLab.Tests
{
    /// <summary>
    /// TASK 016a: every FBX in Art/Models/Yard/Source is imported with <see cref="YardModelImportRules"/> (applied by
    /// <see cref="YardModelImportPostprocessor"/>). Ignored while the folder has no FBX yet.
    /// </summary>
    public class YardModelImportRulesTests
    {
        [Test]
        public void SourceModels_FollowImportRules()
        {
            var models = new List<string>();
            var folder = YardModelImportRules.SourceFolder.TrimEnd('/');
            var guids = AssetDatabase.IsValidFolder(folder) ? AssetDatabase.FindAssets("t:Model", new[] { folder }) : new string[0];
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (YardModelImportRules.IsSourceModel(path)) models.Add(path);
            }
            if (models.Count == 0) Assert.Ignore($"No FBX in {YardModelImportRules.SourceFolder} yet (TASK 016a, tech-artist: Tools/Blender).");

            var problems = new List<string>();
            foreach (var path in models)
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                Assert.IsNotNull(importer, $"{path}: no ModelImporter");
                YardModelImportRules.Check(importer, problems);
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [TestCase("Assets/_BlastLab/Art/Models/Yard/Source/prop_car_sedan.fbx", true)]
        [TestCase("Assets/_BlastLab/Art/Models/Yard/Source/sub/x.FBX", true)]
        [TestCase("Assets\\_BlastLab\\Art\\Models\\Yard\\Source\\prop_car_sedan.fbx", true)]
        [TestCase("Assets/_BlastLab/Art/Models/Yard/Source/prop_car_sedan.parts.json", false)]
        [TestCase("Assets/_BlastLab/Art/Models/Yard/prop_car_sedan/Body.asset", false)]
        [TestCase("Assets/_BlastLab/Art/Models/Other/car.fbx", false)]
        [TestCase(null, false)]
        public void IsSourceModel_OnlyFbxInSourceFolder(string path, bool expected)
        {
            Assert.AreEqual(expected, YardModelImportRules.IsSourceModel(path));
        }

        [Test]
        public void PostprocessorVersion_IsSet()
        {
            Assert.GreaterOrEqual(new YardModelImportPostprocessor().GetVersion(), 1u);
        }
    }
}
