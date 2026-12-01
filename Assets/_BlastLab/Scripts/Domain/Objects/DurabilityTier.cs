namespace BlastLab.Domain
{
    /// <summary>
    /// Abstract game toughness of an object, 1 (fragile) to 5 (very tough).
    /// Not a real material property; TASK 006 maps it to a game "integrity" value.
    /// </summary>
    public enum DurabilityTier
    {
        Fragile = 1,
        Light = 2,
        Medium = 3,
        Sturdy = 4,
        Reinforced = 5,
    }
}
