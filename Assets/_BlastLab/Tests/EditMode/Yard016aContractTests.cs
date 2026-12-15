using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>
    /// TASK 016a, step 0: contracts of the sedan (prop_car_sedan) and the shed (block_shed_wood) taken from commit 7ca4597,
    /// before their geometry is remodelled in Blender. GUIDs, config fields, sub-asset names (the Blender name contract)
    /// and the counts are exact. Geometry (part boxes, volumes, collider sizes) lives in Fixtures/Yard016aBaseline.json
    /// and is compared with tolerances; the failure messages say which part is off, what was expected and what is there.
    /// </summary>
    public class Yard016aContractTests
    {
        private const string Root = "Assets/_BlastLab/";
        private const string CatalogPath = Root + "ScriptableObjects/Catalog/ObjectCatalog.asset";
        private const string FixturePath = Root + "Tests/EditMode/Fixtures/Yard016aBaseline.json";

        // Tolerances of the baseline comparison.
        private const float PartBoxTolerance = 0.10f;      // m, localCenter and localExtents of sedan parts
        private const float DebrisVolumeTolerance = 0.25f; // relative, sedan debris and part pieces
        private const float ShedVariantVolumeTolerance = 0.10f; // relative, total volume of a shed variant
        private const float ColliderTolerance = 0.05f;     // m, shed fragment collider size and centre

        private const string SedanId = "prop_car_sedan";
        private const string ShedId = "block_shed_wood";

        // ---- GUIDs (from the .meta files of commit 7ca4597) ----
        private static readonly (string path, string guid)[] Guids =
        {
            // Sedan: prefab, catalog config, fracture set, assembly config.
            ("Prefabs/Objects/prop_car_sedan.prefab", "25a53589faa71ab468c27ef6de9a1c2b"),
            ("ScriptableObjects/Catalog/prop_car_sedan.asset", "bbfd7851e17303c49929474e67337df2"),
            ("ScriptableObjects/Fracture/prop_car_sedan_Fracture.asset", "1767c227d9d6b1747a0fafb9e07a29c3"),
            ("ScriptableObjects/Assembly/prop_car_sedan_Assembly.asset", "482ce69c4dd341b4f86861b9f6e8a813"),
            // Sedan: meshes and the model prefab under Art/Models/Yard.
            ("Art/Models/Yard/prop_car_sedan/Body.asset", "a5e6d4f32999bbe4793857aafd11d0db"),
            ("Art/Models/Yard/prop_car_sedan/Model.asset", "f101690afe3821844b1a5bd73b95679d"),
            ("Art/Models/Yard/prop_car_sedan/door_left.asset", "eb1d80ac2a928624396263a5ef1085e8"),
            ("Art/Models/Yard/prop_car_sedan/door_right.asset", "f72e8fb3b0e284343abf01e743b64ef1"),
            ("Art/Models/Yard/prop_car_sedan/glass_rear.asset", "36c73ac90a0689e4ab0367f13e1a26fc"),
            ("Art/Models/Yard/prop_car_sedan/glass_side_left.asset", "6496c9c028d0b0c4b8fa1c2ef701865d"),
            ("Art/Models/Yard/prop_car_sedan/glass_side_right.asset", "4f20cbdf0b8eea34a938ff3ff9fc46c0"),
            ("Art/Models/Yard/prop_car_sedan/glass_windshield.asset", "39029fd55307e9f47a750dc881087919"),
            ("Art/Models/Yard/prop_car_sedan/hood.asset", "de2c627f9fd23754c8c3c64e7436e709"),
            ("Art/Models/Yard/prop_car_sedan/trunk.asset", "f60a81f24290cac4d95af713c36eb6dc"),
            ("Art/Models/Yard/prop_car_sedan/wheel_fl.asset", "24d5c62f69ef80d4297a70dc3b6c9f50"),
            ("Art/Models/Yard/prop_car_sedan/wheel_fr.asset", "87f1b2d3d7fb3d04591b28faafee0f85"),
            ("Art/Models/Yard/prop_car_sedan/wheel_rl.asset", "d208ff99baf2a654c81804fb19976b07"),
            ("Art/Models/Yard/prop_car_sedan/wheel_rr.asset", "34fda64af0a01674b8ac0b86064d4bc9"),
            ("Art/Models/Yard/prop_car_sedan/prop_car_sedan_Model.prefab", "b7a7a774c2b241b47a3b2bd43dff71cd"),
            // Shed.
            ("Prefabs/Objects/block_shed_wood.prefab", "0795cffdc5c90fb408e134b4706a1a59"),
            ("ScriptableObjects/Catalog/block_shed_wood.asset", "41b64e15fa0e7c347bf47d126074f415"),
            ("ScriptableObjects/Fracture/block_shed_wood_Fracture.asset", "48344a98c4cc71540a5c873047a4ae9e"),
            ("Art/Models/Yard/block_shed_wood.asset", "a9064f49606595a4f89280049e22de8f"),
            ("Art/Models/Yard/block_shed_wood_Model.prefab", "8f4dd7cd93fd81941948d508fe25642d"),
        };

        // ---- Sub-asset meshes (name -> fileID inside the .asset), sorted by name ----
        private static readonly (string name, long fileId)[] SedanFractureSubAssets =
        {
            ("prop_car_sedan_body_cabin_front", -5038814987739925497L),
            ("prop_car_sedan_body_cabin_rear", -1112327008077532835L),
            ("prop_car_sedan_body_front", -890097090938330441L),
            ("prop_car_sedan_body_middle", 3320316743723693497L),
            ("prop_car_sedan_body_rear", -867778164600071667L),
        };

        private static readonly (string name, long fileId)[] SedanAssemblySubAssets =
        {
            ("prop_car_sedan_body_stage1", -2344096085400896123L),
            ("prop_car_sedan_body_stage2", 4072962724930165838L),
            ("prop_car_sedan_door_left", -23653633581292933L),
            ("prop_car_sedan_door_right", -3265446346153382911L),
            ("prop_car_sedan_glass_side_left_front", 4480501718370352109L),
            ("prop_car_sedan_glass_side_left_rear", -3225944201358272466L),
            ("prop_car_sedan_glass_side_right_front", -1315778724526610576L),
            ("prop_car_sedan_glass_side_right_rear", -4055766952841850762L),
            ("prop_car_sedan_hood", 6619486187213158950L),
            ("prop_car_sedan_rear_glass_0", 4918439778179453154L),
            ("prop_car_sedan_rear_glass_1", 5582918466075486193L),
            ("prop_car_sedan_rear_glass_2", -6605648213692425997L),
            ("prop_car_sedan_trunk", -5278324182788641366L),
            ("prop_car_sedan_wheel_fl", 644198046920557586L),
            ("prop_car_sedan_wheel_fr", -1038562716659236750L),
            ("prop_car_sedan_wheel_rl", -5636398639667146876L),
            ("prop_car_sedan_wheel_rr", -5792960326534728495L),
            ("prop_car_sedan_windshield_0", 8652659523856964374L),
            ("prop_car_sedan_windshield_1", -5978462771112776382L),
            ("prop_car_sedan_windshield_2", -7380413818405571449L),
            ("prop_car_sedan_windshield_3", -3051273188916152513L),
        };

        private static readonly (string name, long fileId)[] ShedFractureSubAssets =
        {
            ("block_shed_wood_back_b00", 7654194817595479663L),
            ("block_shed_wood_back_b01", 2198256914050873652L),
            ("block_shed_wood_back_b02", 4280660552692908392L),
            ("block_shed_wood_back_b03", 536593622976106937L),
            ("block_shed_wood_back_b04", -3230999916404113233L),
            ("block_shed_wood_back_b05", 7492193850138727062L),
            ("block_shed_wood_back_b06", -4991539247106925949L),
            ("block_shed_wood_back_b07", 6204116341748393444L),
            ("block_shed_wood_back_b11", 7006058851378934645L),
            ("block_shed_wood_back_b12", -5583182877631796003L),
            ("block_shed_wood_back_b13", 4739557825474527456L),
            ("block_shed_wood_back_b14", 7485934560530861576L),
            ("block_shed_wood_back_b15", 370991522333518463L),
            ("block_shed_wood_back_b16", -999924546880440242L),
            ("block_shed_wood_back_b17", 8236396379150628949L),
            ("block_shed_wood_back_frame", 5383275857687024475L),
            ("block_shed_wood_back_panel", 2630133951453894029L),
            ("block_shed_wood_door", -5000719846765902969L),
            ("block_shed_wood_front_b00", -5319143232058918008L),
            ("block_shed_wood_front_b01", 4543844673118267750L),
            ("block_shed_wood_front_b02", -1305555051152103634L),
            ("block_shed_wood_front_b03", 2976116633662070706L),
            ("block_shed_wood_front_b04", 5616287402033595950L),
            ("block_shed_wood_front_b05", 1166508795754144185L),
            ("block_shed_wood_front_b06", 6274167641905351605L),
            ("block_shed_wood_front_b11", -4625473253427344034L),
            ("block_shed_wood_front_b12", 2209683667973971606L),
            ("block_shed_wood_front_b13", 9011517982147061649L),
            ("block_shed_wood_front_b14", -7371015711846233528L),
            ("block_shed_wood_front_b15", -6973056160260383666L),
            ("block_shed_wood_front_b16", 5853148331936250475L),
            ("block_shed_wood_front_b17", -7794044404004953748L),
            ("block_shed_wood_front_frame", -4174131312112574598L),
            ("block_shed_wood_front_panel", -117470699798778885L),
            ("block_shed_wood_left_b00", 9180281198983545789L),
            ("block_shed_wood_left_b01", -5066287233961758579L),
            ("block_shed_wood_left_b02", 241979971924958353L),
            ("block_shed_wood_left_b03", 4244563371924295176L),
            ("block_shed_wood_left_b04", 524386906525588395L),
            ("block_shed_wood_left_b05", 6814302709257514863L),
            ("block_shed_wood_left_b06", 3668968716411444464L),
            ("block_shed_wood_left_b07", -6783438312508777270L),
            ("block_shed_wood_left_b11", -9135489551931003785L),
            ("block_shed_wood_left_b12", 7939785912709796018L),
            ("block_shed_wood_left_b13", 6324077739046486505L),
            ("block_shed_wood_left_b14", 9199677236286837960L),
            ("block_shed_wood_left_b15", -9128749740760713459L),
            ("block_shed_wood_left_b16", -8659799612378732255L),
            ("block_shed_wood_left_b17", -2168342451052913944L),
            ("block_shed_wood_left_frame", -545086221282399848L),
            ("block_shed_wood_left_panel", 436064456556660096L),
            ("block_shed_wood_right_b00", 8282615721317785284L),
            ("block_shed_wood_right_b01", -2340530430174465937L),
            ("block_shed_wood_right_b02", -3616086222471087877L),
            ("block_shed_wood_right_b03", 923928672628026963L),
            ("block_shed_wood_right_b04", -6706548281449356180L),
            ("block_shed_wood_right_b05", -2500128866277139626L),
            ("block_shed_wood_right_b06", -809996694974683540L),
            ("block_shed_wood_right_b07", -9006384796267993462L),
            ("block_shed_wood_right_b11", 2513385509321606407L),
            ("block_shed_wood_right_b12", 1365153512862684821L),
            ("block_shed_wood_right_b13", -9146053626676273612L),
            ("block_shed_wood_right_b14", -4250065799798191278L),
            ("block_shed_wood_right_b15", -4033157146150609223L),
            ("block_shed_wood_right_b16", 7900166746063928396L),
            ("block_shed_wood_right_b17", -2944227030256220820L),
            ("block_shed_wood_right_frame", 607088194688917427L),
            ("block_shed_wood_right_panel", -505007233421492252L),
            ("block_shed_wood_roof_back", 6691529301216400598L),
            ("block_shed_wood_roof_front", 7461658965775222863L),
        };

        // ---- Sedan name contract ----
        private static readonly string[] SedanBodyPieces =
        {
            "prop_car_sedan_body_front", "prop_car_sedan_body_middle", "prop_car_sedan_body_rear",
            "prop_car_sedan_body_cabin_front", "prop_car_sedan_body_cabin_rear",
        };

        private static readonly string[] SedanStageMeshes = { "prop_car_sedan_body_stage1", "prop_car_sedan_body_stage2" };

        private sealed class PartContract
        {
            public string Name;
            public AssemblyPartKind Kind;
            public MaterialKind Material;
            public string[] Pieces;
        }

        // AssemblyConfig.Parts, in this exact order (index i matches PartAssembly.partRenderers[i]).
        private static readonly PartContract[] SedanParts =
        {
            new PartContract { Name = "wheel_fl", Kind = AssemblyPartKind.Detachable, Material = MaterialKind.Metal, Pieces = new[] { "prop_car_sedan_wheel_fl" } },
            new PartContract { Name = "wheel_fr", Kind = AssemblyPartKind.Detachable, Material = MaterialKind.Metal, Pieces = new[] { "prop_car_sedan_wheel_fr" } },
            new PartContract { Name = "wheel_rl", Kind = AssemblyPartKind.Detachable, Material = MaterialKind.Metal, Pieces = new[] { "prop_car_sedan_wheel_rl" } },
            new PartContract { Name = "wheel_rr", Kind = AssemblyPartKind.Detachable, Material = MaterialKind.Metal, Pieces = new[] { "prop_car_sedan_wheel_rr" } },
            new PartContract { Name = "door_left", Kind = AssemblyPartKind.Detachable, Material = MaterialKind.Metal, Pieces = new[] { "prop_car_sedan_door_left" } },
            new PartContract { Name = "door_right", Kind = AssemblyPartKind.Detachable, Material = MaterialKind.Metal, Pieces = new[] { "prop_car_sedan_door_right" } },
            new PartContract { Name = "hood", Kind = AssemblyPartKind.Detachable, Material = MaterialKind.Metal, Pieces = new[] { "prop_car_sedan_hood" } },
            new PartContract { Name = "trunk", Kind = AssemblyPartKind.Detachable, Material = MaterialKind.Metal, Pieces = new[] { "prop_car_sedan_trunk" } },
            new PartContract { Name = "glass_windshield", Kind = AssemblyPartKind.Glass, Material = MaterialKind.Glass,
                Pieces = new[] { "prop_car_sedan_windshield_0", "prop_car_sedan_windshield_1", "prop_car_sedan_windshield_2", "prop_car_sedan_windshield_3" } },
            new PartContract { Name = "glass_rear", Kind = AssemblyPartKind.Glass, Material = MaterialKind.Glass,
                Pieces = new[] { "prop_car_sedan_rear_glass_0", "prop_car_sedan_rear_glass_1", "prop_car_sedan_rear_glass_2" } },
            new PartContract { Name = "glass_side_left", Kind = AssemblyPartKind.Glass, Material = MaterialKind.Glass,
                Pieces = new[] { "prop_car_sedan_glass_side_left_front", "prop_car_sedan_glass_side_left_rear" } },
            new PartContract { Name = "glass_side_right", Kind = AssemblyPartKind.Glass, Material = MaterialKind.Glass,
                Pieces = new[] { "prop_car_sedan_glass_side_right_front", "prop_car_sedan_glass_side_right_rear" } },
        };

        // ---- Shed name contract: FractureSet.Fragments mesh names, in this order ----
        private static readonly string[] ShedFragmentNames =
        {
            "block_shed_wood_door",
            "block_shed_wood_roof_front",
            "block_shed_wood_roof_back",
            "block_shed_wood_front_panel",
            "block_shed_wood_front_frame",
            "block_shed_wood_front_b00",
            "block_shed_wood_front_b01",
            "block_shed_wood_front_b02",
            "block_shed_wood_front_b03",
            "block_shed_wood_front_b04",
            "block_shed_wood_front_b05",
            "block_shed_wood_front_b06",
            "block_shed_wood_front_b11",
            "block_shed_wood_front_b12",
            "block_shed_wood_front_b13",
            "block_shed_wood_front_b14",
            "block_shed_wood_front_b15",
            "block_shed_wood_front_b16",
            "block_shed_wood_front_b17",
            "block_shed_wood_back_panel",
            "block_shed_wood_back_frame",
            "block_shed_wood_back_b00",
            "block_shed_wood_back_b01",
            "block_shed_wood_back_b02",
            "block_shed_wood_back_b03",
            "block_shed_wood_back_b04",
            "block_shed_wood_back_b05",
            "block_shed_wood_back_b06",
            "block_shed_wood_back_b07",
            "block_shed_wood_back_b11",
            "block_shed_wood_back_b12",
            "block_shed_wood_back_b13",
            "block_shed_wood_back_b14",
            "block_shed_wood_back_b15",
            "block_shed_wood_back_b16",
            "block_shed_wood_back_b17",
            "block_shed_wood_left_panel",
            "block_shed_wood_left_frame",
            "block_shed_wood_left_b00",
            "block_shed_wood_left_b01",
            "block_shed_wood_left_b02",
            "block_shed_wood_left_b03",
            "block_shed_wood_left_b04",
            "block_shed_wood_left_b05",
            "block_shed_wood_left_b06",
            "block_shed_wood_left_b07",
            "block_shed_wood_left_b11",
            "block_shed_wood_left_b12",
            "block_shed_wood_left_b13",
            "block_shed_wood_left_b14",
            "block_shed_wood_left_b15",
            "block_shed_wood_left_b16",
            "block_shed_wood_left_b17",
            "block_shed_wood_right_panel",
            "block_shed_wood_right_frame",
            "block_shed_wood_right_b00",
            "block_shed_wood_right_b01",
            "block_shed_wood_right_b02",
            "block_shed_wood_right_b03",
            "block_shed_wood_right_b04",
            "block_shed_wood_right_b05",
            "block_shed_wood_right_b06",
            "block_shed_wood_right_b07",
            "block_shed_wood_right_b11",
            "block_shed_wood_right_b12",
            "block_shed_wood_right_b13",
            "block_shed_wood_right_b14",
            "block_shed_wood_right_b15",
            "block_shed_wood_right_b16",
            "block_shed_wood_right_b17",
        };

        private static readonly (string name, int count, Vector3 facing)[] ShedVariants =
        {
            ("front", 21, new Vector3(0f, 0f, -1f)),
            ("back", 22, new Vector3(0f, 0f, 1f)),
            ("left", 22, new Vector3(-1f, 0f, 0f)),
            ("right", 22, new Vector3(1f, 0f, 0f)),
        };

        private const int ShedIntactVertexCount = 3846;

        // ---- Fixture DTOs (JsonUtility) ----
        [Serializable] private sealed class PartBox { public string name; public Vector3 localCenter; public Vector3 localExtents; }
        [Serializable] private sealed class NamedVolume { public string name; public float volume; }
        [Serializable] private sealed class VariantVolume { public string name; public int fragmentCount; public float totalVolume; }
        [Serializable] private sealed class FragmentCollider { public string name; public Vector3 colliderSize; public Vector3 colliderCenter; }

        [Serializable]
        private sealed class Baseline
        {
            public string note;
            public PartBox[] sedanParts;
            public NamedVolume[] sedanBodyDebris;
            public NamedVolume[] sedanPartPieces;
            public VariantVolume[] shedVariants;
            public FragmentCollider[] shedFragments;
        }

        // ---- Helpers ----
        private static ObjectCatalogConfig LoadCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalogConfig>(CatalogPath);
            Assert.IsNotNull(catalog, $"Catalog not found at {CatalogPath}.");
            return catalog;
        }

        private static SandboxObjectConfig Config(string id)
        {
            var catalog = LoadCatalog();
            var config = catalog.Objects.FirstOrDefault(c => c != null && c.Id == id);
            Assert.IsNotNull(config, $"{id}: not in the catalog.");
            return config;
        }

        private static string GuidOf(UnityEngine.Object asset) => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));

        private static Baseline LoadBaseline()
        {
            Assert.IsTrue(File.Exists(FixturePath), $"Fixture not found: {FixturePath}.");
            var baseline = JsonUtility.FromJson<Baseline>(File.ReadAllText(FixturePath));
            Assert.IsNotNull(baseline, "Fixture is not valid JSON.");
            return baseline;
        }

        private static string F(Vector3 v) => $"({v.x:F3}, {v.y:F3}, {v.z:F3})";

        private static void AssertSubAssets(string assetPath, (string name, long fileId)[] expected, string label)
        {
            var meshes = AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<Mesh>().ToList();
            var errors = new List<string>();

            var actualNames = meshes.Select(m => m.name).ToList();
            foreach (var name in expected.Select(e => e.name).Except(actualNames))
                errors.Add($"missing sub-asset mesh '{name}'");
            foreach (var name in actualNames.Except(expected.Select(e => e.name)))
                errors.Add($"unexpected sub-asset mesh '{name}' (not in the name contract)");
            if (actualNames.Count != actualNames.Distinct().Count())
                errors.Add("duplicate sub-asset mesh names");

            foreach (var (name, fileId) in expected)
            {
                var mesh = meshes.FirstOrDefault(m => m.name == name);
                if (mesh == null) continue;
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mesh, out _, out long actual))
                    errors.Add($"'{name}': no file id");
                else if (actual != fileId)
                    errors.Add($"'{name}': fileID changed, expected {fileId}, actual {actual}");
            }

            Assert.IsEmpty(errors, $"{label} ({assetPath}), sub-asset contract:\n  " + string.Join("\n  ", errors));
        }

        // ================= GUIDs =================

        [Test]
        public void Guids_OfSedanAndShedAssets_AreUnchanged()
        {
            var errors = new List<string>();
            foreach (var (path, guid) in Guids)
            {
                var actual = AssetDatabase.AssetPathToGUID(Root + path);
                if (actual != guid)
                    errors.Add($"{path}: expected GUID {guid}, actual '{(string.IsNullOrEmpty(actual) ? "none (asset missing or moved)" : actual)}'");
            }
            Assert.IsEmpty(errors, "GUIDs must stay, otherwise references and saves break:\n  " + string.Join("\n  ", errors));
        }

        [Test]
        public void CatalogConfigs_ReferenceTheSamePrefabFractureAndAssemblyByGuid()
        {
            var sedan = Config(SedanId);
            Assert.AreEqual("25a53589faa71ab468c27ef6de9a1c2b", GuidOf(sedan.Prefab), "sedan prefab GUID");
            Assert.AreEqual("1767c227d9d6b1747a0fafb9e07a29c3", GuidOf(sedan.Fracture), "sedan fracture set GUID");
            Assert.AreEqual("482ce69c4dd341b4f86861b9f6e8a813", GuidOf(sedan.Assembly), "sedan assembly config GUID");

            var shed = Config(ShedId);
            Assert.AreEqual("0795cffdc5c90fb408e134b4706a1a59", GuidOf(shed.Prefab), "shed prefab GUID");
            Assert.AreEqual("48344a98c4cc71540a5c873047a4ae9e", GuidOf(shed.Fracture), "shed fracture set GUID");
            Assert.IsNull(shed.Assembly, "the shed has no assembly config");
        }

        // ================= Configs =================

        [Test]
        public void SedanConfig_Fields_AreUnchanged()
        {
            var config = Config(SedanId);
            Assert.AreEqual(12, LoadCatalog().Objects.ToList().IndexOf(config), "sedan index in ObjectCatalog");
            Assert.AreEqual(SedanId, config.Id);
            Assert.AreEqual(new Vector3Int(9, 3, 4), config.SizeInCells, "sedan SizeInCells");
            Assert.AreEqual(MaterialKind.Metal, config.MaterialKind, "sedan MaterialKind");
            Assert.AreEqual(DurabilityTier.Medium, config.Durability, "sedan Durability");
            Assert.AreEqual(CatalogGroup.Auto, config.Group, "sedan Group");
            Assert.AreEqual(ObjectCategory.Prop, config.Category, "sedan Category");
            Assert.AreEqual(FractureStyle.Prebuilt, config.FractureStyle, "sedan FractureStyle");
        }

        [Test]
        public void ShedConfig_Fields_AreUnchanged()
        {
            var config = Config(ShedId);
            Assert.AreEqual(9, LoadCatalog().Objects.ToList().IndexOf(config), "shed index in ObjectCatalog");
            Assert.AreEqual(ShedId, config.Id);
            Assert.AreEqual(new Vector3Int(8, 6, 8), config.SizeInCells, "shed SizeInCells");
            Assert.AreEqual(MaterialKind.Wood, config.MaterialKind, "shed MaterialKind");
            Assert.AreEqual(DurabilityTier.Light, config.Durability, "shed Durability");
            Assert.AreEqual(CatalogGroup.Yard, config.Group, "shed Group");
            Assert.AreEqual(ObjectCategory.Block, config.Category, "shed Category");
            Assert.AreEqual(FractureStyle.Prebuilt, config.FractureStyle, "shed FractureStyle");
        }

        // ================= Sedan name contract =================

        [Test]
        public void SedanFractureSet_HasFiveBodyPieces_InOrder_WithTheNameContract()
        {
            var set = Config(SedanId).Fracture;
            CollectionAssert.AreEqual(SedanBodyPieces, set.Fragments.Select(f => f.mesh.name).ToArray(),
                "sedan body pieces (FractureSet.Fragments mesh names, in order)");
            Assert.IsFalse(set.HasVariants, "the sedan has no fracture variants");
            AssertSubAssets(AssetDatabase.GetAssetPath(set), SedanFractureSubAssets, "sedan FractureSet");
        }

        [Test]
        public void SedanAssembly_HasTwelveParts_InOrder_WithKindMaterialAndPieceNames()
        {
            var assembly = Config(SedanId).Assembly;
            Assert.IsNotNull(assembly, "sedan assembly config");
            CollectionAssert.AreEqual(SedanParts.Select(p => p.Name).ToArray(), assembly.Parts.Select(p => p.name).ToArray(),
                "sedan AssemblyConfig part names and order");

            for (var i = 0; i < SedanParts.Length; i++)
            {
                var expected = SedanParts[i];
                var part = assembly.Parts[i];
                Assert.AreEqual(expected.Kind, part.kind, $"part '{expected.Name}': kind");
                Assert.AreEqual(expected.Material, part.material, $"part '{expected.Name}': material");
                CollectionAssert.AreEqual(expected.Pieces, part.pieces.Select(p => p.mesh.name).ToArray(), $"part '{expected.Name}': piece mesh names and order");
            }
        }

        [Test]
        public void SedanAssembly_SubAssetMeshes_AreTheNameContract()
        {
            AssertSubAssets(AssetDatabase.GetAssetPath(Config(SedanId).Assembly), SedanAssemblySubAssets, "sedan AssemblyConfig");
        }

        [Test]
        public void Sedan_HasTwentyFourPieces_FiveBody_EightDetachable_ElevenGlass()
        {
            var config = Config(SedanId);
            var assembly = config.Assembly;
            var detachable = assembly.Parts.Where(p => p.kind == AssemblyPartKind.Detachable).Sum(p => p.pieces.Length);
            var glass = assembly.Parts.Where(p => p.kind == AssemblyPartKind.Glass).Sum(p => p.pieces.Length);

            Assert.AreEqual(5, config.Fracture.Fragments.Count, "sedan body pieces");
            Assert.AreEqual(8, detachable, "sedan detachable-part pieces");
            Assert.AreEqual(11, glass, "sedan glass shards");
            Assert.AreEqual(19, assembly.PieceCount, "sedan AssemblyConfig.PieceCount");
            Assert.AreEqual(24, config.Fracture.Fragments.Count + assembly.PieceCount, "sedan pieces in total");
        }

        [Test]
        public void SedanDentStages_AreTwoMeshes_WithTheBodyVertexCount()
        {
            var assembly = Config(SedanId).Assembly;
            CollectionAssert.AreEqual(SedanStageMeshes, assembly.BodyStageMeshes.Select(m => m.name).ToArray(), "dent stage mesh names");
            Assert.AreEqual(2, assembly.StageFractions.Count, "dent stage fractions");

            var body = AssetDatabase.LoadAssetAtPath<Mesh>(Root + "Art/Models/Yard/prop_car_sedan/Body.asset");
            Assert.IsNotNull(body, "Art/Models/Yard/prop_car_sedan/Body.asset (the intact body mesh)");
            Assert.Greater(body.vertexCount, 0, "intact body vertex count");
            foreach (var stage in assembly.BodyStageMeshes)
                Assert.AreEqual(body.vertexCount, stage.vertexCount, $"{stage.name}: vertex count must equal the body's (same order, dents only move vertices)");
        }

        // ================= Shed name contract =================

        [Test]
        public void ShedFractureSet_HasSeventyFragments_InOrder_WithTheNameContract()
        {
            var set = Config(ShedId).Fracture;
            Assert.AreEqual(70, set.Fragments.Count, "shed fragment count");
            CollectionAssert.AreEqual(ShedFragmentNames, set.Fragments.Select(f => f.mesh.name).ToArray(), "shed fragment mesh names and order");
            AssertSubAssets(AssetDatabase.GetAssetPath(set), ShedFractureSubAssets, "shed FractureSet");
        }

        [Test]
        public void ShedFractureSet_HasFourVariants_WithCountsAndFacings()
        {
            var set = Config(ShedId).Fracture;
            Assert.AreEqual(ShedVariants.Length, set.Variants.Count, "shed variant count");
            for (var i = 0; i < ShedVariants.Length; i++)
            {
                var (name, count, facing) = ShedVariants[i];
                Assert.AreEqual(name, set.Variants[i].name, $"variant {i}: name");
                Assert.AreEqual(count, set.Variants[i].fragments.Length, $"variant '{name}': fragment count");
                Assert.AreEqual(0f, (set.Variants[i].facing - facing).magnitude, 1e-4f, $"variant '{name}': facing");
                Assert.AreEqual(set.Variants[i].fragments.Length, set.Variants[i].fragments.Distinct().Count(), $"variant '{name}': each fragment once");
            }
        }

        [Test]
        public void ShedIntactMesh_Exists()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Root + "Art/Models/Yard/block_shed_wood.asset");
            Assert.IsNotNull(mesh, "block_shed_wood.asset (intact shed mesh)");
            Assert.AreEqual(ShedIntactVertexCount, mesh.vertexCount,
                "intact shed vertex count (informational: changes with a new model, update together with the baseline)");
        }

        // ================= Geometry baseline (with tolerances) =================

        [Test]
        public void Fixture_CoversTheWholeContract()
        {
            var baseline = LoadBaseline();
            Assert.AreEqual(SedanParts.Length, baseline.sedanParts.Length, "fixture: sedan parts");
            Assert.AreEqual(5, baseline.sedanBodyDebris.Length, "fixture: sedan body debris");
            Assert.AreEqual(19, baseline.sedanPartPieces.Length, "fixture: sedan part pieces");
            Assert.AreEqual(4, baseline.shedVariants.Length, "fixture: shed variants");
            Assert.AreEqual(70, baseline.shedFragments.Length, "fixture: shed fragments");
        }

        [Test]
        public void SedanParts_StayWithinTheBaselineBoxes()
        {
            var baseline = LoadBaseline();
            var assembly = Config(SedanId).Assembly;
            var errors = new List<string>();

            foreach (var expected in baseline.sedanParts)
            {
                var part = assembly.Parts.FirstOrDefault(p => p.name == expected.name);
                if (part == null)
                {
                    errors.Add($"part '{expected.name}': missing in AssemblyConfig");
                    continue;
                }

                var extents = new Vector3(Mathf.Abs(part.localExtents.x), Mathf.Abs(part.localExtents.y), Mathf.Abs(part.localExtents.z));
                CheckVector(errors, expected.name, "localCenter", expected.localCenter, part.localCenter, PartBoxTolerance);
                CheckVector(errors, expected.name, "localExtents", expected.localExtents, extents, PartBoxTolerance);
            }

            Assert.IsEmpty(errors, $"Sedan part boxes differ from the baseline by more than ±{PartBoxTolerance:F2} m (fit the Blender geometry):\n  " + string.Join("\n  ", errors));
        }

        [Test]
        public void SedanDebrisVolumes_StayWithinTheBaseline()
        {
            var baseline = LoadBaseline();
            var config = Config(SedanId);
            var errors = new List<string>();

            var actualBody = config.Fracture.Fragments.ToDictionary(f => f.mesh.name, f => f.volume);
            var actualPieces = config.Assembly.Parts.SelectMany(p => p.pieces).ToDictionary(f => f.mesh.name, f => f.volume);

            foreach (var expected in baseline.sedanBodyDebris)
                CheckVolume(errors, "body debris", expected, actualBody, DebrisVolumeTolerance);
            foreach (var expected in baseline.sedanPartPieces)
                CheckVolume(errors, "part piece", expected, actualPieces, DebrisVolumeTolerance);

            Assert.IsEmpty(errors, $"Sedan debris volumes differ from the baseline by more than ±{DebrisVolumeTolerance:P0} (volume is the piece's mass):\n  " + string.Join("\n  ", errors));
        }

        [Test]
        public void ShedVariantVolumes_StayWithinTheBaseline()
        {
            var baseline = LoadBaseline();
            var set = Config(ShedId).Fracture;
            var errors = new List<string>();

            foreach (var expected in baseline.shedVariants)
            {
                var index = -1;
                for (var i = 0; i < set.Variants.Count; i++)
                    if (set.Variants[i].name == expected.name) index = i;
                if (index < 0)
                {
                    errors.Add($"variant '{expected.name}': missing");
                    continue;
                }

                var total = set.Variants[index].fragments.Sum(i => set.Fragments[i].volume);
                var allowed = expected.totalVolume * ShedVariantVolumeTolerance;
                if (Mathf.Abs(total - expected.totalVolume) > allowed)
                    errors.Add($"variant '{expected.name}': total volume expected {expected.totalVolume:F4} m3 (±{allowed:F4}), actual {total:F4} m3 ({(total / expected.totalVolume - 1f):+0.0%;-0.0%})");
            }

            Assert.IsEmpty(errors, $"Shed variant volumes differ from the baseline by more than ±{ShedVariantVolumeTolerance:P0}:\n  " + string.Join("\n  ", errors));
        }

        [Test]
        public void ShedFragmentColliders_StayWithinTheBaseline()
        {
            var baseline = LoadBaseline();
            var set = Config(ShedId).Fracture;
            var actual = new Dictionary<string, FractureSet.Fragment>();
            foreach (var fragment in set.Fragments) actual[fragment.mesh.name] = fragment;
            var errors = new List<string>();

            foreach (var expected in baseline.shedFragments)
            {
                if (!actual.TryGetValue(expected.name, out var fragment))
                {
                    errors.Add($"fragment '{expected.name}': missing");
                    continue;
                }

                CheckVector(errors, expected.name, "colliderSize", expected.colliderSize, fragment.colliderSize, ColliderTolerance);
                CheckVector(errors, expected.name, "colliderCenter", expected.colliderCenter, fragment.colliderCenter, ColliderTolerance);
            }

            Assert.IsEmpty(errors, $"Shed fragment colliders differ from the baseline by more than ±{ColliderTolerance * 100f:F0} cm:\n  " + string.Join("\n  ", errors));
        }

        private static void CheckVector(List<string> errors, string owner, string field, Vector3 expected, Vector3 actual, float tolerance)
        {
            if (Mathf.Abs(expected.x - actual.x) <= tolerance && Mathf.Abs(expected.y - actual.y) <= tolerance && Mathf.Abs(expected.z - actual.z) <= tolerance)
                return;
            errors.Add($"'{owner}': {field} expected {F(expected)}, actual {F(actual)}, delta {F(actual - expected)} (allowed ±{tolerance:F2})");
        }

        private static void CheckVolume(List<string> errors, string kind, NamedVolume expected, Dictionary<string, float> actual, float tolerance)
        {
            if (!actual.TryGetValue(expected.name, out var volume))
            {
                errors.Add($"{kind} '{expected.name}': missing");
                return;
            }

            var allowed = expected.volume * tolerance;
            if (Mathf.Abs(volume - expected.volume) > allowed)
                errors.Add($"{kind} '{expected.name}': volume expected {expected.volume:F5} m3 (±{allowed:F5}), actual {volume:F5} m3 ({(volume / expected.volume - 1f):+0.0%;-0.0%})");
        }
    }
}
