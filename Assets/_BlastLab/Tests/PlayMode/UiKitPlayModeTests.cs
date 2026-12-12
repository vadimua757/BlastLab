using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BlastLab.Application;
using BlastLab.Core;
using BlastLab.Domain;
using BlastLab.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BlastLab.Tests.PlayMode
{
    /// <summary>UI kit in the real scenes: window transitions, back button, catalog highlight, UI hit test, build panel icons.</summary>
    public class UiKitPlayModeTests
    {
        private const float TimeoutSeconds = 10f;
        private const float TransitionBudget = 0.25f;

        private Keyboard keyboard;
        private InputSettings.EditorInputBehaviorInPlayMode previousBehavior;
        private bool behaviorChanged;
        private InputSettings.BackgroundBehavior previousBackground;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            if (keyboard != null)
            {
                InputSystem.RemoveDevice(keyboard);
                keyboard = null;
            }
            if (behaviorChanged)
            {
                InputSystem.settings.editorInputBehaviorInPlayMode = previousBehavior;
                InputSystem.settings.backgroundBehavior = previousBackground;
                behaviorChanged = false;
            }
            foreach (var name in new[] { "Sandbox", "MainMenu" })
            {
                if (SceneManager.GetSceneByName(name).isLoaded)
                    yield return SceneManager.UnloadSceneAsync(name);
            }
        }

        // ---- Version label ----

        [UnityTest, Timeout(30000)]
        public IEnumerator MainMenu_ShowsTheAppVersion()
        {
            yield return LoadMenu();
            var label = UnityEngine.Object.FindAnyObjectByType<VersionLabelView>();
            Assert.IsNotNull(label, "version caption in the main menu");
            Assert.IsTrue(label.gameObject.activeInHierarchy);
            Assert.AreEqual("v" + UnityEngine.Application.version, label.GetComponent<Text>().text);
        }

        // ---- Settings window ----

        [UnityTest, Timeout(30000)]
        public IEnumerator Settings_OpenAndClose_AnimatesAndRespondsAtOnce()
        {
            yield return LoadMenu();
            var settings = UnityEngine.Object.FindAnyObjectByType<SettingsPanelView>();
            var transition = WindowOf(settings);
            var group = transition.GetComponent<CanvasGroup>();

            yield return RunOpenClose(settings.Open, settings.Close, () => settings.IsOpen, transition, group);
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator Settings_OpenAndClose_WorksWhileTimeIsPaused()
        {
            yield return LoadMenu();
            var settings = UnityEngine.Object.FindAnyObjectByType<SettingsPanelView>();
            var transition = WindowOf(settings);
            var group = transition.GetComponent<CanvasGroup>();

            Time.timeScale = 0f;
            yield return RunOpenClose(settings.Open, settings.Close, () => settings.IsOpen, transition, group);
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator Settings_EscapeClosesWindowBeforeAnythingElse()
        {
            yield return LoadMenu();
            var settings = UnityEngine.Object.FindAnyObjectByType<SettingsPanelView>();
            var transition = WindowOf(settings);
            AddKeyboard();

            settings.Open();
            yield return WaitUnscaled(TransitionBudget);
            Assert.IsTrue(settings.IsOpen);

            yield return PressEscape();
            Assert.IsFalse(settings.IsOpen, "Escape closes the Settings window.");
            Assert.IsFalse(transition.GetComponent<CanvasGroup>().blocksRaycasts);
            yield return WaitUnscaled(TransitionBudget);
            Assert.IsFalse(transition.gameObject.activeSelf);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Sandbox_EscapeClosesSavesWindowBeforeLeaving()
        {
            yield return LoadMenu();
            var flow = UnityEngine.Object.FindAnyObjectByType<GameBootstrapper>().Flow;
            Assert.IsTrue(flow.TryEnterSandbox());
            yield return WaitFor(() => flow.States.Current == GameState.Sandbox && SceneManager.GetSceneByName("Sandbox").isLoaded);
            yield return null;

            var saveLoad = UnityEngine.Object.FindAnyObjectByType<SaveLoadPanelView>();
            Assert.IsNotNull(saveLoad);
            Assert.AreEqual(SandboxMode.Build, UnityEngine.Object.FindAnyObjectByType<SandboxBootstrapper>().Builder.Mode);
            AddKeyboard();

            saveLoad.Open();
            yield return WaitUnscaled(TransitionBudget);
            Assert.IsTrue(saveLoad.IsOpen);

            yield return PressEscape();
            Assert.IsFalse(saveLoad.IsOpen, "Escape closes the Saves window.");
            Assert.AreEqual(GameState.Sandbox, flow.States.Current, "The first Escape does not leave the Sandbox.");
            Assert.IsFalse(flow.IsBusy, "No scene unload was started.");

            yield return WaitUnscaled(TransitionBudget);
            yield return PressEscape();
            yield return WaitFor(() => flow.States.Current == GameState.MainMenu);
            Assert.IsFalse(SceneManager.GetSceneByName("Sandbox").isLoaded, "The second Escape returns to the menu.");
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator MainMenu_HasFullScreenBackgroundSlot()
        {
            yield return LoadMenu();
            var shell = UnityEngine.Object.FindAnyObjectByType<ShellView>();
            var menuScreen = (GameObject)Field(shell, "menuScreen");
            Assert.IsTrue(menuScreen.activeInHierarchy, "Menu screen is visible at start.");

            RectTransform background = null;
            foreach (var rect in menuScreen.GetComponentsInChildren<RectTransform>(true))
                if (rect.name == "Background") { background = rect; break; }
            Assert.IsNotNull(background, "MenuScreen has a Background object.");
            Assert.AreEqual(Vector2.zero, background.anchorMin, "Background stretches over the whole screen.");
            Assert.AreEqual(Vector2.one, background.anchorMax);
            var graphic = background.GetComponent<Graphic>();
            Assert.IsNotNull(graphic, "Background has an Image/RawImage slot.");
            Assert.IsFalse(graphic.raycastTarget, "Decorative background does not catch taps.");
        }

        // ---- GC ----

        [UnityTest, Timeout(30000)]
        public IEnumerator ScreenTransition_ShowHide_DoesNotAllocate()
        {
            yield return LoadMenu();
            var settings = UnityEngine.Object.FindAnyObjectByType<SettingsPanelView>();
            var transition = WindowOf(settings);

            // Warm-up: the first pass may touch lazy caches (text meshes, canvas batches).
            for (var i = 0; i < 2; i++)
            {
                transition.Show();
                yield return WaitUnscaled(TransitionBudget);
                transition.Hide();
                yield return WaitUnscaled(TransitionBudget);
            }

            // Baseline: frames without any animation.
            var idle = 0L;
            yield return null;
            for (var i = 0; i < 10; i++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                yield return null;
                idle += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            var animated = 0L;
            var frames = 0;
            transition.Show();
            var end = Time.realtimeSinceStartup + TransitionBudget;
            while (Time.realtimeSinceStartup < end)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                yield return null;
                animated += GC.GetAllocatedBytesForCurrentThread() - before;
                frames++;
            }
            transition.Hide();
            end = Time.realtimeSinceStartup + TransitionBudget;
            while (Time.realtimeSinceStartup < end)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                yield return null;
                animated += GC.GetAllocatedBytesForCurrentThread() - before;
                frames++;
            }

            Debug.Log($"GC: idle {idle} B over 10 frames, animated {animated} B over {frames} frames");
            Assert.LessOrEqual(animated, idle, $"Show/Hide must not allocate beyond the idle baseline ({idle} B): got {animated} B over {frames} frames.");
        }

        // ---- Sandbox: catalog, hit test, build panel ----

        [UnityTest, Timeout(30000)]
        public IEnumerator Catalog_SelectingItem_HighlightsOnlyThatButton()
        {
            yield return LoadSandbox();
            var buttons = UnityEngine.Object.FindObjectsByType<CatalogButtonView>(FindObjectsSortMode.None);
            Assert.GreaterOrEqual(buttons.Length, 2);
            var first = buttons[0];
            var second = buttons[1];

            foreach (var button in buttons) Assert.IsFalse(button.IsSelected, "Nothing is selected at start.");

            first.GetComponent<Button>().onClick.Invoke();
            yield return null;
            foreach (var button in buttons) Assert.AreEqual(button == first, button.IsSelected, button.name);
            var outline = first.GetComponent<ThemedButton>().Outline;
            Assert.IsNotNull(outline, "Catalog button has an outline.");
            Assert.IsTrue(outline.gameObject.activeInHierarchy, "Outline is visible on the selected button.");
            Assert.IsFalse(second.GetComponent<ThemedButton>().Outline.gameObject.activeSelf, "Outline is hidden on the others.");

            second.GetComponent<Button>().onClick.Invoke();
            yield return null;
            foreach (var button in buttons) Assert.AreEqual(button == second, button.IsSelected, button.name);
            Assert.IsFalse(first.GetComponent<ThemedButton>().Outline.gameObject.activeSelf);
            Assert.IsTrue(second.GetComponent<ThemedButton>().Outline.gameObject.activeInHierarchy);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator UiHitTest_GapInCatalogPanel_IsUi_And3DAreaIsNot()
        {
            yield return LoadMenu();
            var flow = UnityEngine.Object.FindAnyObjectByType<GameBootstrapper>().Flow;
            Assert.IsTrue(flow.TryEnterSandbox());
            yield return WaitFor(() => flow.States.Current == GameState.Sandbox && SceneManager.GetSceneByName("Sandbox").isLoaded);
            yield return null;
            yield return null;
            yield return null;

            var panelView = UnityEngine.Object.FindAnyObjectByType<BuildPanelView>();
            var catalogPanel = (GameObject)Field(panelView, "catalogPanel");
            Assert.IsTrue(catalogPanel.activeInHierarchy);
            var rect = (RectTransform)catalogPanel.transform;
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var min = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            var max = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);

            var tester = new UiHitTester();
            var eventSystem = EventSystem.current;
            Assert.IsNotNull(eventSystem, "EventSystem of the MainMenu scene.");
            var results = new List<RaycastResult>();
            var gap = default(Vector2);
            var found = false;
            for (var ix = 1; ix < 20 && !found; ix++)
            for (var iy = 1; iy < 12 && !found; iy++)
            {
                var point = new Vector2(Mathf.Lerp(min.x, max.x, ix / 20f), Mathf.Lerp(min.y, max.y, iy / 12f));
                results.Clear();
                eventSystem.RaycastAll(new PointerEventData(eventSystem) { position = point }, results);
                if (results.Count == 0) continue;
                if (results[0].gameObject.GetComponentInParent<Selectable>() != null) continue;
                gap = point;
                found = true;
            }
            Assert.IsTrue(found, "Found a spot on the catalog panel that is not a button.");
            Assert.IsTrue(tester.IsOverUi(gap), $"Gap on the catalog panel at {gap} counts as UI.");

            // Screen centre: the 3D field. Search a few points to be independent of layout.
            var free = false;
            foreach (var fx in new[] { 0.5f, 0.45f, 0.55f })
            foreach (var fy in new[] { 0.55f, 0.6f, 0.5f })
            {
                if (!tester.IsOverUi(new Vector2(Screen.width * fx, Screen.height * fy))) free = true;
            }
            Assert.IsTrue(free, "The middle of the screen (3D area) is not UI.");
            Assert.IsFalse(tester.IsOverUi(new Vector2(Screen.width * 0.5f, Screen.height * 0.55f)), "Centre of the 3D area is not UI.");
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator BuildPanel_ModeSlowPause_SwapIconsAndSelection()
        {
            yield return LoadSandbox();
            var bootstrapper = UnityEngine.Object.FindAnyObjectByType<SandboxBootstrapper>();
            var panel = UnityEngine.Object.FindAnyObjectByType<BuildPanelView>();
            var builder = bootstrapper.Builder;
            var time = bootstrapper.TimeControl;
            var mode = (ThemedButton)Field(panel, "modeThemed");
            var slow = (ThemedButton)Field(panel, "slowThemed");
            var pause = (ThemedButton)Field(panel, "pauseThemed");
            Assert.IsNotNull(mode);
            Assert.IsNotNull(slow);
            Assert.IsNotNull(pause);

            Assert.AreEqual(UiIcon.Launch, mode.Icon, "In Build the mode button offers Launch.");

            builder.SetMode(SandboxMode.Launch);
            yield return null;
            Assert.AreEqual(UiIcon.Build, mode.Icon, "In Launch the mode button offers Build.");
            Assert.AreEqual(UiIcon.Pause, pause.Icon);
            Assert.IsFalse(slow.IsSelected);

            slow.Button.onClick.Invoke();
            yield return null;
            Assert.IsTrue(time.IsSlow);
            Assert.IsTrue(slow.IsSelected, "Slow button looks selected while slow motion is on.");
            slow.Button.onClick.Invoke();
            yield return null;
            Assert.IsFalse(slow.IsSelected);

            pause.Button.onClick.Invoke();
            yield return null;
            Assert.IsTrue(time.IsPaused);
            Assert.AreEqual(UiIcon.Play, pause.Icon, "Paused shows Play.");
            pause.Button.onClick.Invoke();
            yield return null;
            Assert.AreEqual(UiIcon.Pause, pause.Icon);

            builder.SetMode(SandboxMode.Build);
            yield return null;
            Assert.AreEqual(UiIcon.Launch, mode.Icon);
        }

        // ---- helpers ----

        private static IEnumerator RunOpenClose(Action open, Action close, Func<bool> isOpen, ScreenTransition transition, CanvasGroup group)
        {
            Assert.IsFalse(isOpen(), "Window starts closed.");
            open();
            Assert.IsTrue(isOpen(), "IsOpen is true at once after Open.");
            Assert.IsTrue(group.blocksRaycasts);
            var start = Time.realtimeSinceStartup;
            yield return WaitFor(() => group.alpha >= 0.999f);
            Assert.LessOrEqual(Time.realtimeSinceStartup - start, TransitionBudget + 0.1f, "Fully visible within the budget.");
            Assert.IsTrue(transition.gameObject.activeInHierarchy);

            close();
            Assert.IsFalse(isOpen(), "IsOpen is false at once after Close.");
            Assert.IsFalse(group.blocksRaycasts, "Closing stops catching taps at once.");
            Assert.IsFalse(group.interactable);
            start = Time.realtimeSinceStartup;
            yield return WaitFor(() => !transition.gameObject.activeSelf);
            Assert.LessOrEqual(Time.realtimeSinceStartup - start, TransitionBudget + 0.1f, "Deactivated within the budget.");
        }

        private static ScreenTransition WindowOf(SettingsPanelView settings)
        {
            var transition = (ScreenTransition)Field(settings, "windowTransition");
            Assert.IsNotNull(transition, "Settings window has a ScreenTransition.");
            return transition;
        }

        private static object Field(object target, string name)
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(field, $"{target.GetType().Name}.{name} exists.");
            return field.GetValue(target);
        }

        private void AddKeyboard()
        {
            previousBackground = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            previousBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            behaviorChanged = true;
            keyboard = InputSystem.AddDevice<Keyboard>();
        }

        private IEnumerator PressEscape()
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private static IEnumerator LoadMenu()
        {
            // Additive: Single would unload the Test Runner's own scene.
            yield return SceneManager.LoadSceneAsync("MainMenu", LoadSceneMode.Additive);
            // Test code only: runtime code never searches for objects.
            Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType<GameBootstrapper>(), "GameBootstrapper not found in MainMenu.");
            yield return WaitUnscaled(TransitionBudget + 0.1f); // the menu screen fades in
        }

        private static IEnumerator LoadSandbox()
        {
            yield return SceneManager.LoadSceneAsync("Sandbox", LoadSceneMode.Additive);
            yield return null;
            Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType<SandboxBootstrapper>(), "SandboxBootstrapper not found.");
        }

        private static IEnumerator WaitUnscaled(float seconds)
        {
            var end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        private static IEnumerator WaitFor(Func<bool> condition)
        {
            var deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Condition not met within {TimeoutSeconds} s.");
                yield return null;
            }
        }
    }
}
