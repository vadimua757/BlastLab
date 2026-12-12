using System;
using System.IO;
using UnityEditor.Android;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// Android 13 themed icon: Unity's Player Settings have no monochrome slot, so after the Gradle project is generated
    /// this copies AppIcon_Monochrome.png into the launcher's drawable-nodpi and adds a &lt;monochrome&gt; layer to the
    /// adaptive icon XML (mipmap-anydpi-v26/app_icon.xml and app_icon_round.xml when present).
    /// Idempotent; a missing file only logs a warning and never fails the build.
    /// </summary>
    public class AndroidMonochromeIconPostprocessor : IPostGenerateGradleAndroidProject
    {
        public const string DrawableName = "app_icon_monochrome";
        private const string SourceAsset = "Assets/_BlastLab/Art/AppIcon/AppIcon_Monochrome.png";

        public int callbackOrder => 100;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            try
            {
                Apply(path);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("BlastLab: monochrome icon was not added: " + exception.Message);
            }
        }

        private static void Apply(string unityLibraryPath)
        {
            var projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
            var source = Path.Combine(projectRoot, SourceAsset);
            if (!File.Exists(source))
            {
                Debug.LogWarning("BlastLab: monochrome icon source not found: " + SourceAsset);
                return;
            }

            // Unity writes the launcher icons into the launcher module (sibling of unityLibrary); older layouts used the library itself.
            var libraryPath = unityLibraryPath.TrimEnd('/', '\\'); // GetParent of ".../unityLibrary/" is unityLibrary itself
            var gradleRoot = Directory.GetParent(libraryPath)?.FullName ?? libraryPath;
            var modules = new[] { Path.Combine(gradleRoot, "launcher"), libraryPath };
            foreach (var module in modules)
            {
                var patched = 0;
                var res = Path.Combine(module, "src", "main", "res");
                var anyDpi = Path.Combine(res, "mipmap-anydpi-v26");
                if (!Directory.Exists(anyDpi)) continue;

                foreach (var name in new[] { "app_icon.xml", "app_icon_round.xml" })
                {
                    var file = Path.Combine(anyDpi, name);
                    if (!File.Exists(file)) continue;
                    var original = File.ReadAllText(file);
                    var updated = AddMonochrome(original, DrawableName);
                    if (updated == null)
                    {
                        Debug.LogWarning($"BlastLab: {file} has no </adaptive-icon>; monochrome layer skipped.");
                        continue;
                    }
                    if (updated != original) File.WriteAllText(file, updated);
                    patched++;
                }

                if (patched == 0) continue;
                var drawables = Path.Combine(res, "drawable-nodpi");
                Directory.CreateDirectory(drawables);
                File.Copy(source, Path.Combine(drawables, DrawableName + ".png"), true);
                Debug.Log($"BlastLab: monochrome icon added to {anyDpi} ({patched} xml).");
                return;
            }
            Debug.LogWarning("BlastLab: no mipmap-anydpi-v26 adaptive icon XML found in the Gradle project; monochrome layer skipped.");
        }

        /// <summary>
        /// Adds (or replaces) the monochrome layer of an adaptive-icon XML. Returns null when the XML has no closing
        /// adaptive-icon tag or a broken monochrome element; returns the input unchanged when the same layer is already
        /// there. Both &lt;monochrome .../&gt; and &lt;monochrome ...&gt;&lt;/monochrome&gt; are replaced; text inside
        /// XML comments is ignored. Keeps the file's line endings.
        /// </summary>
        public static string AddMonochrome(string xml, string drawableName)
        {
            if (string.IsNullOrEmpty(xml)) return null;
            var layer = $"<monochrome android:drawable=\"@drawable/{drawableName}\"/>";

            var start = IndexOutsideComments(xml, "<monochrome", last: false);
            if (start >= 0)
            {
                var tagEnd = xml.IndexOf('>', start);
                if (tagEnd < 0) return null;
                int elementEnd;
                if (xml[tagEnd - 1] == '/')
                {
                    elementEnd = tagEnd + 1;
                }
                else
                {
                    var close = xml.IndexOf("</monochrome>", tagEnd, StringComparison.Ordinal);
                    if (close < 0) return null;
                    elementEnd = close + "</monochrome>".Length;
                }
                return xml.Substring(0, start) + layer + xml.Substring(elementEnd);
            }

            var closing = IndexOutsideComments(xml, "</adaptive-icon>", last: true);
            if (closing < 0) return null;
            var lineStart = xml.LastIndexOf('\n', closing) + 1;
            var indent = closing - lineStart;
            var newline = xml.Contains("\r\n") ? "\r\n" : "\n";
            var indentText = xml.Substring(lineStart, indent).Trim().Length == 0 ? xml.Substring(lineStart, indent) : string.Empty;
            var prefix = indentText.Length == closing - lineStart ? string.Empty : newline;
            return xml.Substring(0, closing) + prefix + indentText + "    " + layer + newline + indentText + xml.Substring(closing);
        }

        /// <summary>First (or last) index of <paramref name="token"/> outside &lt;!-- --&gt; comments, or -1.</summary>
        private static int IndexOutsideComments(string xml, string token, bool last)
        {
            var found = -1;
            var position = 0;
            while (position < xml.Length)
            {
                var index = xml.IndexOf(token, position, StringComparison.Ordinal);
                if (index < 0) break;
                var commentStart = xml.LastIndexOf("<!--", index, StringComparison.Ordinal);
                var commentEnd = commentStart >= 0 ? xml.IndexOf("-->", commentStart, StringComparison.Ordinal) : -1;
                var inComment = commentStart >= 0 && (commentEnd < 0 || commentEnd > index);
                if (!inComment)
                {
                    if (!last) return index;
                    found = index;
                }
                position = index + token.Length;
            }
            return found;
        }
    }
}
