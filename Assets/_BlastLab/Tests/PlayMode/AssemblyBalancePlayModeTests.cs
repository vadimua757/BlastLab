using System.Collections;
using System.Text;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>
    /// TASK 014b balance of the multi-part catalog objects against the real charges in the Sandbox scene (physics on,
    /// landing impacts included): a charge right next to the sedan's side — Lv1 only dents and breaks glass, Lv3 knocks
    /// more parts off but the body stands, Lv5 breaks the body. Bicycle: Lv1 close by knocks parts off, Lv3 breaks it.
    /// Each case logs what happened (stage, integrity, parts gone) for tuning.
    /// </summary>
    public class AssemblyBalancePlayModeTests
    {
        private static readonly ObjectId Sedan = new ObjectId("prop_car_sedan");
        private static readonly ObjectId Bicycle = new ObjectId("prop_bicycle");
        private static readonly ObjectId Lv1 = new ObjectId("charge_dynamite");
        private static readonly ObjectId Lv3 = new ObjectId("charge_gas_canister");
        private static readonly ObjectId Lv5 = new ObjectId("charge_barrel");

        private SandboxBuilder builder;
        private SandboxView view;
        private BlastController blasts;

        private struct Outcome
        {
            public bool Broken;
            public int Stage;
            public int GlassGone;
            public int DetachedGone;
            public int Parts;
            public int GlassParts;
        }

        private IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            // Test code only: runtime code never searches for objects.
            builder = Object.FindAnyObjectByType<SandboxBootstrapper>().Builder;
            view = Object.FindAnyObjectByType<SandboxView>();
            blasts = Object.FindAnyObjectByType<BlastController>();
            Assert.IsNotNull(builder);
            Assert.IsNotNull(view);
            Assert.IsNotNull(blasts);
        }

        private int Place(ObjectId id, GridVector cell)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(id, cell, GridRotation.Deg0), $"{id} at {cell}");
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        // Places the target and one charge, launches, detonates, lets physics settle (landing impacts count), records.
        private IEnumerator Run(ObjectId target, ObjectId charge, GridVector chargeCell, Outcome[] result)
        {
            builder.ClearUnlocked();
            var targetId = Place(target, new GridVector(0, 0, 0));
            var chargeId = Place(charge, chargeCell);
            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(targetId, out var block));
            Assert.IsTrue(view.TryGetCharge(chargeId, out var c));
            Assert.IsNotNull(block.Assembly, $"{target}: multi-part object");
            Assert.IsTrue(block.Assembly.IsInitialized);

            blasts.Detonate(c);
            yield return null; // the orb goes off in BlastController.Update
            yield return new WaitForFixedUpdate();
            var model = block.Assembly.Model;
            Debug.Log($"{target} + {charge} right after the blast: broken={block.IsBroken} stage={model.BodyStage} body={model.Body.Current:0}");
            yield return new WaitForSeconds(2f);

            var outcome = new Outcome { Broken = block.IsBroken, Stage = model.BodyStage, Parts = model.PartCount };
            var log = new StringBuilder();
            log.Append($"{target} + {charge} at {chargeCell}: broken={block.IsBroken} stage={model.BodyStage} " +
                       $"body={model.Body.Current:0}/{model.Body.Max:0}; gone:");
            for (var i = 0; i < model.PartCount; i++)
            {
                var glass = model.GetPart(i).Kind == AssemblyPartKind.Glass;
                if (glass) outcome.GlassParts++;
                if (!model.IsGone(i)) continue;
                if (glass) outcome.GlassGone++;
                else outcome.DetachedGone++;
                log.Append(' ').Append(block.Assembly.Config.Parts[i].name);
            }
            Debug.Log(log.ToString());
            result[0] = outcome;

            builder.SetMode(SandboxMode.Build);
            yield return null;
            Assert.IsFalse(block.IsBroken, "Reset: whole again");
            Assert.AreEqual(0, block.Assembly.Model.BodyStage);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Sedan_Lv1_DentsAndBreaksGlass_Lv3_KnocksPartsOff_Lv5_BreaksBody()
        {
            yield return Load();
            // Sedan occupies cells x 0..8, z 0..3; the charge stands right next to the middle of its left side.
            var side = new GridVector(4, 0, 4);
            var r = new Outcome[1];

            yield return Run(Sedan, Lv1, side, r);
            var lv1 = r[0];
            Assert.IsFalse(lv1.Broken, "Lv1 close by must not break the body");
            Assert.GreaterOrEqual(lv1.Stage, 1, "Lv1 dents the body");
            Assert.Greater(lv1.GlassGone, 0, "Lv1 breaks glass");
            Assert.AreEqual(0, lv1.DetachedGone, "Lv1 knocks no metal parts off");

            yield return Run(Sedan, Lv3, side, r);
            var lv3 = r[0];
            Assert.IsFalse(lv3.Broken, "Lv3 next to the side leaves the body standing");
            Assert.Greater(lv3.DetachedGone, lv1.DetachedGone, "Lv3 knocks parts off");
            Assert.GreaterOrEqual(lv3.Stage, lv1.Stage);

            yield return Run(Sedan, Lv5, side, r);
            Assert.IsTrue(r[0].Broken, "Lv5 close by breaks the body");

            // Front: Lv1 at the bumper still only dents and breaks glass at most.
            yield return Run(Sedan, Lv1, new GridVector(9, 0, 1), r);
            Assert.IsFalse(r[0].Broken);
            Assert.AreEqual(0, r[0].DetachedGone, "Lv1 at the front knocks no metal parts off");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Bicycle_Lv1_KnocksPartsOff_Lv3_BreaksIt()
        {
            yield return Load();
            // Bicycle occupies cells x 0..3, z 0; the charge stands next to its side.
            var side = new GridVector(2, 0, 1);
            var r = new Outcome[1];

            yield return Run(Bicycle, Lv1, side, r);
            Assert.IsFalse(r[0].Broken, "Lv1 close by leaves the frame");
            Assert.Greater(r[0].DetachedGone, 0, "Lv1 knocks parts off");

            yield return Run(Bicycle, Lv3, side, r);
            Assert.IsTrue(r[0].Broken, "Lv3 close by breaks the bicycle");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }
    }
}
