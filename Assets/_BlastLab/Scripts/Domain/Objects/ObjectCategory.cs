namespace BlastLab.Domain
{
    /// <summary>What kind of thing a catalog object is.</summary>
    public enum ObjectCategory
    {
        /// <summary>Building piece of a structure.</summary>
        Block = 0,

        /// <summary>Decorative or loose object (barrel, crate).</summary>
        Prop = 1,

        /// <summary>Fictional Blast Orb. Its abstract game effect is defined in TASK 007.</summary>
        Charge = 2,
    }
}
