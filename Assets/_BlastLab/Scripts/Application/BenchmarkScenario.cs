using System;
using System.Collections.Generic;
using BlastLab.Domain;

namespace BlastLab.Application
{
    /// <summary>
    /// A fixed heavy layout for comparing devices: a dense 6 x 6 field of towers built from every block and prop in
    /// the catalog, with charges in five cells spread through the field (centre and the four quarters), so the blasts
    /// break many towers at once. The same catalog always gives the same layout, so numbers from different phones
    /// and builds can be compared. Objects that do not fit are skipped by <see cref="SandboxBuilder.ReplaceLayout"/>.
    /// </summary>
    public static class BenchmarkScenario
    {
        public const int Side = 6;
        public const int TowerHeight = 3;

        // Field cells (column, row) that hold a charge instead of a tower.
        private static readonly int[,] ChargeCells = { { 3, 3 }, { 1, 1 }, { 4, 1 }, { 1, 4 }, { 4, 4 } };

        public static int ChargeCount => ChargeCells.GetLength(0);

        public static List<PlacedObject> Build(ObjectCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));

            var pieces = new List<ObjectSpec>();
            var charges = new List<ObjectSpec>();
            var largest = 1;
            foreach (var spec in catalog.All)
            {
                (spec.Category == ObjectCategory.Charge ? charges : pieces).Add(spec);
                largest = Math.Max(largest, Math.Max(spec.Size.X, spec.Size.Z));
            }
            var pitch = largest + 1; // one free cell between neighbours
            var offset = (Side - 1) * pitch / 2;

            var result = new List<PlacedObject>();
            var id = 1;
            var pieceIndex = 0;
            for (var row = 0; row < Side; row++)
            for (var col = 0; col < Side; col++)
            {
                var x = col * pitch - offset;
                var z = row * pitch - offset;
                var chargeSlot = ChargeSlot(col, row);
                if (chargeSlot >= 0)
                {
                    if (charges.Count > 0)
                        result.Add(new PlacedObject(id++, charges[chargeSlot % charges.Count].Id, new GridVector(x, 0, z), GridRotation.Deg0));
                    continue;
                }
                if (pieces.Count == 0) continue;

                var spec = pieces[pieceIndex++ % pieces.Count];
                for (var level = 0; level < TowerHeight; level++)
                    result.Add(new PlacedObject(id++, spec.Id, new GridVector(x, level * spec.Size.Y, z), GridRotation.Deg0));
            }
            return result;
        }

        private static int ChargeSlot(int col, int row)
        {
            for (var i = 0; i < ChargeCells.GetLength(0); i++)
                if (ChargeCells[i, 0] == col && ChargeCells[i, 1] == row) return i;
            return -1;
        }
    }
}
