using System.Collections;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>
    /// TASK 015.2 (owner decision 6): the real shed in the real Sandbox scene, blasted by Lv3 and Lv5 from each side, uses
    /// the variant of that side: the near wall flies apart into single boards, the far walls fall as panels, the door stays
    /// whole; pieces + chips stay within the per-object limit, splinters appear, nothing sinks, Reset restores the shed,
    /// and a landing after a blast does not change the variant.
    /// </summary>
    public class ShedVariantPlayModeTests
    {
        private const int PieceLimit = 24;
        private const int PieceTarget = 22; // PieceLimit − chip reserve
        private const int MinPlanks = 14;
        private const float PlankThin = 0.05f;
        private const float PlankNarrow = 0.25f;
        private const float PlankMinLength = 1.5f;
        private const float WallBoardMaxLength = 2.1f;   // front and back boards
        private const float GableBoardMaxLength = 2.9f;  // gable boards run up to the roof line (up to 2.82 m)
        private const float EarlyWindow = 0.2f;          // seconds after the blast for the speed check
        // Fastest near-wall board in the first 0.2 s, m/s: measured 6.0–7.4 (Lv3) and 10.3–11.5 (Lv5), the same as the other
        // pieces (5.8–7.0 / 10.6–11.1); a board pushed out of an overlapping collider at spawn would be faster.
        private const float NearBoardMaxSpeed = 13f;

        private static readonly ObjectId Shed = new ObjectId("block_shed_wood");
        private static readonly ObjectId Lv3 = new ObjectId("charge_gas_canister");
        private static readonly ObjectId Lv5 = new ObjectId("charge_barrel");

        // Variant index, its name, and where a 1 × 1 charge stands next to a shed placed at (0, 0, 0) (8 × 8 cells).
        private static readonly (int Variant, string Name, GridVector Charge)[] Sides =
        {
            (0, "front", new GridVector(4, 0, -1)),
            (1, "back", new GridVector(4, 0, 8)),
            (2, "left", new GridVector(-1, 0, 4)),
            (3, "right", new GridVector(8, 0, 4)),
        };

        private SandboxBuilder builder;
        private SandboxView view;
        private BlastController blasts;
        private DebrisPool pool;
        private SplinterBurstView splinters;

        private IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            // Test code only: runtime code never searches for objects.
            builder = Object.FindAnyObjectByType<SandboxBootstrapper>().Builder;
            view = Object.FindAnyObjectByType<SandboxView>();
            blasts = Object.FindAnyObjectByType<BlastController>();
            pool = Object.FindAnyObjectByType<DebrisPool>();
            splinters = Object.FindAnyObjectByType<SplinterBurstView>();
            Assert.IsNotNull(builder);
            Assert.IsNotNull(view);
            Assert.IsNotNull(blasts);
            Assert.IsNotNull(pool);
            Assert.IsNotNull(splinters);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }

        private int Place(ObjectId id, GridVector at)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(id, at, GridRotation.Deg0), $"{id} at {at.X},{at.Y},{at.Z}");
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        // Active pool pieces shaped like a single wall board: thin, narrow and wall-high (mesh size × scale).
        private int CountPlanks(float maxLength)
        {
            var planks = 0;
            for (var i = 0; i < pool.transform.childCount; i++)
            {
                var piece = pool.transform.GetChild(i);
                if (!piece.gameObject.activeSelf || !piece.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                var size = Vector3.Scale(filter.sharedMesh.bounds.size, piece.lossyScale);
                var sides = new[] { Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z) };
                System.Array.Sort(sides);
                if (sides[0] <= PlankThin && sides[1] <= PlankNarrow && sides[2] >= PlankMinLength && sides[2] <= maxLength) planks++;
            }
            return planks;
        }

        private IEnumerator BreakFromEverySide(ObjectId charge, string level)
        {
            yield return Load();
            foreach (var (variant, name, chargeAt) in Sides)
                yield return BreakOnce(charge, $"{level} from {name}", GridRotation.Deg0, chargeAt, variant);
        }

        // Places the shed at (0, 0, 0) with `rotation` and the charge at `chargeAt`, breaks it and checks everything.
        private IEnumerator BreakOnce(ObjectId charge, string label, GridRotation rotation, GridVector chargeAt, int variant)
        {
            builder.ClearUnlocked();
            Assert.AreEqual(PlacementResult.Ok, builder.Place(Shed, new GridVector(0, 0, 0), rotation), $"{label}: shed placed");
            var shedId = builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
            var chargeId = Place(charge, chargeAt);
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(shedId, out var block), $"{label}: spawned");
            Assert.IsTrue(view.TryGetCharge(chargeId, out var c), $"{label}: charge");
            Assert.AreEqual(0, pool.ActiveCount, $"{label}: clean pool");
            var fracture = block.Fracture;
            Assert.IsNotNull(fracture);
            Assert.AreEqual(4, fracture.VariantCount, "four side variants");
            var nearPrefix = $"block_shed_wood_{fracture.Variants[variant].name}_b";

            blasts.Detonate(c);
            yield return null;
            yield return new WaitForFixedUpdate();

            Assert.IsTrue(block.IsBroken, $"{label}: broken");
            Assert.AreEqual(variant, block.CurrentVariant, $"{label}: the variant of the side that was hit");
            Assert.AreEqual(fracture.CountOf(variant), block.PieceCount, $"{label}: pieces of that variant");
            Assert.LessOrEqual(block.PieceCount, PieceTarget, $"{label}: pieces within limit − chip reserve");
            Assert.AreEqual(block.PieceCount + block.ChipsSpawned, pool.ActiveCount, $"{label}: pool holds pieces + chips");
            Assert.LessOrEqual(pool.ActiveCount, PieceLimit, $"{label}: per-object limit");

            var gable = fracture.Variants[variant].name == "left" || fracture.Variants[variant].name == "right";
            var planks = CountPlanks(gable ? GableBoardMaxLength : WallBoardMaxLength);
            Assert.GreaterOrEqual(planks, MinPlanks, $"{label}: the near wall flies apart into boards");

            // 3 s: lowest piece, peak splinters, the variant stays; the first 0.2 s: fastest near-wall board vs the rest.
            var minY = float.MaxValue;
            var peakLive = 0;
            var nearMax = 0f;
            var otherMax = 0f;
            var elapsed = 0f;
            var steps = Mathf.CeilToInt(3f / Time.fixedDeltaTime);
            for (var s = 0; s < steps; s++)
            {
                if (elapsed <= EarlyWindow) SampleSpeeds(nearPrefix, ref nearMax, ref otherMax);
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;
                peakLive = Mathf.Max(peakLive, splinters.LiveParticles);
                for (var i = 0; i < pool.transform.childCount; i++)
                {
                    var piece = pool.transform.GetChild(i);
                    if (piece.gameObject.activeSelf) minY = Mathf.Min(minY, piece.position.y);
                }
            }
            Debug.Log($"shed {label}: variant={block.CurrentVariant} pieces={block.PieceCount} chips={block.ChipsSpawned} planks={planks} " +
                      $"peakLive={peakLive} minY(3s)={minY:0.###} nearBoardMaxSpeed(0.2s)={nearMax:0.00} otherMaxSpeed(0.2s)={otherMax:0.00}");
            Assert.Greater(peakLive, 0, $"{label}: splinters");
            Assert.GreaterOrEqual(minY, -0.05f, $"{label}: a piece sank through the ground");
            Assert.LessOrEqual(nearMax, NearBoardMaxSpeed, $"{label}: a near-wall board shot out (spawn overlap?)");
            Assert.AreEqual(variant, block.CurrentVariant, $"{label}: landings after the blast keep the variant");

            builder.SetMode(SandboxMode.Build);
            yield return null;
            Assert.AreEqual(0, pool.ActiveCount, $"{label}: debris cleared");
            Assert.IsTrue(block.gameObject.activeSelf, $"{label}: whole again");
            Assert.IsFalse(block.IsBroken, $"{label}: not broken after Reset");
        }

        // Fastest active pool piece: single boards of the near wall (by mesh name) and everything else except chips.
        private void SampleSpeeds(string nearPrefix, ref float nearMax, ref float otherMax)
        {
            for (var i = 0; i < pool.transform.childCount; i++)
            {
                var piece = pool.transform.GetChild(i);
                if (!piece.gameObject.activeSelf || !piece.TryGetComponent<Rigidbody>(out var body) ||
                    !piece.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                var mesh = filter.sharedMesh.name;
                if (!mesh.StartsWith("block_shed_wood_")) continue; // chips
                var speed = body.linearVelocity.magnitude;
                if (mesh.StartsWith(nearPrefix)) nearMax = Mathf.Max(nearMax, speed);
                else otherMax = Mathf.Max(otherMax, speed);
            }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Lv3_FromEachSide_PicksThatSidesVariant_BoardsFly_NothingSinks_ResetRestores()
        {
            yield return BreakFromEverySide(Lv3, "Lv3");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Lv5_FromEachSide_PicksThatSidesVariant_BoardsFly_NothingSinks_ResetRestores()
        {
            yield return BreakFromEverySide(Lv5, "Lv5");
        }

        // Rotated sheds: the yaw is GridRotation × 90° (GridPlacementMath.YawDegrees), so a charge on world +X hits
        // local +Z (back) at 90° and local −X (left) at 180°; the variant follows the shed's own side, not the world's.
        [UnityTest, Timeout(120000)]
        public IEnumerator RotatedShed_ChargeOnWorldPlusX_PicksTheShedsLocalSide()
        {
            yield return Load();
            yield return BreakOnce(Lv3, "Lv3 world +X, shed at 90°", GridRotation.Deg90, new GridVector(8, 0, 4), 1);
            yield return BreakOnce(Lv3, "Lv3 world +X, shed at 180°", GridRotation.Deg180, new GridVector(8, 0, 4), 2);
        }

        // A weak blast from +X marks the right side; the shed is then dropped (a landing, bottom contact) and broken:
        // the variant is still the blast's.
        [UnityTest, Timeout(60000)]
        public IEnumerator Landing_AfterABlast_DoesNotChangeTheVariant()
        {
            yield return Load();
            var shedId = Place(Shed, new GridVector(0, 0, 0));
            Place(Lv3, new GridVector(20, 0, 20)); // far: only to be able to launch
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(shedId, out var block));

            var box = block.GetComponent<Collider>();
            var center = box.bounds.center + new Vector3(3f, 0f, 0f);
            block.ApplyBlast(new BlastProfile(5f, 5f, 0f, 0f, new[] { 1f, 1f, 1f }), center, box.ClosestPoint(center));
            Assert.IsFalse(block.IsBroken, "a weak blast does not break it");
            Assert.AreEqual(3, block.CurrentVariant, "right side marked by the blast");

            block.transform.position += Vector3.up * 0.4f;
            Physics.SyncTransforms();
            var body = block.GetComponent<Rigidbody>();
            body.useGravity = true;
            block.Wake();
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(3, block.CurrentVariant, "the landing does not pick the variant");

            if (!block.IsBroken) block.Break();
            Assert.AreEqual(3, block.CurrentVariant);
            Assert.AreEqual(block.Fracture.CountOf(3), block.PieceCount);
        }
    }
}
