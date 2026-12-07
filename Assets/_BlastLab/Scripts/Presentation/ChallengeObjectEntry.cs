using System;
using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>One object of a challenge's start structure, as stored in a <see cref="ChallengeConfig"/>.</summary>
    [Serializable]
    public struct ChallengeObjectEntry
    {
        [Tooltip("Catalog id (SandboxObjectConfig.Id). Charges are not allowed: the player places them.")]
        public string objectId;
        [Tooltip("Minimum corner cell of the footprint (X, Y = height, Z).")]
        public Vector3Int cell;
        public GridRotation rotation;
        [Tooltip("Knocking enough targets down completes the level.")]
        public bool isTarget;

        public ChallengeObjectEntry(string objectId, Vector3Int cell, GridRotation rotation, bool isTarget)
        {
            this.objectId = objectId;
            this.cell = cell;
            this.rotation = rotation;
            this.isTarget = isTarget;
        }
    }
}
