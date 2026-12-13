using System;
using System.Collections.Generic;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Parts of a multi-part object (car, bicycle) that is damaged gradually: body dent stages and the parts that
    /// shatter or come off, each with its pre-made pool pieces. Built by an Editor tool (BlastLab ▸ Build Yard Props);
    /// meshes are stored inside this asset. All integrity numbers are abstract game values.
    /// Used by <see cref="PartAssembly"/> on the object's prefab; the matching <see cref="SandboxObjectConfig"/> points here.
    /// </summary>
    public sealed class AssemblyConfig : ScriptableObject
    {
        [Serializable]
        public sealed class Part
        {
            [Tooltip("For the Editor and logs only.")]
            public string name;
            public AssemblyPartKind kind;
            [Tooltip("Physics, density and lifetime of the part's pieces (MaterialKindSettings). Glass parts use Glass.")]
            public MaterialKind material;
            [Tooltip("Part integrity = object's durability-tier integrity × this.")]
            [Min(0.01f)] public float integrityScale = 0.5f;
            [Tooltip("Body stage (1..) that forces the part off; 0 = only by its own damage or when the body breaks.")]
            [Min(0)] public int detachAtBodyStage;
            [Tooltip("Centre of the part's damage box, relative to the prefab pivot (bottom centre), metres.")]
            public Vector3 localCenter;
            [Tooltip("Half size of the part's damage box, metres.")]
            public Vector3 localExtents = Vector3.one * 0.25f;
            [Tooltip("Pool pieces shown when the part goes (poses relative to the pivot): 1 for a detached part, 3–6 shards for glass.")]
            public FractureSet.Fragment[] pieces = Array.Empty<FractureSet.Fragment>();
        }

        [Tooltip("Body integrity = object's durability-tier integrity × this (bodies outlast their parts).")]
        [SerializeField, Min(0.01f)] private float bodyIntegrityScale = 3f;
        [Tooltip("Body integrity shares where dent stages 1, 2… begin. Strictly descending, each between 0 and 1.")]
        [SerializeField] private float[] stageFractions = { 0.75f, 0.4f };
        [Tooltip("Body mesh per stage (index 0 = stage 1). Same vertex count as the intact body mesh.")]
        [SerializeField] private Mesh[] bodyStageMeshes = Array.Empty<Mesh>();
        [Tooltip("Index i matches PartAssembly.partRenderers[i].")]
        [SerializeField] private Part[] parts = Array.Empty<Part>();

        public float BodyIntegrityScale => bodyIntegrityScale;
        public IReadOnlyList<float> StageFractions => stageFractions;
        public IReadOnlyList<Mesh> BodyStageMeshes => bodyStageMeshes;
        public IReadOnlyList<Part> Parts => parts;

        /// <summary>Pool pieces of all parts together (they count towards the object's debris budget).</summary>
        public int PieceCount
        {
            get
            {
                var count = 0;
                for (var i = 0; i < parts.Length; i++)
                    if (parts[i]?.pieces != null) count += parts[i].pieces.Length;
                return count;
            }
        }

        /// <summary>Body integrity for an object whose durability tier gives <paramref name="tierIntegrity"/>.</summary>
        public float BodyIntegrityFor(float tierIntegrity) => tierIntegrity * bodyIntegrityScale;

        /// <summary>
        /// Damage model for one placed object. <paramref name="body"/> is the object's integrity (shared with its
        /// <see cref="DestructibleBlock"/>); the body box is relative to the pivot.
        /// </summary>
        public AssemblyDamageModel CreateModel(BlockIntegrity body, float tierIntegrity, Vector3 bodyCenter, Vector3 bodyExtents)
        {
            var modelParts = new AssemblyPart[parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                modelParts[i] = new AssemblyPart(part.kind, part.localCenter, Abs(part.localExtents),
                    Mathf.Max(0.01f, tierIntegrity * part.integrityScale), Mathf.Max(0, part.detachAtBodyStage));
            }
            return new AssemblyDamageModel(body, bodyCenter, bodyExtents, modelParts, stageFractions ?? Array.Empty<float>());
        }

        /// <summary>Editor tools only: replaces the content.</summary>
        public void SetContent(float bodyScale, float[] stages, Mesh[] stageMeshes, Part[] newParts)
        {
            bodyIntegrityScale = Mathf.Max(0.01f, bodyScale);
            stageFractions = stages ?? Array.Empty<float>();
            bodyStageMeshes = stageMeshes ?? Array.Empty<Mesh>();
            parts = newParts ?? Array.Empty<Part>();
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}
