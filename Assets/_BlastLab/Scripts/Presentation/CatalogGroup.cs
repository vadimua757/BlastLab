namespace BlastLab.Presentation
{
    /// <summary>
    /// Catalog tab an object is listed under (<see cref="CatalogFilter"/>). Auto picks it from the object's category,
    /// so existing objects need no change. Only affects the catalog UI; not saved in layouts.
    /// </summary>
    public enum CatalogGroup
    {
        /// <summary>By category: blocks under Blocks, props under Yard, charges under Charges.</summary>
        Auto = 0,
        Blocks = 1,
        Yard = 2,
        Charges = 3,
    }
}
