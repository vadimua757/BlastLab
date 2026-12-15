using System;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// One part of a Blender yard model in the sidecar (<c>parts[]</c>), in build order. <c>name</c> = Blender object =
    /// FBX node = Piece name. <c>frame</c> is the piece rotation in Unity space as <c>{"x","y","z","w"}</c>.
    /// Dent stages name their basis part in <c>stageOf</c> and have <c>stage</c> ≥ 1; other parts leave
    /// <c>stageOf</c> empty and <c>stage</c> 0. <c>board</c> is −1 for anything that is not a wall board.
    /// </summary>
    [Serializable]
    public class YardPartsManifestPart
    {
        public string name;
        public string group;
        public string wall;
        public int board = -1;
        public Quaternion frame;
        public string stageOf;
        public int stage;
        public int triangles;
        public string hash;

        public bool IsStage => !string.IsNullOrEmpty(stageOf);
    }
}
