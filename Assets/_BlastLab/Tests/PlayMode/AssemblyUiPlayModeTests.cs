using System.Collections;
using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>
    /// TASK 014b UI scenario: tab «Двір» -> drag the sedan from the catalog onto the field (the ghost is the real prefab
    /// with a passive PartAssembly) -> Launch -> a Lv3 charge beside it -> the car is damaged.
    /// </summary>
    public class AssemblyUiPlayModeTests : InputTestFixture
    {
        private static readonly ObjectId Sedan = new ObjectId("prop_car_sedan");
        private static readonly ObjectId Lv3 = new ObjectId("charge_gas_canister");

        private Mouse mouse;
        private GameObject eventSystemObject;
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>();

        public override void TearDown()
        {
            if (!SceneManager.GetSceneByName("Sandbox").isLoaded) base.TearDown();
        }

        [UnityTearDown]
        public IEnumerator UnloadThenRestoreInput()
        {
            try
            {
                if (SceneManager.GetSceneByName("Sandbox").isLoaded)
                    yield return SceneManager.UnloadSceneAsync("Sandbox");
                if (eventSystemObject != null) Object.Destroy(eventSystemObject);
                yield return null;
            }
            finally
            {
                base.TearDown();
            }
        }

        private bool IsOverUi(Vector2 point)
        {
            var eventSystem = EventSystem.current;
            uiHits.Clear();
            eventSystem.RaycastAll(new PointerEventData(eventSystem) { position = point }, uiHits);
            return uiHits.Count > 0;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator YardTab_DragSedanToField_Launch_Lv3_DamagesTheCar()
        {
            mouse = InputSystem.AddDevice<Mouse>();
            eventSystemObject = new GameObject("TestEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            yield return null;
            yield return null;

            // Test code only: runtime code never searches for objects.
            var builder = Object.FindAnyObjectByType<SandboxBootstrapper>().Builder;
            var view = Object.FindAnyObjectByType<SandboxView>();
            var placement = Object.FindAnyObjectByType<PlacementController>();
            var panel = Object.FindAnyObjectByType<BuildPanelView>();
            var blasts = Object.FindAnyObjectByType<BlastController>();
            var camera = Object.FindAnyObjectByType<CameraRigController>().GetComponent<Camera>();

            panel.SelectTab(CatalogTab.Yard);
            yield return null;
            yield return null;
            Assert.AreEqual(CatalogTab.Yard, panel.ActiveTab);
            Assert.IsTrue(panel.IsCatalogItemShown(Sedan), "the sedan is on the Yard tab");

            CatalogButtonView button = null;
            foreach (var b in Object.FindObjectsByType<CatalogButtonView>())
                if (b.Id == Sedan) button = b;
            Assert.IsNotNull(button);
            var rect = (RectTransform)button.transform;
            var from = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            Assert.IsTrue(IsOverUi(from), "precondition: the sedan button is on screen");
            var field = new Vector2(Screen.width * 0.45f, Screen.height * 0.55f);
            Assert.IsFalse(IsOverUi(field));
            Assert.IsTrue(Physics.Raycast(camera.ScreenPointToRay(field), 500f), "precondition: field point hits the ground");

            var via = from + new Vector2(0f, Screen.height * 0.08f);
            Move(mouse.position, from, queueEventOnly: true);
            yield return null;
            Press(mouse.leftButton, queueEventOnly: true);
            yield return null;
            for (var i = 1; i <= 4; i++)
            {
                Move(mouse.position, Vector2.Lerp(from, via, i / 4f), queueEventOnly: true);
                yield return null;
            }
            for (var i = 1; i <= 8; i++)
            {
                Move(mouse.position, Vector2.Lerp(via, field, i / 8f), queueEventOnly: true);
                yield return null;
            }
            yield return null;

            // Mid-drag: the ghost of the car exists, shows, and its PartAssembly is passive.
            Assert.IsTrue(placement.IsPreviewVisible, "ghost of the car is shown while dragging");
            var ghostAssembly = placement.GetComponentInChildren<PartAssembly>(true);
            Assert.IsNotNull(ghostAssembly, "ghost is the real prefab");
            Assert.IsFalse(ghostAssembly.IsInitialized, "ghost PartAssembly is not initialized");
            Assert.AreEqual(0, ghostAssembly.RemainingPieceCount);
            Assert.IsFalse(ghostAssembly.ApplyBlast(new BlastProfile(5f, 1000f, 0f, 0f, new[] { 1f, 1f }), ghostAssembly.transform.position));

            Release(mouse.leftButton, queueEventOnly: true);
            yield return null;
            yield return null;
            Assert.AreEqual(1, builder.Layout.Count, "the car was placed by the drag");
            var placed = builder.Layout.Objects[0];
            Assert.AreEqual(Sedan, placed.ObjectId);
            Assert.IsFalse(placement.IsPreviewVisible, "ghost hidden after the drop");

            // A Lv3 charge beside the car: try the sides in turn (the drop cell depends on the screen).
            var carCell = placed.Position;
            var offsets = new[] { new GridVector(4, 0, 4), new GridVector(4, 0, -3), new GridVector(-3, 0, 1), new GridVector(10, 0, 1) };
            var chargeId = 0;
            foreach (var o in offsets)
            {
                var cell = new GridVector(carCell.X + o.X, 0, carCell.Z + o.Z);
                if (builder.CanPlace(Lv3, cell, GridRotation.Deg0) != PlacementResult.Ok) continue;
                Assert.AreEqual(PlacementResult.Ok, builder.Place(Lv3, cell, GridRotation.Deg0));
                chargeId = builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
                break;
            }
            Assert.AreNotEqual(0, chargeId, "found a free cell for the charge");

            builder.SetMode(SandboxMode.Launch);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(view.TryGetBlock(placed.InstanceId, out var block));
            Assert.IsNotNull(block.Assembly, "the dropped car is a multi-part object in Launch");
            Assert.IsTrue(block.Assembly.IsInitialized);
            Assert.IsTrue(view.TryGetCharge(chargeId, out var charge));
            blasts.Detonate(charge);
            yield return null;
            yield return new WaitForSeconds(1.5f);

            var model = block.Assembly.Model;
            var gone = 0;
            for (var i = 0; i < model.PartCount; i++) if (model.IsGone(i)) gone++;
            Debug.Log($"UI car + Lv3: broken={block.IsBroken} stage={model.BodyStage} gone={gone}");
            Assert.IsTrue(block.IsBroken || model.BodyStage >= 1 || gone > 0, "the car was damaged");
        }
    }
}
