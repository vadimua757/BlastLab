using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// One part of a <see cref="YardSourceModel"/>: the imported mesh plus its sidecar data. <see cref="SubmeshToSlot"/>
    /// maps each sub-mesh of <see cref="Mesh"/> to the caller's slot index (by material name), ready for
    /// <see cref="LowPolyMesh.AppendMesh"/>.
    /// </summary>
    public sealed class YardSourcePart
    {
        public YardSourcePart(int index, YardPartsManifestPart data, Mesh mesh, int[] submeshToSlot, Quaternion frame)
        {
            Index = index;
            Data = data;
            Mesh = mesh;
            SubmeshToSlot = submeshToSlot;
            Frame = frame;
        }

        /// <summary>Position in the sidecar (build order).</summary>
        public int Index { get; }
        public YardPartsManifestPart Data { get; }
        public Mesh Mesh { get; }
        public int[] SubmeshToSlot { get; }
        /// <summary>Normalised <c>frame</c> from the sidecar.</summary>
        public Quaternion Frame { get; }

        public string Name => Data.name;
        public string Group => Data.group;
        public string Wall => Data.wall;
        public int Board => Data.board;
        public string StageOf => Data.stageOf;
        public int Stage => Data.stage;
        public bool IsStage => Data.IsStage;
    }
}
