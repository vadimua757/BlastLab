using System;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Splinter particles of one material kind (TASK 015): small pooled mesh particles without physics, shown when an
    /// object breaks or takes a strong hit. Counts and sizes are game numbers for the look. No meshes = no splinters.
    /// </summary>
    [Serializable]
    public struct SplinterLook
    {
        [Tooltip("1–2 small shared meshes (about 20 triangles or fewer). Empty = this kind shows no splinters.")]
        public Mesh[] meshes;
        [Tooltip("One shared particle material (URP Particles, no new shaders).")]
        public Material material;

        [Header("Break burst")]
        [Tooltip("Splinters of every break, whatever the size.")]
        [Min(0)] public int breakBase;
        [Tooltip("Extra splinters per cubic game unit of the broken object.")]
        [Min(0f)] public float breakPerCubicMetre;
        [Tooltip("Most splinters of one break.")]
        [Min(0)] public int breakMax;

        [Header("Hit burst")]
        [Tooltip("Splinters of the weakest hit that chips the object.")]
        [Min(0)] public int hitMin;
        [Tooltip("Splinters of a hit four times the chip damage or more.")]
        [Min(0)] public int hitMax;

        [Header("Particles")]
        [Tooltip("Start size range in metres (x = smallest, y = largest).")]
        public Vector2 size;
        [Tooltip("Seconds a splinter lives (2.5 s or less).")]
        [Range(0.1f, 2.5f)] public float lifetime;
        [Tooltip("Start speed in m/s.")]
        [Min(0f)] public float speed;
        [Tooltip("Most splinters of this kind alive at once.")]
        [Min(0)] public int maxLive;

        /// <summary>True when this kind shows splinters (at least one mesh and a material).</summary>
        public bool IsEnabled
        {
            get
            {
                if (material == null || meshes == null) return false;
                for (var i = 0; i < meshes.Length; i++)
                    if (meshes[i] != null) return true;
                return false;
            }
        }
    }
}
