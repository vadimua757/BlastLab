using BlastLab.Domain;

namespace BlastLab.Presentation
{
    /// <summary>Which catalog items each tab shows. Pure functions; the catalog order is kept by the caller.</summary>
    public static class CatalogFilter
    {
        /// <summary>The tab an item belongs to: its explicit group, or (Auto) the one of its category.</summary>
        public static CatalogTab TabOf(CatalogGroup group, ObjectCategory category)
        {
            switch (group)
            {
                case CatalogGroup.Blocks: return CatalogTab.Blocks;
                case CatalogGroup.Yard: return CatalogTab.Yard;
                case CatalogGroup.Charges: return CatalogTab.Charges;
            }

            switch (category)
            {
                case ObjectCategory.Prop: return CatalogTab.Yard;
                case ObjectCategory.Charge: return CatalogTab.Charges;
                default: return CatalogTab.Blocks;
            }
        }

        /// <summary>True if an item of this group and category is listed under <paramref name="tab"/> (All lists everything).</summary>
        public static bool IsVisible(CatalogGroup group, ObjectCategory category, CatalogTab tab) =>
            tab == CatalogTab.All || TabOf(group, category) == tab;
    }
}
