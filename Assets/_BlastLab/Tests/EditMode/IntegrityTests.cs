using System;
using BlastLab.Domain;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    public class IntegrityTests
    {
        [Test]
        public void Damage_Reduces_ThenBreaksOnce()
        {
            var integrity = new BlockIntegrity(50f);
            Assert.IsFalse(integrity.ApplyDamage(20f));
            Assert.AreEqual(30f, integrity.Current);
            Assert.AreEqual(0.6f, integrity.Fraction, 1e-5f);

            Assert.IsTrue(integrity.ApplyDamage(100f), "The call that reaches zero reports the break.");
            Assert.AreEqual(0f, integrity.Current);
            Assert.IsFalse(integrity.ApplyDamage(10f), "Already broken: no second break.");
        }

        [Test]
        public void Damage_IgnoresZeroNegativeAndNaN()
        {
            var integrity = new BlockIntegrity(10f);
            integrity.ApplyDamage(0f);
            integrity.ApplyDamage(-5f);
            integrity.ApplyDamage(float.NaN);
            Assert.AreEqual(10f, integrity.Current);
        }

        [Test]
        public void Reset_RestoresFullIntegrity()
        {
            var integrity = new BlockIntegrity(10f);
            integrity.ApplyDamage(10f);
            integrity.Reset();
            Assert.IsFalse(integrity.IsBroken);
            Assert.AreEqual(10f, integrity.Current);
        }

        [Test]
        public void Table_MapsTiers_AndRejectsBadValues()
        {
            var table = new IntegrityTable(new[] { 10f, 20f, 30f, 40f, 50f });
            Assert.AreEqual(10f, table.MaxFor(DurabilityTier.Fragile));
            Assert.AreEqual(50f, table.MaxFor(DurabilityTier.Reinforced));
            Assert.AreEqual(30f, table.Create(DurabilityTier.Medium).Max);

            Assert.Throws<ArgumentException>(() => new IntegrityTable(new[] { 10f, 20f }));
            Assert.Throws<ArgumentException>(() => new IntegrityTable(new[] { 10f, 0f, 30f, 40f, 50f }));
            Assert.Throws<ArgumentException>(() => new IntegrityTable(new[] { 10f, 30f, 20f, 40f, 50f }), "Tougher tier weaker than previous.");
        }

        [Test]
        public void DebrisLayout_OneChunkPerCell_CentredOnPivot()
        {
            var buffer = new Vector3[64];
            var count = DebrisLayout.FillCellCenters(new GridVector(2, 2, 2), 0.5f, buffer);
            Assert.AreEqual(8, count);

            var sum = Vector3.zero;
            for (var i = 0; i < count; i++) sum += buffer[i];
            var average = sum / count;
            Assert.AreEqual(0f, average.x, 1e-5f);
            Assert.AreEqual(0.5f, average.y, 1e-5f); // half of 1 m height
            Assert.AreEqual(0f, average.z, 1e-5f);
            Assert.AreEqual(new Vector3(-0.25f, 0.25f, -0.25f), buffer[0]);
        }

        [Test]
        public void DebrisLayout_StopsAtBufferSize()
        {
            var buffer = new Vector3[4];
            Assert.AreEqual(4, DebrisLayout.FillCellCenters(new GridVector(4, 1, 4), 0.5f, buffer));
        }

        [Test]
        public void DestructionSettingsAsset_BuildsValidTable()
        {
            var settings = UnityEditor.AssetDatabase.LoadAssetAtPath<DestructionSettings>(
                "Assets/_BlastLab/ScriptableObjects/DestructionSettings.asset");
            Assert.IsNotNull(settings, "DestructionSettings asset is missing.");
            Assert.DoesNotThrow(() => settings.CreateIntegrityTable());
        }
    }
}
