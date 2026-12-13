using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>TASK 015: physical chips fit the per-object piece limit, the pool reserve and the per-frame cap.</summary>
    public class ChipBudgetTests
    {
        [Test]
        public void PlentyOfRoom_GivesWhatWasRequested()
        {
            Assert.AreEqual(4, ChipBudget.Allowed(4, 24, 18, 0, 200, 24, 8));
            Assert.AreEqual(0, ChipBudget.Allowed(0, 24, 18, 0, 200, 24, 8));
            Assert.AreEqual(0, ChipBudget.Allowed(-3, 24, 18, 0, 200, 24, 8));
        }

        [Test]
        public void PieceLimit_KeepsRoomForTheBreak()
        {
            Assert.AreEqual(2, ChipBudget.Allowed(4, 24, 22, 0, 200, 24, 8), "22 break pieces leave 2");
            Assert.AreEqual(1, ChipBudget.Allowed(4, 24, 22, 1, 200, 24, 8), "one chip already made");
            Assert.AreEqual(0, ChipBudget.Allowed(4, 24, 22, 2, 200, 24, 8), "object is at its limit");
            Assert.AreEqual(0, ChipBudget.Allowed(4, 24, 30, 0, 200, 24, 8), "over the limit already");
        }

        [Test]
        public void PoolReserve_IsNeverUsed()
        {
            Assert.AreEqual(0, ChipBudget.Allowed(4, 24, 10, 0, 24, 24, 8), "pool at the reserve");
            Assert.AreEqual(0, ChipBudget.Allowed(4, 24, 10, 0, 0, 24, 8), "pool full");
            Assert.AreEqual(3, ChipBudget.Allowed(4, 24, 10, 0, 27, 24, 8));
        }

        [Test]
        public void FrameCap_Limits()
        {
            Assert.AreEqual(2, ChipBudget.Allowed(4, 24, 10, 0, 200, 24, 2));
            Assert.AreEqual(0, ChipBudget.Allowed(4, 24, 10, 0, 200, 24, 0));
            Assert.AreEqual(0, ChipBudget.Allowed(4, 24, 10, 0, 200, 24, -5));
        }

        [Test]
        public void Result_IsAlwaysBetweenZeroAndRequested()
        {
            var random = new System.Random(15);
            for (var n = 0; n < 2000; n++)
            {
                var requested = random.Next(-2, 8);
                var allowed = ChipBudget.Allowed(requested, random.Next(0, 40), random.Next(0, 40), random.Next(0, 10),
                    random.Next(0, 300), random.Next(0, 40), random.Next(-2, 10));
                Assert.GreaterOrEqual(allowed, 0);
                Assert.LessOrEqual(allowed, Mathf.Max(0, requested));
            }
        }
    }
}
