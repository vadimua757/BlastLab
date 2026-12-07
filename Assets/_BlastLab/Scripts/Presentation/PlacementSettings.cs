using BlastLab.Application;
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

        [Header("Drag & drop")]
        [Tooltip("Holding a placed object this long (without moving) picks it up.")]
        [SerializeField, Range(0.1f, 1f)] private float longPressSeconds = 0.25f;
        [Tooltip("How far a finger may move (share of screen height) and still count as a tap or a hold.")]
        [SerializeField, Range(0.005f, 0.1f)] private float dragStartSlop = 0.02f;
        [Tooltip("A catalog item is pulled out when the finger moves up at least this many times its sideways movement (1 = 45°).")]
        [SerializeField, Range(0.2f, 5f)] private float catalogUpwardRatio = 1f;
        [Tooltip("A catalog item is also pulled out in any direction after holding its button this long.")]
        [SerializeField, Range(0.1f, 2f)] private float catalogHoldSeconds = 0.3f;
        [Tooltip("Touch only: the preview is shown this far above the finger (share of screen height), so the finger does not hide it.")]
        [SerializeField, Range(0f, 0.3f)] private float ghostFingerOffset = 0.07f;
        [Tooltip("On an already selected object a drag starts as soon as the finger moves, without the long-press.")]
        [SerializeField] private bool instantDragWhenSelected = true;

        public float CellSize => cellSize;

        /// <summary>Thresholds of drag & drop building.</summary>
        public DragTuning Drag => new DragTuning(longPressSeconds, dragStartSlop, catalogUpwardRatio, catalogHoldSeconds,
            ghostFingerOffset, instantDragWhenSelected);

        public GridBounds Bounds => new GridBounds(-halfExtentCells, halfExtentCells, -halfExtentCells, halfExtentCells, maxHeightCells);

        public PlacementLimits Limits => new PlacementLimits(maxObjects, Mathf.Min(maxCharges, maxObjects));

        /// <summary>Creates the placement rules for a catalog.</summary>
        public PlacementRules CreateRules(ObjectCatalog catalog) => new PlacementRules(catalog, Bounds, Limits);
    }
}
