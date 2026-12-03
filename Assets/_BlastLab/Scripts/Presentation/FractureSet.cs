using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Pre-made pieces an object breaks into (generated in the Editor by BlastLab ▸ Generate Fracture Sets).
    /// Poses are relative to the object's pivot (bottom centre). Meshes are stored inside this asset.
    /// </summary>
    public sealed class FractureSet : ScriptableObject
    {
        [Serializable]
        public struct Fragment
        {
            public Mesh mesh;
            [Tooltip("One per sub-mesh (for Voronoi pieces: outside, then the broken inside).")]
            public Material[] materials;
            public Vector3 localPosition;
            public Quaternion localRotation;
            public Vector3 localScale;
            public Vector3 colliderCenter;
            public Vector3 colliderSize;
            [Tooltip("World volume in cubic metres, for the piece's mass.")]
            public float volume;
        }

        [SerializeField] private Fragment[] fragments = Array.Empty<Fragment>();

        public IReadOnlyList<Fragment> Fragments => fragments;

        /// <summary>Editor tool only: replaces the pieces.</summary>
        public void SetFragments(Fragment[] newFragments) => fragments = newFragments ?? Array.Empty<Fragment>();
    }
}
