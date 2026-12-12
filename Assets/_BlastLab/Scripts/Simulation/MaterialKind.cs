namespace BlastLab.Simulation
{
    /// <summary>
    /// What an object looks and behaves like when it breaks: which pieces, how heavy they feel, what dust and
    /// sound appear. Visual/feel category only; game toughness is still the abstract durability tier.
    /// </summary>
    public enum MaterialKind
    {
        Wood = 0,
        Concrete = 1,
        Metal = 2,
        Cardboard = 3,

        /// <summary>Sacks of powder (cement bags): burst into a cloud.</summary>
        Powder = 4,

        /// <summary>Glass panes: small, light shards that disappear sooner than other debris.</summary>
        Glass = 5,
    }
}
