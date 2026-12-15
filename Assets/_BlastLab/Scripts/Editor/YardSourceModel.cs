using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// A Blender yard model (TASK 016): the imported FBX (<c>&lt;id&gt;.fbx</c>) and its sidecar
    /// (<c>&lt;id&gt;.parts.json</c>) in <see cref="YardModelImportRules.SourceFolder"/>, joined into parts by name.
    /// Everything is checked when it is loaded; any mismatch throws <see cref="InvalidOperationException"/> naming the
    /// file and the part, so Build Yard Props never falls back to something else silently:
    /// a missing FBX or sidecar, a name only in the FBX or only in the sidecar, a duplicated name, a material that is not
    /// one of the slots, a node transform that is not identity, a dent stage whose vertex count differs from its basis.
    /// </summary>
    public sealed class YardSourceModel
    {
        public const string SidecarSuffix = ".parts.json";

        private const float PositionTolerance = 1e-4f; // m
        private const float RotationTolerance = 0.01f; // degrees
        private const float ScaleTolerance = 1e-4f;

        private readonly List<YardSourcePart> parts;
        private readonly Dictionary<string, YardSourcePart> byName;

        private YardSourceModel(string source, YardPartsManifest manifest, List<YardSourcePart> parts)
        {
            Source = source;
            Manifest = manifest;
            this.parts = parts;
            byName = new Dictionary<string, YardSourcePart>(StringComparer.Ordinal);
            foreach (var part in parts) byName.Add(part.Name, part);
        }

        /// <summary>Where the model came from (FBX path), for messages.</summary>
        public string Source { get; }
        public YardPartsManifest Manifest { get; }
        public string Id => Manifest.id;
        /// <summary>All parts (dent stages included) in sidecar order.</summary>
        public IReadOnlyList<YardSourcePart> Parts => parts;

        /// <summary>Sidecar path for an FBX path: <c>.../prop_car_sedan.fbx</c> → <c>.../prop_car_sedan.parts.json</c>.</summary>
        public static string SidecarPathOf(string fbxPath) =>
            Path.ChangeExtension(fbxPath, null).Replace('\\', '/') + SidecarSuffix;

        /// <summary>Loads <paramref name="fbxPath"/> (asset path) and the sidecar next to it.</summary>
        public static YardSourceModel Load(string fbxPath, IReadOnlyList<string> slotNames) =>
            Load(fbxPath, SidecarPathOf(fbxPath), slotNames);

        public static YardSourceModel Load(string fbxPath, string sidecarPath, IReadOnlyList<string> slotNames)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (root == null) throw new InvalidOperationException($"{fbxPath}: FBX not found (export it with Tools/Blender/build_all.ps1).");

            var projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
            var sidecarFile = Path.Combine(projectRoot, sidecarPath);
            if (!File.Exists(sidecarFile)) throw new InvalidOperationException($"{sidecarPath}: sidecar not found (it is written together with {fbxPath}).");

            var manifest = YardPartsManifest.Parse(File.ReadAllText(sidecarFile), sidecarPath);
            return FromObjects(root, manifest, slotNames, fbxPath);
        }

        /// <summary>
        /// Joins an already loaded model hierarchy with a parsed sidecar. Parts are the nodes under
        /// <paramref name="root"/> with a MeshFilter. Sub-meshes map to <paramref name="slotNames"/> by material name.
        /// </summary>
        public static YardSourceModel FromObjects(GameObject root, YardPartsManifest manifest, IReadOnlyList<string> slotNames, string source)
        {
            if (root == null) throw new InvalidOperationException($"{source}: no model.");
            if (manifest == null) throw new InvalidOperationException($"{source}: no sidecar.");
            if (slotNames == null || slotNames.Count == 0) throw new InvalidOperationException($"{source}: no material slots given.");

            // Nodes of the FBX.
            var nodes = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
            {
                CheckIdentity(node, source);
                if (node == root.transform) continue;
                if (node.GetComponent<MeshFilter>() == null) continue;
                if (!nodes.TryAdd(node.name, node)) throw new InvalidOperationException($"{source}: node name '{node.name}' is duplicated in the FBX.");
            }

            // Names: sidecar ↔ FBX, both ways.
            var inSidecar = new HashSet<string>(StringComparer.Ordinal);
            foreach (var data in manifest.parts)
            {
                if (!inSidecar.Add(data.name)) throw new InvalidOperationException($"{source}: part name '{data.name}' is duplicated in the sidecar.");
                if (!nodes.ContainsKey(data.name)) throw new InvalidOperationException($"{source}: part '{data.name}' is in the sidecar but not in the FBX.");
            }
            foreach (var name in nodes.Keys)
                if (!inSidecar.Contains(name)) throw new InvalidOperationException($"{source}: node '{name}' is in the FBX but not in the sidecar.");

            var declaredSlots = new HashSet<string>(manifest.slots ?? Array.Empty<string>(), StringComparer.Ordinal);
            var list = new List<YardSourcePart>(manifest.parts.Length);
            for (var i = 0; i < manifest.parts.Length; i++)
            {
                var data = manifest.parts[i];
                var node = nodes[data.name];
                var mesh = node.GetComponent<MeshFilter>().sharedMesh;
                if (mesh == null) throw new InvalidOperationException($"{source}: part '{data.name}' has no mesh.");
                var map = SlotMap(node, mesh, slotNames, declaredSlots, source);
                list.Add(new YardSourcePart(i, data, mesh, map, Frame(data, source)));
            }

            var model = new YardSourceModel(source, manifest, list);
            model.CheckStages();
            return model;
        }

        /// <summary>The part named <paramref name="name"/>; throws when there is none.</summary>
        public YardSourcePart Get(string name)
        {
            if (name != null && byName.TryGetValue(name, out var part)) return part;
            throw new InvalidOperationException($"{Source}: no part '{name}'.");
        }

        public bool TryGet(string name, out YardSourcePart part)
        {
            part = null;
            return name != null && byName.TryGetValue(name, out part);
        }

        /// <summary>Dent stages of <paramref name="basis"/>, ordered by stage (1, 2, …); empty when it has none.</summary>
        public List<YardSourcePart> StagesOf(string basis)
        {
            var stages = new List<YardSourcePart>();
            foreach (var part in parts)
                if (part.IsStage && part.StageOf == basis) stages.Add(part);
            stages.Sort((a, b) => a.Stage.CompareTo(b.Stage));
            return stages;
        }

        private void CheckStages()
        {
            var seen = new HashSet<(string, int)>();
            foreach (var part in parts)
            {
                if (!part.IsStage)
                {
                    if (part.Stage != 0) throw new InvalidOperationException($"{Source}: part '{part.Name}' has stage {part.Stage} but no stageOf.");
                    continue;
                }
                if (!byName.TryGetValue(part.StageOf, out var basis))
                    throw new InvalidOperationException($"{Source}: stage '{part.Name}' refers to a missing basis '{part.StageOf}'.");
                if (basis.IsStage)
                    throw new InvalidOperationException($"{Source}: stage '{part.Name}' refers to '{basis.Name}', which is itself a stage.");
                if (part.Stage < 1)
                    throw new InvalidOperationException($"{Source}: stage '{part.Name}' has stage {part.Stage}, expected 1 or more.");
                if (!seen.Add((part.StageOf, part.Stage)))
                    throw new InvalidOperationException($"{Source}: '{part.StageOf}' has stage {part.Stage} twice.");
                if (part.Mesh.vertexCount != basis.Mesh.vertexCount)
                    throw new InvalidOperationException(
                        $"{Source}: stage '{part.Name}' has {part.Mesh.vertexCount} vertices, its basis '{basis.Name}' has {basis.Mesh.vertexCount}.");
            }
        }

        private static int[] SlotMap(Transform node, Mesh mesh, IReadOnlyList<string> slotNames, HashSet<string> declaredSlots, string source)
        {
            var renderer = node.GetComponent<MeshRenderer>();
            var materials = renderer != null ? renderer.sharedMaterials : Array.Empty<Material>();
            if (materials.Length != mesh.subMeshCount)
                throw new InvalidOperationException($"{source}: part '{node.name}' has {mesh.subMeshCount} sub-meshes but {materials.Length} materials.");

            var map = new int[mesh.subMeshCount];
            for (var s = 0; s < map.Length; s++)
            {
                var name = materials[s] != null ? materials[s].name : "<none>";
                var slot = IndexOf(slotNames, name);
                if (slot < 0 || (declaredSlots.Count > 0 && !declaredSlots.Contains(name)))
                    throw new InvalidOperationException(
                        $"{source}: part '{node.name}' sub-mesh {s} has unknown material '{name}' (slots: {string.Join(", ", slotNames)}).");
                map[s] = slot;
            }
            return map;
        }

        private static Quaternion Frame(YardPartsManifestPart data, string source)
        {
            var q = data.frame;
            var length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (length < 1e-4f || float.IsNaN(length))
                throw new InvalidOperationException($"{source}: part '{data.name}' has no frame (quaternion x, y, z, w).");
            return new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length);
        }

        private static void CheckIdentity(Transform node, string source)
        {
            var position = node.localPosition;
            var scale = node.localScale;
            var identity = position.sqrMagnitude <= PositionTolerance * PositionTolerance &&
                           Quaternion.Angle(node.localRotation, Quaternion.identity) <= RotationTolerance &&
                           (scale - Vector3.one).sqrMagnitude <= ScaleTolerance * ScaleTolerance;
            if (!identity)
                throw new InvalidOperationException(
                    $"{source}: node '{node.name}' transform is not identity (position {position:F4}, rotation {node.localEulerAngles:F2}, scale {scale:F4}); apply transforms in Blender.");
        }

        private static int IndexOf(IReadOnlyList<string> names, string name)
        {
            for (var i = 0; i < names.Count; i++)
                if (string.Equals(names[i], name, StringComparison.Ordinal)) return i;
            return -1;
        }
    }
}
