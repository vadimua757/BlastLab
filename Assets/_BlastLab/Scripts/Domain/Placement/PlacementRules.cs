using System;

namespace BlastLab.Domain
{
    /// <summary>
    /// Decides whether objects may be placed or moved: inside the grid bounds, without overlapping,
    /// and within the object and charge limits. Applies successful changes to the layout.
    /// </summary>
    public sealed class PlacementRules
    {
        private readonly ObjectCatalog catalog;
        private readonly GridBounds bounds;
        private readonly PlacementLimits limits;

        public PlacementRules(ObjectCatalog catalog, GridBounds bounds, PlacementLimits limits)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.bounds = bounds;
            this.limits = limits;
        }

        public ObjectCatalog Catalog => catalog;

        /// <summary>Checks a new object without changing the layout.</summary>
        public PlacementResult CanPlace(SandboxLayout layout, ObjectId id, GridVector position, GridRotation rotation)
        {
            if (!catalog.TryGet(id, out var spec)) return PlacementResult.UnknownObject;
            if (layout.Count >= limits.MaxObjects) return PlacementResult.TooManyObjects;
            if (spec.Category == ObjectCategory.Charge && CountCharges(layout) >= limits.MaxCharges)
                return PlacementResult.TooManyCharges;

            return CheckSpace(layout, spec.GetFootprint(rotation), position, ignoreInstanceId: 0);
        }

        /// <summary>Places a new object if allowed. On success <paramref name="placed"/> holds the stored value.</summary>
        public PlacementResult TryPlace(SandboxLayout layout, ObjectId id, GridVector position, GridRotation rotation, out PlacedObject placed)
        {
            placed = default;
            var result = CanPlace(layout, id, position, rotation);
            if (result != PlacementResult.Ok) return result;

            placed = new PlacedObject(layout.ReserveInstanceId(), id, position, rotation);
            layout.Add(placed);
            return PlacementResult.Ok;
        }

        /// <summary>Checks a move or rotation without changing the layout (it may overlap its own old spot).</summary>
        public PlacementResult CanMove(SandboxLayout layout, int instanceId, GridVector position, GridRotation rotation)
        {
            if (!layout.TryGet(instanceId, out var current)) return PlacementResult.UnknownInstance;
            if (!catalog.TryGet(current.ObjectId, out var spec)) return PlacementResult.UnknownObject;
            return CheckSpace(layout, spec.GetFootprint(rotation), position, instanceId);
        }

        /// <summary>Moves or rotates an existing object if the new spot is free (it may overlap its own old spot).</summary>
        public PlacementResult TryMove(SandboxLayout layout, int instanceId, GridVector position, GridRotation rotation)
        {
            var result = CanMove(layout, instanceId, position, rotation);
            if (result == PlacementResult.Ok && layout.TryGet(instanceId, out var current))
                layout.Replace(current.WithTransform(position, rotation));
            return result;
        }

        private PlacementResult CheckSpace(SandboxLayout layout, GridVector size, GridVector position, int ignoreInstanceId)
        {
            if (!bounds.Contains(position, size)) return PlacementResult.OutOfBounds;

            var objects = layout.Objects;
            for (var i = 0; i < objects.Count; i++)
            {
                var other = objects[i];
                if (other.InstanceId == ignoreInstanceId) continue;
                if (!catalog.TryGet(other.ObjectId, out var otherSpec)) continue;

                if (Overlaps(position, size, other.Position, otherSpec.GetFootprint(other.Rotation)))
                    return PlacementResult.Overlaps;
            }

            return PlacementResult.Ok;
        }

        private int CountCharges(SandboxLayout layout)
        {
            var count = 0;
            var objects = layout.Objects;
            for (var i = 0; i < objects.Count; i++)
                if (catalog.TryGet(objects[i].ObjectId, out var spec) && spec.Category == ObjectCategory.Charge)
                    count++;
            return count;
        }

        // Boxes that only touch faces do not overlap, so blocks can be stacked and placed side by side.
        private static bool Overlaps(GridVector aPos, GridVector aSize, GridVector bPos, GridVector bSize) =>
            aPos.X < bPos.X + bSize.X && bPos.X < aPos.X + aSize.X &&
            aPos.Y < bPos.Y + bSize.Y && bPos.Y < aPos.Y + aSize.Y &&
            aPos.Z < bPos.Z + bSize.Z && bPos.Z < aPos.Z + aSize.Z;
    }
}
