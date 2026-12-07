using System;
using System.Collections.Generic;

namespace BlastLab.Domain
{
    /// <summary>
    /// Checks a challenge against the object catalog and placement rules before it ships: every start object
    /// is known, fits the build area without overlapping, is not a charge and has a unique instance id; every
    /// allowed charge is a known charge item. Used by the editor validator and tests.
    /// </summary>
    public static class ChallengeValidator
    {
        /// <summary>Returns the problems found, empty when the challenge is valid.</summary>
        public static List<string> Validate(ChallengeSpec spec, PlacementRules rules)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            if (rules == null) throw new ArgumentNullException(nameof(rules));

            var errors = new List<string>();
            var catalog = rules.Catalog;
            var layout = new SandboxLayout();
            var ids = new HashSet<int>();

            foreach (var placed in spec.StartObjects)
            {
                var name = $"'{spec.Id}' object #{placed.InstanceId} ({placed.ObjectId})";
                if (placed.InstanceId < 1 || !ids.Add(placed.InstanceId))
                {
                    errors.Add($"{name}: instance id must be unique and 1 or greater.");
                    continue;
                }
                if (!catalog.TryGet(placed.ObjectId, out var objectSpec))
                {
                    errors.Add($"{name}: unknown object.");
                    continue;
                }
                if (objectSpec.Category == ObjectCategory.Charge)
                {
                    errors.Add($"{name}: start objects cannot be charges; the player places them.");
                    continue;
                }

                var result = rules.CanPlace(layout, placed.ObjectId, placed.Position, placed.Rotation);
                if (result != PlacementResult.Ok)
                {
                    errors.Add($"{name} at {placed.Position}: {result}.");
                    continue;
                }
                layout.Add(placed);
            }

            foreach (var charge in spec.AllowedCharges)
            {
                if (!catalog.TryGet(charge, out var chargeSpec)) errors.Add($"'{spec.Id}': allowed charge '{charge}' is not in the catalog.");
                else if (chargeSpec.Category != ObjectCategory.Charge) errors.Add($"'{spec.Id}': allowed item '{charge}' is not a charge.");
            }

            return errors;
        }

        /// <summary>
        /// Warnings that do not stop a level from shipping: a target with another start object standing directly on
        /// it (bottom of the other object = top of the target, footprints overlapping) has its marker hidden inside
        /// that object. Unknown objects are skipped (<see cref="Validate"/> reports them). Empty when nothing is wrong.
        /// </summary>
        public static List<string> Warnings(ChallengeSpec spec, ObjectCatalog catalog)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));

            var warnings = new List<string>();
            var objects = spec.StartObjects;
            for (var t = 0; t < objects.Count; t++)
            {
                var target = objects[t];
                if (!target.IsTarget || !catalog.TryGet(target.ObjectId, out var targetSpec)) continue;
                var size = targetSpec.GetFootprint(target.Rotation);
                var top = target.Position.Y + size.Y;

                for (var o = 0; o < objects.Count; o++)
                {
                    var other = objects[o];
                    if (o == t || other.Position.Y != top || !catalog.TryGet(other.ObjectId, out var otherSpec)) continue;
                    var otherSize = otherSpec.GetFootprint(other.Rotation);
                    if (!Overlaps(target.Position.X, size.X, other.Position.X, otherSize.X) ||
                        !Overlaps(target.Position.Z, size.Z, other.Position.Z, otherSize.Z)) continue;
                    warnings.Add($"'{spec.Id}' target #{target.InstanceId} ({target.ObjectId}) has #{other.InstanceId} " +
                                 $"({other.ObjectId}) on top: its marker is hidden.");
                    break;
                }
            }
            return warnings;
        }

        private static bool Overlaps(int start, int length, int otherStart, int otherLength) =>
            start < otherStart + otherLength && otherStart < start + length;
    }
}
