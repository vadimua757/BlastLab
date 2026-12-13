using System.Linq;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Tests.EditMode
{
    /// <summary>
    /// TASK 014b balance of the catalog multi-part objects against the catalog charges, blast damage only (deterministic,
    /// no physics): real AssemblyConfig, BlastSettings and DestructionSettings assets, a charge standing right next to the
    /// object on the grid. Sedan: Lv1 dents and breaks glass only, Lv3 knocks parts off (body stands), Lv5 breaks the body.
    /// Bicycle: Lv1 knocks parts off, Lv3 breaks it. Landing impacts are not part of this check.
    /// </summary>
    public class AssemblyBalanceTests
    {
        private const string SettingsDir = "Assets/_BlastLab/ScriptableObjects";
        private const float CellSize = 0.5f;

        private struct Outcome
        {
            public bool Broken;
            public int Stage;
            public int GlassGone;
            public int PartsGone;
        }

        private static SandboxObjectConfig Config(string id)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>($"{SettingsDir}/Catalog/ObjectCatalog.asset");
            var config = catalog.Objects.FirstOrDefault(c => c != null && c.Id == id);
            Assert.IsNotNull(config, $"{id} missing (BlastLab ▸ Build Yard Props).");
            Assert.IsNotNull(config.Assembly, $"{id} has no assembly.");
            return config;
        }

        private static SandboxObjectConfig Charge(string id)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>($"{SettingsDir}/Catalog/ObjectCatalog.asset");
            return catalog.Objects.First(c => c != null && c.Id == id);
        }

        // Charge of `chargeId` standing on the ground right next to the object, `offset` = its cell centre relative to the
        // object's pivot in cells (x, z); centre height = half the charge's height.
        private static Outcome Blast(string targetId, string chargeId, Vector2 offsetCells)
        {
            var target = Config(targetId);
            var charge = Charge(chargeId);
            var blast = AssetDatabase.LoadAssetAtPath<BlastSettings>($"{SettingsDir}/BlastSettings.asset");
            var destruction = AssetDatabase.LoadAssetAtPath<DestructionSettings>($"{SettingsDir}/DestructionSettings.asset");
            var tier = destruction.CreateIntegrityTable().MaxFor(target.Durability);

            var footprint = (Vector3)target.SizeInCells * CellSize;
            var body = new BlockIntegrity(target.Assembly.BodyIntegrityFor(tier));
            var model = target.Assembly.CreateModel(body, tier, new Vector3(0f, footprint.y * 0.5f, 0f), footprint * 0.5f);
            var center = new Vector3(offsetCells.x * CellSize, charge.SizeInCells.y * CellSize * 0.5f, offsetCells.y * CellSize);
            model.ApplyBlast(blast.CreateProfile(charge.ChargePowerLevel), center);

            var outcome = new Outcome { Broken = model.IsBroken, Stage = model.BodyStage };
            var gone = "";
            for (var i = 0; i < model.PartCount; i++)
            {
                if (!model.IsGone(i)) continue;
                if (model.GetPart(i).Kind == AssemblyPartKind.Glass) outcome.GlassGone++;
                else outcome.PartsGone++;
                gone += " " + target.Assembly.Parts[i].name;
            }
            Debug.Log($"{targetId} + {chargeId} (Lv{charge.ChargePowerLevel}) at {offsetCells}: broken={model.IsBroken} " +
                      $"stage={model.BodyStage} body={body.Current:0}/{body.Max:0}; gone:{gone}");
            return outcome;
        }

        // Sedan: 9 × 4 cells, pivot in the middle. A 1-cell charge next to the middle of the long side sits 2.5 cells
        // from the pivot in z; next to the front bumper 5 cells in x.
        private static readonly Vector2 SedanSide = new Vector2(0f, 2.5f);
        private static readonly Vector2 SedanFront = new Vector2(5f, 0f);
        private static readonly Vector2 SedanRearCorner = new Vector2(-5f, 2.5f);

        [Test]
        public void Sedan_Lv1Close_DentsAndBreaksGlassOnly()
        {
            foreach (var spot in new[] { SedanSide, SedanFront, SedanRearCorner })
            {
                var r = Blast("prop_car_sedan", "charge_dynamite", spot);
                Assert.IsFalse(r.Broken, $"Lv1 at {spot}: body stands");
                Assert.AreEqual(0, r.PartsGone, $"Lv1 at {spot}: no metal parts off");
            }
            var side = Blast("prop_car_sedan", "charge_dynamite", SedanSide);
            Assert.AreEqual(1, side.Stage, "Lv1 at the side: first dent stage");
            Assert.Greater(side.GlassGone, 0, "Lv1 at the side: glass breaks");
        }

        [Test]
        public void Sedan_Lv2AndLv3Close_KnockPartsOff_BodyStands()
        {
            var lv1 = Blast("prop_car_sedan", "charge_dynamite", SedanSide);
            var lv3 = Blast("prop_car_sedan", "charge_gas_canister", SedanSide);
            Assert.IsFalse(lv3.Broken, "Lv3 at the side: body stands");
            Assert.AreEqual(2, lv3.Stage, "Lv3: second dent stage");
            Assert.Greater(lv3.PartsGone, lv1.PartsGone + 1, "Lv3 knocks more parts off");
            Assert.Greater(lv3.GlassGone, lv1.GlassGone - 1);

            var lv2 = Blast("prop_car_sedan", "charge_dynamite_bundle", SedanSide);
            Assert.IsFalse(lv2.Broken);
            Assert.LessOrEqual(lv2.PartsGone, lv3.PartsGone);
        }

        [Test]
        public void Sedan_Lv5Close_BreaksBody_EvenOneCellAway()
        {
            Assert.IsTrue(Blast("prop_car_sedan", "charge_barrel", SedanSide).Broken, "Lv5 next to the side");
            Assert.IsTrue(Blast("prop_car_sedan", "charge_barrel", SedanFront).Broken, "Lv5 next to the front");
            Assert.IsTrue(Blast("prop_car_sedan", "charge_barrel", SedanSide + new Vector2(0f, 1f)).Broken, "Lv5 one cell away");
            Assert.IsFalse(Blast("prop_car_sedan", "charge_tnt_crate", new Vector2(0f, 3f)).Broken, "Lv4 next to the side: body stands");
        }

        [Test]
        public void Bicycle_Lv1Close_KnocksPartsOff_Lv3Breaks()
        {
            // Bicycle: 4 × 1 cells; a charge next to the side sits 1 cell from the pivot in z.
            var side = new Vector2(0f, 1f);
            var lv1 = Blast("prop_bicycle", "charge_dynamite", side);
            Assert.IsFalse(lv1.Broken, "Lv1: frame stands");
            Assert.Greater(lv1.PartsGone, 0, "Lv1: parts off");
            Assert.IsTrue(Blast("prop_bicycle", "charge_gas_canister", side).Broken, "Lv3 breaks the bicycle");
        }
    }
}
