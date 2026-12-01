using BlastLab.Domain;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>Placement grid and limits for the sandbox. Create via Assets ▸ Create ▸ BlastLab ▸ Placement Settings.</summary>
    [CreateAssetMenu(fileName = "PlacementSettings", menuName = "BlastLab/Placement Settings")]
    public sealed class PlacementSettings : ScriptableObject
    {
        [Tooltip("Edge length of one grid cell in world units.")]
        [SerializeField, Min(0.1f)] private float cellSize = 0.5f;

        [Tooltip("Buildable area in cells around the world origin: X and Z from -halfExtent to +halfExtent.")]
        [SerializeField, Min(1)] private int halfExtentCells = 40;
        [Tooltip("Maximum building height in cells.")]
        [SerializeField, Min(1)] private int maxHeightCells = 40;

        [Tooltip("Upper limit for all placed objects. Lower it if devices struggle (decide after profiling).")]
        [SerializeField, Min(1)] private int maxObjects = 300;
        [SerializeField, Min(0)] private int maxCharges = 20;

        public float CellSize => cellSize;

        public GridBounds Bounds => new GridBounds(-halfExtentCells, halfExtentCells, -halfExtentCells, halfExtentCells, maxHeightCells);

        public PlacementLimits Limits => new PlacementLimits(maxObjects, Mathf.Min(maxCharges, maxObjects));

        /// <summary>Creates the placement rules for a catalog.</summary>
        public PlacementRules CreateRules(ObjectCatalog catalog) => new PlacementRules(catalog, Bounds, Limits);
    }
}
