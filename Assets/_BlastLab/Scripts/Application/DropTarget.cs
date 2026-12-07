namespace BlastLab.Application
{
    /// <summary>Where the finger was released: over the scene, over a UI panel, or over the trash zone.</summary>
    public enum DropTarget
    {
        World = 0,
        Panel = 1,
        Trash = 2,
    }
}
