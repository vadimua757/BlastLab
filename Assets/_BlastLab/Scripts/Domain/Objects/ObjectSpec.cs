using System;

namespace BlastLab.Domain
{
    /// <summary>Game description of a catalog object: what it is and how many grid cells it occupies.</summary>
    public sealed class ObjectSpec
    {
        public ObjectSpec(ObjectId id, ObjectCategory category, DurabilityTier durability, GridVector size)
        {
            if (id.Value == null) throw new ArgumentException("Object id is empty.", nameof(id));
            if (size.X < 1 || size.Y < 1 || size.Z < 1)
                throw new ArgumentException($"Object '{id}' size must be at least 1 cell on every axis, got {size}.", nameof(size));
            if (durability < DurabilityTier.Fragile || durability > DurabilityTier.Reinforced)
                throw new ArgumentOutOfRangeException(nameof(durability));

            Id = id;
            Category = category;
            Durability = durability;
            Size = size;
        }

        public ObjectId Id { get; }
        public ObjectCategory Category { get; }
        public DurabilityTier Durability { get; }

        /// <summary>Size in cells when not rotated.</summary>
        public GridVector Size { get; }

        /// <summary>Occupied cells after rotation: 90° and 270° swap X and Z.</summary>
        public GridVector GetFootprint(GridRotation rotation) =>
            rotation == GridRotation.Deg90 || rotation == GridRotation.Deg270
                ? new GridVector(Size.Z, Size.Y, Size.X)
                : Size;
    }
}
