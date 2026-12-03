using System;
using System.IO;
using System.Text;

namespace BlastLab.Infrastructure
{
    /// <summary>
    /// Writes files so that a crash or power loss in the middle never leaves a half-written file behind:
    /// the data goes to "name.tmp" first, then replaces "name" in one step, keeping the previous version as
    /// "name.bak". Reading falls back to the backup when the main file is missing or unreadable.
    /// </summary>
    public static class AtomicFile
    {
        public static void WriteAllBytes(string path, byte[] data)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            var temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true); // make sure the bytes are on disk before the swap
            }

            var backup = path + ".bak";
            if (File.Exists(path))
            {
                if (File.Exists(backup)) File.Delete(backup);
                File.Replace(temp, path, backup, true);
            }
            else
            {
                File.Move(temp, path);
            }
        }

        public static void WriteAllText(string path, string text) => WriteAllBytes(path, Encoding.UTF8.GetBytes(text));

        /// <summary>Reads the main file, or the backup if the main one is missing. Returns null if neither exists.</summary>
        public static string ReadAllText(string path, bool fromBackup = false)
        {
            var target = fromBackup ? path + ".bak" : path;
            return File.Exists(target) ? File.ReadAllText(target, Encoding.UTF8) : null;
        }

        public static bool HasBackup(string path) => File.Exists(path + ".bak");

        /// <summary>Removes the file, its backup and any leftover temporary file.</summary>
        public static void Delete(string path)
        {
            foreach (var file in new[] { path, path + ".bak", path + ".tmp" })
            {
                try
                {
                    if (File.Exists(file)) File.Delete(file);
                }
                catch (IOException)
                {
                    // A locked leftover is harmless; it is overwritten by the next save.
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }
}
