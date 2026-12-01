using BlastLab.Application;
using BlastLab.Domain;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    public class GridPlacementMathTests
    {
        private const float Cell = 0.5f;
        private static readonly GridVector Cube = new GridVector(2, 2, 2);

        [Test]
        public void Floor_CentresFootprintUnderPoint()
        {
            // Tap at (0.4, 0, -0.1) m = (0.8, -0.2) cells. A 2-cell cube centred there starts at (-0.2, -1.2),
            // which rounds to min corner (0, -1): the cube spans x 0..1 m and z -0.5..0.5 m, covering the tap.
            var cell = GridPlacementMath.CellForSurface(new Vector3(0.4f, 0f, -0.1f), Vector3.up, Cube, Cell);
            Assert.AreEqual(new GridVector(0, 0, -1), cell);
        }

        [Test]
        public void TopFace_PutsObjectOnTop()
        {
            // Top of a 1 m tall cube is at y = 1.0 -> cell 2.
            var cell = GridPlacementMath.CellForSurface(new Vector3(0.5f, 1.0f, 0.5f), Vector3.up, Cube, Cell);
            Assert.AreEqual(2, cell.Y);
        }

        [Test]
        public void SideFace_PutsObjectNextToFace_OnTappedObjectsBase()
        {
            // Right face of a cube spanning x 0..1 m, tapped half way up.
            var cell = GridPlacementMath.CellForSurface(new Vector3(1.0f, 0.6f, 0.5f), Vector3.right, Cube, Cell, sideBaseY: 0);
            Assert.AreEqual(new GridVector(2, 0, 0), cell);
        }

        [Test]
        public void SideFace_WithoutBase_UsesTappedHeight()
        {
            var cell = GridPlacementMath.CellForSurface(new Vector3(1.0f, 0.6f, 0.5f), Vector3.right, Cube, Cell);
            Assert.AreEqual(1, cell.Y);
        }

        [Test]
        public void PivotPosition_IsBottomCentreOfFootprint()
        {
            var pivot = GridPlacementMath.PivotPosition(new GridVector(2, 4, -2), new GridVector(6, 1, 1), Cell);
            Assert.AreEqual(2.5f, pivot.x, 1e-5f); // (2 + 3) * 0.5
            Assert.AreEqual(2.0f, pivot.y, 1e-5f); // 4 * 0.5
            Assert.AreEqual(-0.75f, pivot.z, 1e-5f); // (-2 + 0.5) * 0.5
        }

        [Test]
        public void PlaceThenPivot_RoundTrips()
        {
            // Placing on the floor where the pivot of an existing placement is lands in the same cell.
            var start = new GridVector(3, 0, -5);
            var pivot = GridPlacementMath.PivotPosition(start, Cube, Cell);
            Assert.AreEqual(start, GridPlacementMath.CellForSurface(pivot, Vector3.up, Cube, Cell));
        }

        [Test]
        public void YawDegrees_Steps90() => Assert.AreEqual(270f, GridPlacementMath.YawDegrees(GridRotation.Deg270));
    }
}
