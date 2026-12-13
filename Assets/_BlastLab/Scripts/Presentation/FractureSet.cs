using System;
using System.Collections.Generic;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Pre-made pieces an object breaks into (generated in the Editor by BlastLab ▸ Generate Fracture Sets).
    /// Poses are relative to the object's pivot (bottom centre). Meshes are stored inside this asset.
    /// Optional variants (TASK 015) say which pieces to use when the object is hit from one side: for example the near
    /// wall of a shed as single boards and the far walls as whole panels. No variants = every fragment, as before.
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

        /// <summary>One way of breaking: the fragments used when the hit comes from <see cref="facing"/>.</summary>
        [Serializable]
        public struct Variant
        {
            public string name;
            [Tooltip("Object-space side this variant is for (only the horizontal part counts), e.g. (1, 0, 0) for a hit on +X.")]
            public Vector3 facing;
            [Tooltip("Indices into the fragments, each used once.")]
            public int[] fragments;
        }

        [SerializeField] private Fragment[] fragments = Array.Empty<Fragment>();
        [Tooltip("Empty = the object always breaks into all fragments.")]
        [SerializeField] private Variant[] variants = Array.Empty<Variant>();

        // Facings of the variants for the picker, built once (not per break).
        [NonSerialized] private Vector3[] facings;

        public IReadOnlyList<Fragment> Fragments => fragments;

        public IReadOnlyList<Variant> Variants => variants ?? Array.Empty<Variant>();

        /// <summary>True when the object has side variants.</summary>
        public bool HasVariants => variants != null && variants.Length > 0;

        /// <summary>Variants to choose from: at least 1 (without variants the only one is "all fragments").</summary>
        public int VariantCount => HasVariants ? variants.Length : 1;

        /// <summary>Editor tool only: replaces the pieces.</summary>
        public void SetFragments(Fragment[] newFragments) => fragments = newFragments ?? Array.Empty<Fragment>();

        /// <summary>Editor tool only: replaces the side variants (null or empty = all fragments).</summary>
        public void SetVariants(Variant[] newVariants)
        {
            variants = newVariants ?? Array.Empty<Variant>();
            facings = null;
        }

        /// <summary>
        /// The variant for a hit in the direction <paramref name="localDirection"/> from the object's centre (object space).
        /// 0 without variants or without a horizontal direction. Does not allocate after the first call.
        /// </summary>
        public int PickVariant(Vector3 localDirection)
        {
            if (!HasVariants) return 0;
            if (facings == null || facings.Length != variants.Length)
            {
                facings = new Vector3[variants.Length];
                for (var i = 0; i < variants.Length; i++) facings[i] = variants[i].facing;
            }
            return FractureVariantPicker.Pick(localDirection, facings);
        }

        /// <summary>Pieces of variant <paramref name="variant"/> (all fragments without variants; 0 for an invalid index).</summary>
        public int CountOf(int variant)
        {
            if (!HasVariants) return fragments.Length;
            if (variant < 0 || variant >= variants.Length) return 0;
            return variants[variant].fragments != null ? variants[variant].fragments.Length : 0;
        }

        /// <summary>Most pieces one break can spawn (the largest variant, or all fragments).</summary>
        public int MaxPiecesPerBreak
        {
            get
            {
                if (!HasVariants) return fragments.Length;
                var max = 0;
                for (var i = 0; i < variants.Length; i++) max = Mathf.Max(max, CountOf(i));
                return max;
            }
        }

        /// <summary>Fragment index of piece <paramref name="piece"/> of variant <paramref name="variant"/>.</summary>
        public int FragmentIndex(int variant, int piece) => HasVariants ? variants[variant].fragments[piece] : piece;

        private void OnValidate() => facings = null;
    }
}
