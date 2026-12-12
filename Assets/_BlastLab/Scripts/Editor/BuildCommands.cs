using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// Android builds from the menu, the command line and CI (-executeMethod BlastLab.Editor.BuildCommands.…).
    /// Development: APK with the profiler and the performance overlay. Release: signed AAB for Google Play.
    /// Signing data comes ONLY from environment variables (BLASTLAB_KEYSTORE, BLASTLAB_KEYSTORE_PASS,
    /// BLASTLAB_KEY_ALIAS, BLASTLAB_KEY_PASS); nothing secret is stored in the project.
    /// Output: BLASTLAB_BUILD_OUT (file path) or Builds/Android/… next to the project (gitignored).
    /// Optional BLASTLAB_VERSION_CODE sets the Android version code (CI run number).
    /// </summary>
    public static class BuildCommands
    {
        private static readonly string[] Scenes =
        {
            "Assets/_BlastLab/Scenes/MainMenu.unity",
            "Assets/_BlastLab/Scenes/Sandbox.unity",
        };

        [MenuItem("BlastLab/Build/Android Development APK")]
        public static void AndroidDevelopment() =>
            Run(OutputPath("blastlab-dev.apk"), BuildOptions.Development | BuildOptions.ConnectWithProfiler, appBundle: false, sign: false);

        [MenuItem("BlastLab/Build/Android Release AAB")]
        public static void AndroidRelease() =>
            Run(OutputPath("blastlab.aab"), BuildOptions.None, appBundle: true, sign: true);

        private static void Run(string output, BuildOptions options, bool appBundle, bool sign)
        {
            var previousBundle = EditorUserBuildSettings.buildAppBundle;
            var previousCustomKeystore = PlayerSettings.Android.useCustomKeystore;
            var previousVersionCode = PlayerSettings.Android.bundleVersionCode;
            var success = false;
            try
            {
                if (sign && !ApplySigning(out var problem))
                {
                    Debug.LogError("BUILD_RESULT Failed: " + problem);
                    return;
                }

                var versionCode = Environment.GetEnvironmentVariable("BLASTLAB_VERSION_CODE");
                if (int.TryParse(versionCode, out var code) && code > 0) PlayerSettings.Android.bundleVersionCode = code;

                EditorUserBuildSettings.buildAppBundle = appBundle;
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                if (!appBundle) DeleteStaleGradleApks();
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = Scenes,
                    locationPathName = output,
                    target = BuildTarget.Android,
                    options = options,
                });
                success = report.summary.result == BuildResult.Succeeded;
                Debug.Log($"BUILD_RESULT {report.summary.result} {output} size={report.summary.totalSize / (1024 * 1024)} MB");
            }
            finally
            {
                // Never leave signing data or build switches behind in the project settings.
                EditorUserBuildSettings.buildAppBundle = previousBundle;
                PlayerSettings.Android.useCustomKeystore = previousCustomKeystore;
                PlayerSettings.Android.keystoreName = string.Empty;
                PlayerSettings.Android.keystorePass = string.Empty;
                PlayerSettings.Android.keyaliasName = string.Empty;
                PlayerSettings.Android.keyaliasPass = string.Empty;
                PlayerSettings.Android.bundleVersionCode = previousVersionCode;
                AssetDatabase.SaveAssets();
                if (UnityEngine.Application.isBatchMode) EditorApplication.Exit(success ? 0 : 1);
            }
        }

        /// <summary>
        /// Gradle repackages the previous APK in place: replaced entries leave dead bytes behind (a 12.9 MB hole after
        /// the TASK 013 asset changes), so the APK grows from build to build. Deleting the old output makes Gradle
        /// package it from scratch; the rest of the Gradle/IL2CPP cache is kept, so the build stays incremental.
        /// </summary>
        private static void DeleteStaleGradleApks()
        {
            var projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
            foreach (var apks in StaleGradleApkDirectories(projectRoot))
            {
                if (!Directory.Exists(apks)) continue;
                try
                {
                    Directory.Delete(apks, true);
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    // A locked file only costs APK size, never the build.
                    Debug.LogWarning($"BlastLab: could not delete the previous Gradle APK ({apks}): {exception.Message}");
                }
            }
        }

        /// <summary>
        /// Gradle APK output folders (one per scripting backend) under &lt;project&gt;/Library/Bee/Android/Prj;
        /// empty when nothing was built yet. Pure apart from listing that folder.
        /// </summary>
        public static List<string> StaleGradleApkDirectories(string projectRoot)
        {
            var result = new List<string>();
            var projects = Path.Combine(projectRoot, "Library", "Bee", "Android", "Prj");
            if (!Directory.Exists(projects)) return result;
            foreach (var backend in Directory.GetDirectories(projects))
                result.Add(Path.Combine(backend, "Gradle", "launcher", "build", "outputs", "apk"));
            return result;
        }

        private static bool ApplySigning(out string problem)
        {
            var keystore = Environment.GetEnvironmentVariable("BLASTLAB_KEYSTORE");
            var storePass = Environment.GetEnvironmentVariable("BLASTLAB_KEYSTORE_PASS");
            var alias = Environment.GetEnvironmentVariable("BLASTLAB_KEY_ALIAS");
            var keyPass = Environment.GetEnvironmentVariable("BLASTLAB_KEY_PASS");
            if (string.IsNullOrEmpty(keystore) || string.IsNullOrEmpty(storePass) || string.IsNullOrEmpty(alias) || string.IsNullOrEmpty(keyPass))
            {
                problem = "release signing needs BLASTLAB_KEYSTORE, BLASTLAB_KEYSTORE_PASS, BLASTLAB_KEY_ALIAS and BLASTLAB_KEY_PASS.";
                return false;
            }
            if (!File.Exists(keystore))
            {
                problem = "keystore not found: " + keystore;
                return false;
            }

            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = keystore;
            PlayerSettings.Android.keystorePass = storePass;
            PlayerSettings.Android.keyaliasName = alias;
            PlayerSettings.Android.keyaliasPass = keyPass;
            problem = null;
            return true;
        }

        private static string OutputPath(string fileName)
        {
            var fromEnvironment = Environment.GetEnvironmentVariable("BLASTLAB_BUILD_OUT");
            if (!string.IsNullOrEmpty(fromEnvironment)) return fromEnvironment;
            var projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
            return Path.Combine(projectRoot, "Builds", "Android", fileName);
        }
    }
}
