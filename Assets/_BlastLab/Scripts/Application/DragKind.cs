namespace BlastLab.Application
{
    /// <summary>What a <see cref="DragSession"/> carries: a new item from the catalog or an object already placed.</summary>
    public enum DragKind
    {
        None = 0,
        FromCatalog = 1,
        MoveInstance = 2,
    }
}
