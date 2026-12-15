using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// Sidecar <c>&lt;id&gt;.parts.json</c> written by Tools/Blender next to <c>&lt;id&gt;.fbx</c> (format 1), read with
    /// JsonUtility. Game logic (kinds, integrity, detach rules, shed grouping) stays in C#; the sidecar only names the
    /// parts, their order and the data Blender knows (wall, board index, frame, dent stages, triangle count, mesh hash).
    /// </summary>
    [Serializable]
    public class YardPartsManifest
    {
        public const int CurrentFormat = 1;

        public int format;
        public string id;
        public string blender;
        public string[] slots;
        public YardPartsManifestDims dims;
        public YardPartsManifestPart[] parts;

        /// <summary>
        /// Parses and validates a sidecar: format 1, an id, at least one part, every part named, names unique.
        /// A missing <c>dims</c> is allowed. Throws <see cref="InvalidOperationException"/> with <paramref name="source"/>
        /// in the message otherwise.
        /// </summary>
        public static YardPartsManifest Parse(string json, string source = "sidecar")
        {
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidOperationException($"{source}: empty sidecar.");
            YardPartsManifest manifest;
            try
            {
                manifest = JsonUtility.FromJson<YardPartsManifest>(json);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException($"{source}: invalid JSON ({exception.Message}).", exception);
            }
            if (manifest == null) throw new InvalidOperationException($"{source}: invalid JSON.");
            if (manifest.format != CurrentFormat)
                throw new InvalidOperationException($"{source}: format {manifest.format}, expected {CurrentFormat}.");
            if (string.IsNullOrEmpty(manifest.id)) throw new InvalidOperationException($"{source}: no id.");
            if (manifest.parts == null || manifest.parts.Length == 0) throw new InvalidOperationException($"{source}: no parts.");

            manifest.slots ??= Array.Empty<string>();
            manifest.dims ??= new YardPartsManifestDims();
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < manifest.parts.Length; i++)
            {
                var part = manifest.parts[i];
                if (part == null || string.IsNullOrEmpty(part.name))
                    throw new InvalidOperationException($"{source}: part #{i} has no name.");
                if (!names.Add(part.name))
                    throw new InvalidOperationException($"{source}: part name '{part.name}' is duplicated.");
            }
            return manifest;
        }
    }
}
