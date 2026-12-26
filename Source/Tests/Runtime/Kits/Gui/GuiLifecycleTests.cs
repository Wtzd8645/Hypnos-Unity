using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiLifecycleTests : GuiFixture
    {
        private static readonly string[] OpeningPhases = { "initialize", "parameters", "show" };
        private static readonly string[] CreationPhases = { "initialize", "parameters" };

        [TearDown]
        public void ClearObserver()
        {
            ScreenProbe.notify = null;
            WindowProbe.notify = null;
        }

        [UnityTest]
        public IEnumerator OwnerCloseDuringCreationCancelsBothSharedWindowRequests(
            [ValueSource(nameof(CreationPhases))] string phase)
        {
            Prefab<WindowPanel>("panel");
            ControlledLoader loader = new();
            StartGui(loader);
            WindowPanel owner = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            using CancellationTokenSource token = new();
            WindowProbe.notify = (_, stage) =>
            {
                if (stage == phase && !token.IsCancellationRequested)
                {
                    owner.CloseAsync().Forget();
                    token.Cancel();
                }
            };
            UniTask<GuiResult<WindowProbe>> first = Gui.OpenWindowAsync<WindowProbe>(owner);
            UniTask<GuiResult<WindowProbe>> second = Gui.OpenWindowAsync<WindowProbe>(owner, cancellationToken: token.Token);
            Assert.AreEqual(1, loader.Loads.Count);
            loader.Loads[0].Succeed(Prefab<WindowProbe>());
            yield return Until(() => !owner && first.Status.IsCompleted() && second.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, second.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, first.GetAwaiter().GetResult().Status);
            Assert.IsEmpty(Instances<GuiInterface>());
            Assert.IsNull(Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator CancelingLatestRequestDuringCreationKeepsTheOwnedWindowInFront(
            [ValueSource(nameof(CreationPhases))] string phase)
        {
            Mouse mouse = AddDevice<Mouse>();
            ControlledLoader loader = new();
            Prefab<WindowSettings>("settings");
            StartGui(loader);
            WindowSettings existing = Success(Gui.OpenWindowAsync<WindowSettings, int>(Gui, 1));
            using CancellationTokenSource token = new();
            UniTask<GuiResult<WindowSettings>> child = default;
            WindowProbe.notify = (window, stage) =>
            {
                if (stage == phase && !token.IsCancellationRequested)
                {
                    child = Gui.OpenWindowAsync<WindowSettings, int>(window, 2);
                    token.Cancel();
                }
            };
            UniTask<GuiResult<WindowProbe>> first = Gui.OpenWindowAsync<WindowProbe>(Gui);
            UniTask<GuiResult<WindowProbe>> second = Gui.OpenWindowAsync<WindowProbe>(Gui, cancellationToken: token.Token);
            Assert.AreEqual(1, loader.Loads.Count);
            loader.Loads[0].Succeed(Prefab<WindowProbe>());
            Assert.AreEqual(GuiStatus.Canceled, second.GetAwaiter().GetResult().Status);
            WindowProbe owner = Success(first);
            Assert.AreSame(existing, Success(child));
            Assert.Greater(existing.GetComponent<Canvas>().sortingOrder, owner.GetComponent<Canvas>().sortingOrder);
            Assert.AreSame(owner, Gui.FocusedInterface);
            yield return Click(mouse);
            Assert.AreSame(existing, Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator OpeningFaultReachesAllWaitersClosesOnceAndRestoresPreviousScreen(
            [ValueSource(nameof(OpeningPhases))] string phase)
        {
            Prefab<ScreenHome>("home");
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            ScreenHome home = Success(Gui.OpenScreenAsync<ScreenHome, int>(1));
            ScreenProbe probe = Prefab<ScreenProbe>();
            List<string> calls = new();
            Exception fault = new InvalidOperationException(phase);
            ScreenProbe.notify += (view, stage) =>
            {
                calls.Add(stage);
                if (phase == stage)
                {
                    throw fault;
                }
            };
            UniTask<GuiResult<ScreenProbe>> a = Gui.OpenScreenAsync<ScreenProbe, int>(1);
            UniTask<GuiResult<ScreenProbe>> b = Gui.OpenScreenAsync<ScreenProbe, int>(2);
            loader.Loads[0].Succeed(probe);
            yield return Until(() => a.Status.IsCompleted() && b.Status.IsCompleted());
            Assert.IsEmpty(Instances<ScreenProbe>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.AreSame(fault, Assert.Throws<InvalidOperationException>(() => a.GetAwaiter().GetResult()));
            Assert.AreSame(fault, Assert.Throws<InvalidOperationException>(() => b.GetAwaiter().GetResult()));
            Assert.AreEqual(1, calls.FindAll(stage => stage == "close").Count);
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);
            Assert.AreSame(home, Success(Gui.OpenScreenAsync<ScreenHome, int>(2)));
        }

        [UnityTest]
        public IEnumerator CancellationDuringInitializationNeverShowsTheInstance()
        {
            ScreenProbe template = Prefab<ScreenProbe>("probe");
            template.gameObject.AddComponent<Canvas>();
            StartGui();
            using CancellationTokenSource token = new();
            List<string> calls = new();
            ScreenProbe.notify = (view, stage) =>
            {
                calls.Add(stage);
                if (stage == "initialize")
                {
                    token.Cancel();
                }
            };
            GuiResult<ScreenProbe> result = Gui.OpenScreenAsync<ScreenProbe, int>(1, token.Token).GetAwaiter().GetResult();
            Assert.AreEqual(GuiStatus.Canceled, result.Status);
            CollectionAssert.DoesNotContain(calls, "show");
            Assert.AreEqual(1, calls.FindAll(stage => stage == "close").Count);
            yield return null;
            Assert.IsEmpty(Instances<ScreenProbe>());
        }

        [UnityTest]
        public IEnumerator CancelingLatestSharedRequestInsideInitializationKeepsEarlierRequest()
        {
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            using CancellationTokenSource token = new();
            List<string> calls = new();
            ScreenProbe.notify = (view, stage) =>
            {
                calls.Add(stage);
                if (stage == "initialize")
                {
                    token.Cancel();
                }
            };
            UniTask<GuiResult<ScreenProbe>> first = Gui.OpenScreenAsync<ScreenProbe, int>(1);
            UniTask<GuiResult<ScreenProbe>> second = Gui.OpenScreenAsync<ScreenProbe, int>(2, token.Token);
            loader.Loads[0].Succeed(Prefab<ScreenProbe>());
            yield return Until(() => first.Status.IsCompleted() && second.Status.IsCompleted());
            Assert.IsTrue(Success(first).GetComponent<Canvas>().enabled);
            Assert.AreEqual(GuiStatus.Canceled, second.GetAwaiter().GetResult().Status);
            CollectionAssert.AreEqual(new[] { "initialize", "parameters", "show" }, calls);
        }

        [Test]
        public void FirstActivationAndInitializationSeeDisabledCanvasAndValidGui()
        {
            ScreenProbe template = Prefab<ScreenProbe>("probe");
            template.gameObject.AddComponent<Canvas>();
            StartGui();
            ScreenProbe probe = Success(Gui.OpenScreenAsync<ScreenProbe, int>(1));
            Assert.IsTrue(probe.WasPrepared);
            Assert.IsTrue(probe.GetComponent<Canvas>().overrideSorting);
        }

        [UnityTest]
        public IEnumerator LaterNotificationFaultsAreLoggedAndDoNotPreventCloseOrRestore()
        {
            Prefab<ScreenHome>("home");
            Prefab<ScreenPage>("page");
            Prefab<ScreenProbe>("probe");
            StartGui();
            ScreenHome home = Success(Gui.OpenScreenAsync<ScreenHome, int>(1));
            ScreenProbe probe = Success(Gui.OpenScreenAsync<ScreenProbe, int>(2));
            ScreenProbe.notify = (view, stage) =>
            {
                if (stage == "hide" || stage == "close")
                {
                    throw new InvalidOperationException("fault in " + stage);
                }
            };
            LogAssert.Expect(LogType.Error, new Regex("fault in hide"));
            LogAssert.Expect(LogType.Error, new Regex("fault in close"));
            UniTask<GuiResult<ScreenPage>> opening = Gui.OpenScreenAsync<ScreenPage, int>(3);
            yield return Until(() => opening.Status.IsCompleted());
            UniTask close = Success(opening).CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(probe == null);
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);

            Success(Gui.OpenScreenAsync<ScreenProbe, int>(4));
            ScreenProbe.notify = (view, stage) =>
            {
                if (stage == "parameters")
                {
                    throw new InvalidOperationException("fault updating");
                }
            };
            LogAssert.Expect(LogType.Error, new Regex("fault updating"));
            UniTask<GuiResult<ScreenProbe>> again = Gui.OpenScreenAsync<ScreenProbe, int>(5);
            yield return Until(() => again.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, again.GetAwaiter().GetResult().Status);
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator RequestsFromEveryNotificationRunAfterTheStepAndDisposeIsRejected()
        {
            Prefab<ScreenProbe>("probe");
            Prefab<ScreenPage>("page");
            Prefab<HudMeter>("meter");
            StartGui();
            List<string> calls = new();
            List<UniTask<GuiResult<HudMeter>>> opens = new();
            List<UniTask> closes = new();
            int rejected = 0;
            bool hasChangedDuringCall = false;
            ScreenProbe.notify = (view, stage) =>
            {
                calls.Add(stage);
                bool wasVisible = view.GetComponent<Canvas>().enabled;
                try
                {
                    Gui.Dispose();
                }
                catch (InvalidOperationException)
                {
                    ++rejected;
                }
                HudMeter previous = Array.Find(Instances<HudMeter>(), item => item.GetComponent<Canvas>().enabled);
                closes.Add(previous.CloseAsync());
                opens.Add(Gui.OpenHudAsync<HudMeter, int>(Gui, calls.Count));
                hasChangedDuringCall |= !previous.GetComponent<Canvas>().enabled || wasVisible != view.GetComponent<Canvas>().enabled;
            };
            Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 0));
            ScreenProbe probe = Success(Gui.OpenScreenAsync<ScreenProbe, int>(1));
            ScreenPage page = Success(Gui.OpenScreenAsync<ScreenPage, int>(2));
            UniTask back = page.CloseAsync();
            yield return Until(() => back.Status.IsCompleted());
            UniTask close = probe.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            CollectionAssert.AreEqual(new[] { "initialize", "parameters", "show", "hide", "show", "close" }, calls);
            Assert.AreEqual(6, rejected);
            Assert.IsFalse(hasChangedDuringCall);
            foreach (UniTask<GuiResult<HudMeter>> open in opens)
            {
                Assert.AreEqual(GuiStatus.Succeeded, open.GetAwaiter().GetResult().Status);
            }
            Assert.IsTrue(closes.TrueForAll(task => task.Status.IsCompleted()));
        }

        [UnityTest]
        public IEnumerator ButtonAndCompletionHandlersCanIssueOpenAndCloseExactlyOnce()
        {
            Mouse mouse = AddDevice<Mouse>();
            Button(Prefab<HudStatus>("status"));
            Prefab<DialogPrompt>("prompt");
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            HudStatus hud = Success(Gui.OpenHudAsync<HudStatus, int>(Gui, 0));
            int presses = 0;
            int completions = 0;
            UniTask meterClose = default;
            UniTask hudClose = default;
            UniTask<GuiResult<DialogPrompt>> dialog = default;
            async UniTask OnOpened(UniTask<GuiResult<HudMeter>> opening)
            {
                GuiResult<HudMeter> result = await opening;
                ++completions;
                meterClose = result.Value.CloseAsync();
                dialog = Gui.OpenDialogAsync<DialogPrompt, int>(Gui);
            }
            hud.GetComponentInChildren<UnityEngine.UI.Button>().onClick.AddListener(() =>
            {
                ++presses;
                hudClose = hud.CloseAsync();
                OnOpened(Gui.OpenHudAsync<HudMeter, int>(Gui, 1)).Forget();
            });
            yield return Click(mouse);
            Assert.AreEqual(1, presses);
            loader.Loads[0].Succeed(Prefab<HudMeter>());
            yield return Until(() => meterClose.Status.IsCompleted() && hudClose.Status.IsCompleted());
            Assert.AreEqual(1, completions);
            Assert.IsTrue(Success(dialog).GetComponent<Canvas>().enabled);
            Assert.IsEmpty(Instances<HudMeter>());
            Assert.IsEmpty(Instances<HudStatus>());
        }

        [Test]
        public void ChoiceQueuedBeforeShutdownReachesBothWaits()
        {
            Prefab<DialogPrompt>("prompt");
            ControlledLoader loader = new();
            StartGui(loader);
            UniTask<GuiResult<int>> combined = Gui.OpenAndWaitAsync<DialogPrompt, int>(Gui);
            DialogPrompt dialog = (DialogPrompt)Gui.FocusedInterface;
            UniTask<GuiResult<int>> separate = dialog.WaitAsync();
            ShutdownOnPopupOpen(loader, () => dialog.Submit(5));
            Assert.AreEqual(5, Success(combined));
            Assert.AreEqual(5, Success(separate));
        }

        [Test]
        public void NormalCloseQueuedBeforeShutdownSucceedsForBothWaits()
        {
            Prefab<WindowGuide>("guide");
            ControlledLoader loader = new();
            StartGui(loader);
            WindowGuide window = Success(Gui.OpenWindowAsync<WindowGuide>(Gui));
            UniTask<GuiResult> first = window.WaitForCloseAsync();
            UniTask<GuiResult> second = window.WaitForCloseAsync();
            ShutdownOnPopupOpen(loader, window.Finish);
            Assert.AreEqual(GuiStatus.Succeeded, first.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Succeeded, second.GetAwaiter().GetResult().Status);
        }

        private void ShutdownOnPopupOpen(ControlledLoader loader, Action onShow)
        {
            async UniTask OpenAndShutdownAsync()
            {
                GuiResult<PopupCallback> result = await Gui.OpenPopupAsync<PopupCallback, Action>(Gui, onShow, default);
                Assert.AreEqual(GuiStatus.Succeeded, result.Status);
                Gui.Dispose();
            }

            // Subscribe before the popup opens so shutdown runs before work queued by OnShow.
            UniTask shutdown = OpenAndShutdownAsync();
            loader.Loads[0].Succeed(Prefab<PopupCallback>());
            shutdown.GetAwaiter().GetResult();
        }

        [Test]
        public void ShutdownFromCompletionSettlesOtherRequestsBeforeReturning()
        {
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            UniTask<GuiResult<ScreenMap>> pending = Gui.OpenScreenAsync<ScreenMap, int>(0);
            UniTask<GuiResult<HudMeter>> opening = Gui.OpenHudAsync<HudMeter, int>(Gui, 0);
            bool hasSettled = false;
            async UniTask ShutdownAsync()
            {
                GuiResult<HudMeter> result = await opening;
                Gui.Dispose();
                hasSettled = pending.Status.IsCompleted() && result.Value == null && loader.Loads[1].Releases == 1;
            }
            UniTask shutdown = ShutdownAsync();
            loader.Loads[1].Succeed(Prefab<HudMeter>());
            shutdown.GetAwaiter().GetResult();
            loader.Loads[0].Cancel();
            Assert.IsTrue(hasSettled);
            Assert.AreEqual(GuiStatus.Canceled, pending.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator UnloadingCreationScenePreservesInterfacesAndShutdownSurvivesDestroyedRoot()
        {
            Scene initial = SceneManager.GetActiveScene();
            Scene temporary = SceneManager.CreateScene("GuiLifetime");
            SceneManager.SetActiveScene(temporary);
            Transform root;
            DialogPrompt prompt;
            try
            {
                StartGui(new DirectGuiContentLoader(new[]
                {
                    new GuiContentReference { id = "prompt", prefab = Prefab<DialogPrompt>() }
                }));
                prompt = Success(Gui.OpenDialogAsync<DialogPrompt, int>(Gui));
                root = prompt.transform.root;
            }
            finally
            {
                SceneManager.SetActiveScene(initial);
                SceneManager.UnloadSceneAsync(temporary);
            }
            yield return Until(() => !temporary.isLoaded);
            Assert.IsTrue(prompt.GetComponent<Canvas>().enabled);
            UniTask<GuiResult<int>> waiting = prompt.WaitAsync();
            Object.Destroy(root.gameObject);
            yield return Until(() => !root);
            Gui.Dispose();
            Assert.AreEqual(GuiStatus.Canceled, waiting.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator ShutdownSettlesEveryPhaseAndReleasesLateContentOnce()
        {
            Prefab<ScreenHome>("home");
            Prefab<ScreenPage>("page");
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            ScreenHome hidden = Success(Gui.OpenScreenAsync<ScreenHome, int>(1));
            ScreenPage page = Success(Gui.OpenScreenAsync<ScreenPage, int>(2));
            Assert.IsFalse(hidden.GetComponent<Canvas>().enabled);
            UniTask<GuiResult<DialogPrompt>> dialog = Gui.OpenDialogAsync<DialogPrompt, int>(page);
            loader.Loads[0].Succeed(Prefab<DialogPrompt>());
            UniTask<GuiResult<int>> choice = Success(dialog).WaitAsync();
            UniTask<GuiResult<HudMeter>> exiting = Gui.OpenHudAsync<HudMeter, int>(Gui, 1);
            HudMeter template = Prefab<HudMeter>();
            ControlledTransition transition = template.gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldExit = true;
            loader.Loads[1].Succeed(template);
            yield return Until(() => exiting.Status.IsCompleted());
            transition.shouldHoldEntrance = true;
            UniTask<GuiResult<HudMeter>> entering = Gui.OpenHudAsync<HudMeter, int>(Gui, 2);
            HudMeter leaving = Success(exiting);
            UniTask close = leaving.CloseAsync();
            Assert.IsTrue(leaving.GetComponent<ControlledTransition>().IsExiting);
            UniTask<GuiResult<ScreenMap>> loading = Gui.OpenScreenAsync<ScreenMap, int>(1);
            UniTask<GuiResult<ScreenHome>> queued = Gui.OpenScreenAsync<ScreenHome, int>(3);
            Assert.IsFalse(entering.Status.IsCompleted());
            Assert.IsFalse(close.Status.IsCompleted());
            Gui.Dispose();
            Gui.Dispose();
            Assert.AreEqual(GuiStatus.Canceled, choice.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, entering.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, loading.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, queued.GetAwaiter().GetResult().Status);
            Assert.AreEqual(UniTaskStatus.Succeeded, close.Status);
            Assert.IsTrue(leaving == null);
            Assert.IsTrue(loader.Loads[2].Token.IsCancellationRequested);
            loader.Loads[2].Succeed(Prefab<ScreenMap>());
            foreach (ControlledLoader.Load load in loader.Loads)
            {
                Assert.AreEqual(1, load.Releases);
            }
            yield return null;
            Assert.IsEmpty(Instances<GuiInterface>());
            Assert.IsEmpty(Instances<Canvas>());
        }
    }

    [GuiContent("windowProbe")]
    public sealed class WindowProbe : WindowBase
    {
        public static Action<WindowProbe, string> notify;

        protected override void OnInitialize() => notify?.Invoke(this, "initialize");
        protected override void OnParameters(ValueTuple parameter) => notify?.Invoke(this, "parameters");
    }

    [GuiContent("probe")]
    public sealed class ScreenProbe : ScreenBase<int>
    {
        public static Action<ScreenProbe, string> notify;

        public bool WasPrepared { get; private set; }

        private void Awake() => WasPrepared = TryGetComponent(out Canvas canvas) && !canvas.enabled && Gui != null;

        protected override void OnInitialize() => notify?.Invoke(this, "initialize");
        protected override void OnParameters(int parameter) => notify?.Invoke(this, "parameters");
        protected override void OnShow() => notify?.Invoke(this, "show");
        protected override void OnHide() => notify?.Invoke(this, "hide");
        protected override void OnClose() => notify?.Invoke(this, "close");
    }
}
