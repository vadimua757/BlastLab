using System;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// How each material kind feels when it breaks: physics of the pieces, game density for their mass,
    /// dust colour and break sounds. Densities are game numbers tuned for feel, not real material data.
    /// Create via Assets ▸ Create ▸ BlastLab ▸ Material Kind Settings.
    /// </summary>
    [CreateAssetMenu(fileName = "MaterialKindSettings", menuName = "BlastLab/Material Kind Settings")]
    public sealed class MaterialKindSettings : ScriptableObject
    {
        [Serializable]
        public struct Kind
        {
            public MaterialKind kind;
            public PhysicsMaterial physics;
            [Tooltip("Game mass per cubic metre of a piece.")]
            [Min(0.01f)] public float density;
            public Color dustColor;
            public Color chipColor;
            [Tooltip("0 = no dust cloud, 1 = full cloud.")]
            [Range(0f, 1f)] public float dust;
            public AudioClip[] breakClips;
            [Range(0f, 1f)] public float volume;
            [Tooltip("Seconds a piece of this material lies before it shrinks away. 0 = DestructionSettings debris lifetime.")]
            [Min(0f)] public float debrisLifetime;
            [Tooltip("Splinter particles when this kind breaks or takes a strong hit (TASK 015). No meshes = none.")]
            public SplinterLook splinters;
            [Tooltip("Small physical chips knocked off by strong hits (TASK 015). Empty = none. Chips use the object's own material.")]
            public FractureSet chipSet;

            /// <summary>True when strong hits knock physical chips off this kind.</summary>
            public bool HasChips => chipSet != null && chipSet.Fragments.Count > 0;

            /// <summary>This material's debris lifetime, or <paramref name="defaultLifetime"/> when it has none (0).</summary>
            public float LifetimeOr(float defaultLifetime) => debrisLifetime > 0f ? debrisLifetime : defaultLifetime;
        }

        [SerializeField] private Kind[] kinds = Array.Empty<Kind>();

        /// <summary>Settings for a kind; falls back to the first entry if a kind is missing.</summary>
        public Kind Get(MaterialKind kind)
        {
            for (var i = 0; i < kinds.Length; i++)
                if (kinds[i].kind == kind) return kinds[i];
            return kinds.Length > 0 ? kinds[0] : default;
        }

        public bool Has(MaterialKind kind)
        {
            for (var i = 0; i < kinds.Length; i++)
                if (kinds[i].kind == kind) return true;
            return false;
        }
    }
}
