using System;
using System.Collections.Generic;
using System.Linq;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    public class VoronoiFractureTests
    {
        private static readonly Vector3 Size = new Vector3(2f, 1f, 1f);

        [Test]
        public void SingleSeed_IsTheWholeBox()
        {
            var cells = VoronoiFracture.FractureBox(Vector3.zero, Size, new[] { Vector3.zero });
            Assert.AreEqual(1, cells.Count);
            Assert.AreEqual(2f, cells[0].Volume, 1e-3f);
            Assert.IsFalse(cells[0].Faces.Any(f => f.IsCut), "Nothing was cut.");
        }

        [Test]
        public void RegularGrid_GivesEqualPieces_ThatFillTheBox()
        {
            var seeds = VoronoiFracture.GridSeeds(Vector3.zero, Size, new Vector3Int(2, 2, 2), 0f, 1);
            var cells = VoronoiFracture.FractureBox(Vector3.zero, Size, seeds);

            Assert.AreEqual(8, cells.Count);
            Assert.AreEqual(2f, cells.Sum(c => c.Volume), 1e-3f, "Pieces add up to the whole box.");
            foreach (var cell in cells) Assert.AreEqual(0.25f, cell.Volume, 1e-3f);
        }

        [Test]
        public void JitteredSeeds_StillFillTheBox_WithCutFaces_InsideBounds()
        {
            var seeds = VoronoiFracture.GridSeeds(new Vector3(0f, 0.5f, 0f), Size, new Vector3Int(3, 2, 2), 0.8f, 42);
            var cells = VoronoiFracture.FractureBox(new Vector3(0f, 0.5f, 0f), Size, seeds);

            Assert.AreEqual(12, cells.Count);
            Assert.AreEqual(2f, cells.Sum(c => c.Volume), 2e-3f);
            foreach (var cell in cells)
            {
                Assert.IsTrue(cell.Faces.Any(f => f.IsCut), "Every piece has a broken (inner) face.");
                foreach (var point in cell.Faces.SelectMany(f => f.Points))
                {
                    Assert.LessOrEqual(Mathf.Abs(point.x), 1f + 1e-3f);
                    Assert.That(point.y, Is.InRange(-1e-3f, 1f + 1e-3f));
                    Assert.LessOrEqual(Mathf.Abs(point.z), 0.5f + 1e-3f);
                }
            }
        }

        [Test]
        public void SameSeed_SameResult()
        {
            var a = VoronoiFracture.FractureBox(Vector3.zero, Size, VoronoiFracture.GridSeeds(Vector3.zero, Size, new Vector3Int(3, 1, 2), 0.7f, 7));
            var b = VoronoiFracture.FractureBox(Vector3.zero, Size, VoronoiFracture.GridSeeds(Vector3.zero, Size, new Vector3Int(3, 1, 2), 0.7f, 7));
            CollectionAssert.AreEqual(a.Select(c => c.Volume).ToList(), b.Select(c => c.Volume).ToList());
        }

        [Test]
        public void StretchAlongX_GivesSplintersAlongX()
        {
            // A 3 m beam, distances along X counted 4x shorter: pieces are long and thin, like wood splinters.
            var beam = new Vector3(3f, 0.5f, 0.5f);
            var seeds = VoronoiFracture.GridSeeds(Vector3.zero, beam, new Vector3Int(2, 2, 2), 0.7f, 3);
            var cells = VoronoiFracture.FractureBox(Vector3.zero, beam, seeds, new Vector3(4f, 1f, 1f));
            Assert.AreEqual(0.75f, cells.Sum(c => c.Volume), 2e-3f, "Pieces still add up to the whole beam (3 x 0.5 x 0.5).");
            foreach (var cell in cells)
            {
                var points = cell.Faces.SelectMany(f => f.Points).ToList();
                var lengthX = points.Max(p => p.x) - points.Min(p => p.x);
                var lengthY = points.Max(p => p.y) - points.Min(p => p.y);
                Assert.Greater(lengthX, lengthY * 2f, "Piece is elongated along the grain.");
            }
        }

        [Test]
        public void Faces_AreOrientedOutward()
        {
            var cells = VoronoiFracture.FractureBox(Vector3.zero, Size, VoronoiFracture.GridSeeds(Vector3.zero, Size, new Vector3Int(2, 2, 1), 0.5f, 9));
            foreach (var cell in cells)
            foreach (var face in cell.Faces)
            {
                var winding = Vector3.Cross(face.Points[1] - face.Points[0], face.Points[2] - face.Points[0]);
                Assert.Greater(Vector3.Dot(winding, face.Normal), -1e-6f, "Counter-clockwise seen from outside.");
                Assert.Greater(Vector3.Dot(face.Points[0] - cell.Centroid, face.Normal), 0f, "Normal points away from the piece.");
            }
        }

        [Test]
        public void InvalidInput_Throws()
        {
            Assert.Throws<ArgumentException>(() => VoronoiFracture.FractureBox(Vector3.zero, Size, new List<Vector3>()));
            Assert.Throws<ArgumentException>(() => VoronoiFracture.GridSeeds(Vector3.zero, Size, new Vector3Int(0, 1, 1), 0f, 1));
        }
    }
}
