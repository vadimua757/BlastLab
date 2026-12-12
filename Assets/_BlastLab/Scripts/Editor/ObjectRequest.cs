using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>Everything needed to add a new catalog object (filled in by the New Object window or by code).</summary>
    public sealed class ObjectRequest
    {
        /// <summary>Model (FBX) or prefab to use as the look of the object.</summary>
        public GameObject Model;

        /// <summary>Stable id: lowercase letters, digits and '_' (for example "block_oil_tank").</summary>
        public string Id;

        public string DisplayName;
        public ObjectCategory Category = ObjectCategory.Block;
        public DurabilityTier Durability = DurabilityTier.Medium;

        /// <summary>Footprint in 0.5 m grid cells (X, Y = height, Z).</summary>
        public Vector3Int SizeInCells = new Vector3Int(2, 2, 2);

        public MaterialKind MaterialKind = MaterialKind.Wood;
        public FractureStyle FractureStyle = FractureStyle.Parts;

        /// <summary>Catalog tab; Auto = by category.</summary>
        public CatalogGroup Group = CatalogGroup.Auto;

        /// <summary>Charges only: abstract power level 1–5.</summary>
        public int ChargePowerLevel = 3;

        /// <summary>Optional: replaces every material of the model (use when the model's own materials are not URP).</summary>
        public Material MaterialOverride;

        /// <summary>True: keep the model's proportions (fits inside the footprint). False: stretch it to fill the footprint.</summary>
        public bool KeepProportions = true;
    }
}
