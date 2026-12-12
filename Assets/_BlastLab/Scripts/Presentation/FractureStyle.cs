namespace BlastLab.Presentation
{
    /// <summary>How the Editor tool builds an object's fracture pieces (see FractureGenerator).</summary>
    public enum FractureStyle
    {
        /// <summary>Box-shaped parts split into Voronoi chunks (wood: long splinters along the grain; concrete: blocks).</summary>
        Voronoi = 0,

        /// <summary>The object's own parts fly apart (pallets into boards, sacks, safe body and door, a drum stays whole).</summary>
        Parts = 1,

        /// <summary>A plank box: comes apart into boards (wooden crate).</summary>
        Planks = 2,

        /// <summary>A wooden barrel: staves, hoops and lids.</summary>
        Staves = 3,

        /// <summary>A thin-walled box: six panels (cardboard).</summary>
        Panels = 4,

        /// <summary>
        /// Pieces are built together with the model by a dedicated Editor tool (BlastLab ▸ Build Yard Props);
        /// Generate Fracture Sets leaves such objects alone.
        /// </summary>
        Prebuilt = 5,
    }
}
