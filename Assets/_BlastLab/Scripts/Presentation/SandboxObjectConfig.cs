using BlastLab.Domain;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>
    /// One catalog entry: game data (id, category, durability, size in cells) plus what the player sees (name, icon, prefab).
    /// Prefab convention: pivot at the bottom centre of the footprint, size = SizeInCells × cell size.
    /// </summary>
    [CreateAssetMenu(fileName = "Object", menuName = "BlastLab/Sandbox Object")]
    public sealed class SandboxObjectConfig : ScriptableObject
    {
        [Tooltip("Stable id saved in layouts. Lowercase letters, digits and '_'. Do not rename after release.")]
        [SerializeField] private string id = "block_new";
        [SerializeField] private string displayName = "New Block";
        [SerializeField] private ObjectCategory category = ObjectCategory.Block;
        [SerializeField] private DurabilityTier durability = DurabilityTier.Medium;
        [Tooltip("Footprint in grid cells (X, Y = height, Z) when not rotated.")]
        [SerializeField] private Vector3Int sizeInCells = new Vector3Int(2, 2, 2);
        [SerializeField] private GameObject prefab;
        [Tooltip("Catalog button icon. Optional until the catalog panel (TASK 005).")]
        [SerializeField] private Sprite icon;
        [Tooltip("Charges only: abstract power level 1–5, see BlastSettings.")]
        [SerializeField, Range(1, 5)] private int chargePowerLevel = 3;
        [Tooltip("Catalog tab of this object. Auto = by category (Block: Blocks, Prop: Yard, Charge: Charges).")]
        [SerializeField] private CatalogGroup group = CatalogGroup.Auto;

        [Header("Breaking")]
        [Tooltip("Physics, dust and sound of the pieces (MaterialKindSettings).")]
        [SerializeField] private MaterialKind materialKind = MaterialKind.Wood;
        [Tooltip("How BlastLab ▸ Generate Fracture Sets builds the pieces.")]
        [SerializeField] private FractureStyle fractureStyle = FractureStyle.Voronoi;
        [Tooltip("Generated pieces. Empty = simple chunks per grid cell.")]
        [SerializeField] private FractureSet fracture;
        [Tooltip("Multi-part objects only (car, bicycle): parts and dent stages. The prefab root needs a PartAssembly.")]
        [SerializeField] private AssemblyConfig assembly;

        public string Id => id;
        public string DisplayName => displayName;
        public ObjectCategory Category => category;
        public DurabilityTier Durability => durability;
        public Vector3Int SizeInCells => sizeInCells;
        public GameObject Prefab => prefab;
        public Sprite Icon => icon;
        public int ChargePowerLevel => chargePowerLevel;
        public CatalogGroup Group => group;
        public MaterialKind MaterialKind => materialKind;
        public FractureStyle FractureStyle => fractureStyle;
        public FractureSet Fracture => fracture;
        public AssemblyConfig Assembly => assembly;

        /// <summary>Game description for the Domain layer. Throws if the data is invalid.</summary>
        public ObjectSpec ToSpec() =>
            new ObjectSpec(new ObjectId(id), category, durability, new GridVector(sizeInCells.x, sizeInCells.y, sizeInCells.z));

        private void OnValidate()
        {
            if (!ObjectId.IsValid(id))
                Debug.LogWarning($"{name}: id '{id}' is invalid. Use lowercase letters, digits and '_'.", this);
            sizeInCells = Vector3Int.Max(sizeInCells, Vector3Int.one);
        }
    }
}
