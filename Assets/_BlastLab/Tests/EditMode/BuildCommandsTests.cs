using System.IO;
using BlastLab.Editor;
using NUnit.Framework;

namespace BlastLab.Tests
{
    /// <summary>The stale Gradle APK cleanup only ever touches &lt;project&gt;/Library/Bee/Android/Prj.</summary>
    public class BuildCommandsTests
    {
        private string root;

        [SetUp]
        public void CreateRoot()
        {
            root = Path.Combine(Path.GetTempPath(), "BlastLabBuildCommandsTests_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
        }

        [TearDown]
        public void DeleteRoot()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void StaleGradleApkDirectories_NoPrjFolder_IsEmpty()
        {
            CollectionAssert.IsEmpty(BuildCommands.StaleGradleApkDirectories(root));
            CollectionAssert.IsEmpty(BuildCommands.StaleGradleApkDirectories(Path.Combine(root, "missing")));
        }

        [Test]
        public void StaleGradleApkDirectories_OnePerBackend_InsideLibraryBeeAndroidPrj()
        {
            var prj = Path.Combine(root, "Library", "Bee", "Android", "Prj");
            Directory.CreateDirectory(Path.Combine(prj, "IL2CPP"));
            Directory.CreateDirectory(Path.Combine(prj, "Mono2x"));

            var result = BuildCommands.StaleGradleApkDirectories(root);

            Assert.AreEqual(2, result.Count);
            var prjFull = Path.GetFullPath(prj) + Path.DirectorySeparatorChar;
            foreach (var path in result)
            {
                StringAssert.StartsWith(prjFull, Path.GetFullPath(path), "stays inside Library/Bee/Android/Prj");
                StringAssert.EndsWith(Path.Combine("Gradle", "launcher", "build", "outputs", "apk"), path);
            }
        }
    }
}
