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
            ProbeScreen.notify = null;
            ProbeWindow.notify = null;
        }

        [UnityTest]
        public IEnumerator OwnerCloseDuringCreationCancelsBothSharedWindowRequests(
            [ValueSource(nameof(CreationPhases))] string phase)
        {
            Prefab<PanelWindow>("panel");
            ControlledLoader loader = new();
            StartGui(loader);
            PanelWindow owner = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            using CancellationTokenSource token = new();
            ProbeWindow.notify = (_, stage) =>
            {
                if (stage == phase && !token.IsCancellationRequested)
                {
                    owner.CloseAsync().Forget();
                    token.Cancel();
                }
            };
            UniTask<GuiResult<ProbeWindow>> first = Gui.OpenWindowAsync<ProbeWindow>(owner);
            UniTask<GuiResult<ProbeWindow>> second = Gui.OpenWindowAsync<ProbeWindow>(owner, cancellationToken: token.Token);
            Assert.AreEqual(1, loader.Loads.Count);
            loader.Loads[0].Succeed(Prefab<ProbeWindow>());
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
            Prefab<SettingsWindow>("settings");
            StartGui(loader);
            SettingsWindow existing = Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 1));
            using CancellationTokenSource token = new();
            UniTask<GuiResult<SettingsWindow>> child = default;
            ProbeWindow.notify = (window, stage) =>
            {
                if (stage == phase && !token.IsCancellationRequested)
                {
                    child = Gui.OpenWindowAsync<SettingsWindow, int>(window, 2);
                    token.Cancel();
                }
            };
            UniTask<GuiResult<ProbeWindow>> first = Gui.OpenWindowAsync<ProbeWindow>(Gui);
            UniTask<GuiResult<ProbeWindow>> second = Gui.OpenWindowAsync<ProbeWindow>(Gui, cancellationToken: token.Token);
            Assert.AreEqual(1, loader.Loads.Count);
            loader.Loads[0].Succeed(Prefab<ProbeWindow>());
            Assert.AreEqual(GuiStatus.Canceled, second.GetAwaiter().GetResult().Status);
            ProbeWindow owner = Success(first);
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
            Prefab<HomeScreen>("home");
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            HomeScreen home = Success(Gui.OpenScreenAsync<HomeScreen, int>(1));
            ProbeScreen probe = Prefab<ProbeScreen>();
            List<string> calls = new();
            Exception fault = new InvalidOperationException(phase);
            ProbeScreen.notify += (view, stage) =>
            {
                calls.Add(stage);
                if (phase == stage)
                {
                    throw fault;
                }
            };
            UniTask<GuiResult<ProbeScreen>> a = Gui.OpenScreenAsync<ProbeScreen, int>(1);
            UniTask<GuiResult<ProbeScreen>> b = Gui.OpenScreenAsync<ProbeScreen, int>(2);
            loader.Loads[0].Succeed(probe);
            yield return Until(() => a.Status.IsCompleted() && b.Status.IsCompleted());
            Assert.IsEmpty(Instances<ProbeScreen>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.AreSame(fault, Assert.Throws<InvalidOperationException>(() => a.GetAwaiter().GetResult()));
            Assert.AreSame(fault, Assert.Throws<InvalidOperationException>(() => b.GetAwaiter().GetResult()));
            Assert.AreEqual(1, calls.FindAll(stage => stage == "close").Count);
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);
            Assert.AreSame(home, Success(Gui.OpenScreenAsync<HomeScreen, int>(2)));
        }

        [UnityTest]
        public IEnumerator CancellationDuringInitializationNeverShowsTheInstance()
        {
            ProbeScreen template = Prefab<ProbeScreen>("probe");
            template.gameObject.AddComponent<Canvas>();
            StartGui();
            using CancellationTokenSource token = new();
            List<string> calls = new();
            ProbeScreen.notify = (view, stage) =>
            {
                calls.Add(stage);
                if (stage == "initialize")
                {
                    token.Cancel();
                }
            };
            GuiResult<ProbeScreen> result = Gui.OpenScreenAsync<ProbeScreen, int>(1, token.Token).GetAwaiter().GetResult();
            Assert.AreEqual(GuiStatus.Canceled, result.Status);
            CollectionAssert.DoesNotContain(calls, "show");
            Assert.AreEqual(1, calls.FindAll(stage => stage == "close").Count);
            yield return null;
            Assert.IsEmpty(Instances<ProbeScreen>());
        }

        [UnityTest]
        public IEnumerator CancelingLatestSharedRequestInsideInitializationKeepsEarlierRequest()
        {
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            using CancellationTokenSource token = new();
            List<string> calls = new();
            ProbeScreen.notify = (view, stage) =>
            {
                calls.Add(stage);
                if (stage == "initialize")
                {
                    token.Cancel();
                }
            };
            UniTask<GuiResult<ProbeScreen>> first = Gui.OpenScreenAsync<ProbeScreen, int>(1);
            UniTask<GuiResult<ProbeScreen>> second = Gui.OpenScreenAsync<ProbeScreen, int>(2, token.Token);
            loader.Loads[0].Succeed(Prefab<ProbeScreen>());
            yield return Until(() => first.Status.IsCompleted() && second.Status.IsCompleted());
            Assert.IsTrue(Success(first).GetComponent<Canvas>().enabled);
            Assert.AreEqual(GuiStatus.Canceled, second.GetAwaiter().GetResult().Status);
            CollectionAssert.AreEqual(new[] { "initialize", "parameters", "show" }, calls);
        }

        [Test]
        public void FirstActivationAndInitializationSeeDisabledCanvasAndValidGui()
        {
            ProbeScreen template = Prefab<ProbeScreen>("probe");
            template.gameObject.AddComponent<Canvas>();
            StartGui();
            ProbeScreen probe = Success(Gui.OpenScreenAsync<ProbeScreen, int>(1));
            Assert.IsTrue(probe.WasPrepared);
            Assert.IsTrue(probe.GetComponent<Canvas>().overrideSorting);
        }

        [UnityTest]
        public IEnumerator LaterNotificationFaultsAreLoggedAndDoNotPreventCloseOrRestore()
        {
            Prefab<HomeScreen>("home");
            Prefab<PageScreen>("page");
            Prefab<ProbeScreen>("probe");
            StartGui();
            HomeScreen home = Success(Gui.OpenScreenAsync<HomeScreen, int>(1));
            ProbeScreen probe = Success(Gui.OpenScreenAsync<ProbeScreen, int>(2));
            ProbeScreen.notify = (view, stage) =>
            {
                if (stage == "hide" || stage == "close")
                {
                    throw new InvalidOperationException("fault in " + stage);
                }
            };
            LogAssert.Expect(LogType.Error, new Regex("fault in hide"));
            LogAssert.Expect(LogType.Error, new Regex("fault in close"));
            UniTask<GuiResult<PageScreen>> opening = Gui.OpenScreenAsync<PageScreen, int>(3);
            yield return Until(() => opening.Status.IsCompleted());
            UniTask close = Success(opening).CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(probe == null);
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);

            Success(Gui.OpenScreenAsync<ProbeScreen, int>(4));
            ProbeScreen.notify = (view, stage) =>
            {
                if (stage == "parameters")
                {
                    throw new InvalidOperationException("fault updating");
                }
            };
            LogAssert.Expect(LogType.Error, new Regex("fault updating"));
            UniTask<GuiResult<ProbeScreen>> again = Gui.OpenScreenAsync<ProbeScreen, int>(5);
            yield return Until(() => again.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, again.GetAwaiter().GetResult().Status);
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator RequestsFromEveryNotificationRunAfterTheStepAndDisposeIsRejected()
        {
            Prefab<ProbeScreen>("probe");
            Prefab<PageScreen>("page");
            Prefab<MeterHud>("meter");
            StartGui();
            List<string> calls = new();
            List<UniTask<GuiResult<MeterHud>>> opens = new();
            List<UniTask> closes = new();
            int rejected = 0;
            bool hasChangedDuringCall = false;
            ProbeScreen.notify = (view, stage) =>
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
                MeterHud previous = Array.Find(Instances<MeterHud>(), item => item.GetComponent<Canvas>().enabled);
                closes.Add(previous.CloseAsync());
                opens.Add(Gui.OpenHudAsync<MeterHud, int>(Gui, calls.Count));
                hasChangedDuringCall |= !previous.GetComponent<Canvas>().enabled || wasVisible != view.GetComponent<Canvas>().enabled;
            };
            Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 0));
            ProbeScreen probe = Success(Gui.OpenScreenAsync<ProbeScreen, int>(1));
            PageScreen page = Success(Gui.OpenScreenAsync<PageScreen, int>(2));
            UniTask back = page.CloseAsync();
            yield return Until(() => back.Status.IsCompleted());
            UniTask close = probe.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            CollectionAssert.AreEqual(new[] { "initialize", "parameters", "show", "hide", "show", "close" }, calls);
            Assert.AreEqual(6, rejected);
            Assert.IsFalse(hasChangedDuringCall);
            foreach (UniTask<GuiResult<MeterHud>> open in opens)
            {
                Assert.AreEqual(GuiStatus.Succeeded, open.GetAwaiter().GetResult().Status);
            }
            Assert.IsTrue(closes.TrueForAll(task => task.Status.IsCompleted()));
        }

        [UnityTest]
        public IEnumerator ButtonAndCompletionHandlersCanIssueOpenAndCloseExactlyOnce()
        {
            Mouse mouse = AddDevice<Mouse>();
            Button(Prefab<StatusHud>("status"));
            Prefab<PromptDialog>("prompt");
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            StatusHud hud = Success(Gui.OpenHudAsync<StatusHud, int>(Gui, 0));
            int presses = 0;
            int completions = 0;
            UniTask meterClose = default;
            UniTask hudClose = default;
            UniTask<GuiResult<PromptDialog>> dialog = default;
            async UniTask OnOpened(UniTask<GuiResult<MeterHud>> opening)
            {
                GuiResult<MeterHud> result = await opening;
                ++completions;
                meterClose = result.Value.CloseAsync();
                dialog = Gui.OpenDialogAsync<PromptDialog, int>(Gui);
            }
            hud.GetComponentInChildren<UnityEngine.UI.Button>().onClick.AddListener(() =>
            {
                ++presses;
                hudClose = hud.CloseAsync();
                OnOpened(Gui.OpenHudAsync<MeterHud, int>(Gui, 1)).Forget();
            });
            yield return Click(mouse);
            Assert.AreEqual(1, presses);
            loader.Loads[0].Succeed(Prefab<MeterHud>());
            yield return Until(() => meterClose.Status.IsCompleted() && hudClose.Status.IsCompleted());
            Assert.AreEqual(1, completions);
            Assert.IsTrue(Success(dialog).GetComponent<Canvas>().enabled);
            Assert.IsEmpty(Instances<MeterHud>());
            Assert.IsEmpty(Instances<StatusHud>());
        }

        [Test]
        public void ChoiceQueuedBeforeShutdownReachesBothWaits()
        {
            Prefab<PromptDialog>("prompt");
            ControlledLoader loader = new();
            StartGui(loader);
            UniTask<GuiResult<int>> combined = Gui.OpenAndWaitAsync<PromptDialog, int>(Gui);
            PromptDialog dialog = (PromptDialog)Gui.FocusedInterface;
            UniTask<GuiResult<int>> separate = dialog.WaitAsync();
            ShutdownOnPopupOpen(loader, () => dialog.Submit(5));
            Assert.AreEqual(5, Success(combined));
            Assert.AreEqual(5, Success(separate));
        }

        [Test]
        public void NormalCloseQueuedBeforeShutdownSucceedsForBothWaits()
        {
            Prefab<GuideWindow>("guide");
            ControlledLoader loader = new();
            StartGui(loader);
            GuideWindow window = Success(Gui.OpenWindowAsync<GuideWindow>(Gui));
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
                GuiResult<CallbackPopup> result = await Gui.OpenPopupAsync<CallbackPopup, Action>(Gui, onShow, default);
                Assert.AreEqual(GuiStatus.Succeeded, result.Status);
                Gui.Dispose();
            }

            // Subscribe before the popup opens so shutdown runs before work queued by OnShow.
            UniTask shutdown = OpenAndShutdownAsync();
            loader.Loads[0].Succeed(Prefab<CallbackPopup>());
            shutdown.GetAwaiter().GetResult();
        }

        [Test]
        public void ShutdownFromCompletionSettlesOtherRequestsBeforeReturning()
        {
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            UniTask<GuiResult<MapScreen>> pending = Gui.OpenScreenAsync<MapScreen, int>(0);
            UniTask<GuiResult<MeterHud>> opening = Gui.OpenHudAsync<MeterHud, int>(Gui, 0);
            bool hasSettled = false;
            async UniTask ShutdownAsync()
            {
                GuiResult<MeterHud> result = await opening;
                Gui.Dispose();
                hasSettled = pending.Status.IsCompleted() && result.Value == null && loader.Loads[1].Releases == 1;
            }
            UniTask shutdown = ShutdownAsync();
            loader.Loads[1].Succeed(Prefab<MeterHud>());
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
            PromptDialog prompt;
            try
            {
                StartGui(new DirectGuiContentLoader(new[]
                {
                    new GuiContentReference { id = "prompt", prefab = Prefab<PromptDialog>() }
                }));
                prompt = Success(Gui.OpenDialogAsync<PromptDialog, int>(Gui));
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
            Prefab<HomeScreen>("home");
            Prefab<PageScreen>("page");
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            HomeScreen hidden = Success(Gui.OpenScreenAsync<HomeScreen, int>(1));
            PageScreen page = Success(Gui.OpenScreenAsync<PageScreen, int>(2));
            Assert.IsFalse(hidden.GetComponent<Canvas>().enabled);
            UniTask<GuiResult<PromptDialog>> dialog = Gui.OpenDialogAsync<PromptDialog, int>(page);
            loader.Loads[0].Succeed(Prefab<PromptDialog>());
            UniTask<GuiResult<int>> choice = Success(dialog).WaitAsync();
            UniTask<GuiResult<MeterHud>> exiting = Gui.OpenHudAsync<MeterHud, int>(Gui, 1);
            MeterHud template = Prefab<MeterHud>();
            ControlledTransition transition = template.gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldExit = true;
            loader.Loads[1].Succeed(template);
            yield return Until(() => exiting.Status.IsCompleted());
            transition.shouldHoldEntrance = true;
            UniTask<GuiResult<MeterHud>> entering = Gui.OpenHudAsync<MeterHud, int>(Gui, 2);
            MeterHud leaving = Success(exiting);
            UniTask close = leaving.CloseAsync();
            Assert.IsTrue(leaving.GetComponent<ControlledTransition>().IsExiting);
            UniTask<GuiResult<MapScreen>> loading = Gui.OpenScreenAsync<MapScreen, int>(1);
            UniTask<GuiResult<HomeScreen>> queued = Gui.OpenScreenAsync<HomeScreen, int>(3);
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
            loader.Loads[2].Succeed(Prefab<MapScreen>());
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
    public sealed class ProbeWindow : WindowBase
    {
        public static Action<ProbeWindow, string> notify;

        protected override void OnInitialize() => notify?.Invoke(this, "initialize");
        protected override void OnParameters(ValueTuple parameter) => notify?.Invoke(this, "parameters");
    }

    [GuiContent("probe")]
    public sealed class ProbeScreen : ScreenBase<int>
    {
        public static Action<ProbeScreen, string> notify;

        public bool WasPrepared { get; private set; }

        private void Awake() => WasPrepared = TryGetComponent(out Canvas canvas) && !canvas.enabled && Gui != null;

        protected override void OnInitialize() => notify?.Invoke(this, "initialize");
        protected override void OnParameters(int parameter) => notify?.Invoke(this, "parameters");
        protected override void OnShow() => notify?.Invoke(this, "show");
        protected override void OnHide() => notify?.Invoke(this, "hide");
        protected override void OnClose() => notify?.Invoke(this, "close");
    }
}
