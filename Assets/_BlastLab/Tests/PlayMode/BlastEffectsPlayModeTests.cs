using System.Collections;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>Several blasts in a row: effects and sounds stay within their pools and budgets, no errors.</summary>
    public class BlastEffectsPlayModeTests
    {
        [UnityTest, Timeout(30000)]
        public IEnumerator EightBlastsInARow_StayWithinBudgets_AndClearOnBuild()
        {
            // Additive: Single would unload the Test Runner's own scene.
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);

            // Test code only: runtime code never searches for objects.
            var builder = Object.FindAnyObjectByType<SandboxBootstrapper>().Builder;
            var view = Object.FindAnyObjectByType<SandboxView>();
            var blasts = Object.FindAnyObjectByType<BlastController>();
            var effects = Object.FindAnyObjectByType<BlastEffectsView>();
            Assert.IsNotNull(effects, "BlastEffectsView not found.");

            // Eight orbs far apart (no chain reactions), more than the effect budget.
            var orb = new ObjectId("charge_gas_canister");
            var ids = new int[8];
            for (var i = 0; i < ids.Length; i++)
            {
                Assert.AreEqual(PlacementResult.Ok, builder.Place(orb, new GridVector(-36 + i * 10, 0, 0), GridRotation.Deg0));
                ids[i] = builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
            }

            var createdEffects = effects.CreatedEffectCount;
            var createdVoices = effects.CreatedVoiceCount;

            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();

            foreach (var id in ids)
            {
                Assert.IsTrue(view.TryGetCharge(id, out var charge));
                blasts.Detonate(charge);
                yield return null;
                Assert.LessOrEqual(effects.ActiveEffectCount, effects.EffectBudget);
                Assert.LessOrEqual(effects.ActiveVoiceCount, effects.VoiceBudget);
            }

            Assert.Greater(effects.ActiveEffectCount, 0, "Effects are playing.");
            Assert.AreEqual(createdEffects, effects.CreatedEffectCount, "No effect objects created during blasts.");
            Assert.AreEqual(createdVoices, effects.CreatedVoiceCount, "No sound objects created during blasts.");

            builder.SetMode(SandboxMode.Build);
            Assert.AreEqual(0, effects.ActiveEffectCount, "Effects are cleared in build mode.");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Sandbox");
        }
    }
}
