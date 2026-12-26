using System.Collections;
using System.Threading;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiOverlayTests : OverlayFixture
    {
        private static readonly bool[] Outcomes = { true, false };

        private UniTask<GuiStatus>[] OpenOverlays(IGuiOpener opener, CancellationToken token)
        {
            async UniTask<GuiStatus> Observe<T>(UniTask<GuiResult<T>> request, string id)
            {
                GuiResult<T> result = await request;
                if (result.Status == GuiStatus.Failed)
                {
                    Assert.AreEqual(typeof(T), result.Failure.InterfaceType);
                    Assert.AreEqual(id, result.Failure.ContentId);
                    Assert.AreEqual("offline", result.Failure.Message);
                }
                return result.Status;
            }
            return new[]
            {
                Observe(Gui.OpenWindowAsync<PanelWindow>(opener, cancellationToken: token), "panel"),
                Observe(Gui.OpenPopupAsync<MenuPopup>(opener, new PopupPlacement(Vector2.zero), token), "popup"),
                Observe(Gui.OpenToastAsync<SlowToast>(opener, cancellationToken: token), "slow"),
                Observe(Gui.OpenSnackbarAsync<UndoSnackbar>(opener, cancellationToken: token), "undo"),
                Observe(Gui.OpenCalloutAsync<HintCallout>(opener, Events.transform, cancellationToken: token), "hint")
            };
        }

        [UnityTest]
        public IEnumerator FailureOrCancellationSettlesEachOpeningWithoutOrphans([ValueSource(nameof(Outcomes))] bool shouldFail)
        {
            ControlledLoader loader = new();
            Prefab<MenuScreen>("menu");
            StartGui(loader);
            MenuScreen owner = Success(Gui.OpenScreenAsync<MenuScreen>());
            using CancellationTokenSource source = new();
            UniTask<GuiStatus>[] requests = OpenOverlays(owner, source.Token);
            Assert.AreEqual(5, loader.Loads.Count);
            if (shouldFail)
            {
                loader.Loads.ForEach(load => load.Fail("offline", 3));
            }
            else
            {
                source.Cancel();
                foreach (ControlledLoader.Load load in loader.Loads)
                {
                    Assert.IsTrue(load.Token.IsCancellationRequested);
                    load.Succeed(owner);
                    Assert.AreEqual(1, load.Releases);
                }
            }
            foreach (UniTask<GuiStatus> request in requests)
            {
                Assert.IsTrue(request.Status.IsCompleted());
                Assert.AreEqual(shouldFail ? GuiStatus.Failed : GuiStatus.Canceled, request.GetAwaiter().GetResult());
            }
            yield return null;
            Assert.AreSame(owner, Gui.FocusedInterface);
            CollectionAssert.AreEquivalent(new GuiInterface[] { owner }, Instances<GuiInterface>());
        }

        [Test]
        public void ShutdownCancelsDelayedAndQueuedRequestsAndReleasesLateSuccess()
        {
            Config.ToastLimit = 1;
            ControlledLoader loader = new();
            StartGui(loader);
            UniTask<GuiStatus>[] requests = OpenOverlays(Gui, default);
            UniTask<GuiResult<SlowToast>> queued = Gui.OpenToastAsync<SlowToast>(Gui);
            Gui.Dispose();
            foreach (UniTask<GuiStatus> request in requests)
            {
                Assert.AreEqual(GuiStatus.Canceled, request.GetAwaiter().GetResult());
            }
            Assert.AreEqual(GuiStatus.Canceled, queued.GetAwaiter().GetResult().Status);
            foreach (ControlledLoader.Load load in loader.Loads)
            {
                Assert.IsTrue(load.Token.IsCancellationRequested);
                load.Succeed(Prefab<SlowToast>());
                Assert.AreEqual(1, load.Releases);
            }
            Assert.IsEmpty(Instances<GuiInterface>());
        }

        [UnityTest]
        public IEnumerator OwnerVisibilityAndShutdownApplyToEveryKind([ValueSource(nameof(Outcomes))] bool shouldDispose)
        {
            Mouse mouse = AddDevice<Mouse>();
            Config.TooltipDelay = 0;
            Prefab<MenuScreen>("menu");
            Prefab<MapScreen>("map");
            Prefab<PanelWindow>("panel");
            Button(Prefab<MenuPopup>("popup")).gameObject.AddComponent<GuiTooltipTrigger>();
            Prefab<HelpTooltip>("help");
            Prefab<SlowToast>("slow");
            SnackbarPrefab();
            Prefab<HintCallout>("hint");
            Camera camera = Child<Camera>(Events, "Camera_World");
            Transform target = Child<Transform>(Events, "Target_World");
            target.position = Vector3.forward * 10;
            StartGui();
            Gui.CalloutCamera = camera;
            MenuScreen owner = Success(Gui.OpenScreenAsync<MenuScreen>());
            PanelWindow panel = Success(Gui.OpenWindowAsync<PanelWindow>(owner));
            MenuPopup popup = Success(Gui.OpenPopupAsync<MenuPopup>(owner,
                new PopupPlacement(new Vector2(Screen.width, Screen.height) * .8f)));
            SlowToast toast = Success(Gui.OpenToastAsync<SlowToast>(owner, 10));
            UndoSnackbar bar = Success(Gui.OpenSnackbarAsync<UndoSnackbar>(owner, 10));
            UniTask<GuiResult> action = bar.WaitAsync();
            HintCallout hint = Success(Gui.OpenCalloutAsync<HintCallout>(owner, target));
            popup.GetComponentInChildren<GuiTooltipTrigger>().Configure<HelpTooltip>();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = popup.transform.position });
            yield return Until(() => Instances<HelpTooltip>().Length == 1);
            GuiInterface[] views = { panel, popup, toast, bar, hint };
            MapScreen map = Success(Gui.OpenScreenAsync<MapScreen, int>(1));
            foreach (GuiInterface view in views)
            {
                Assert.IsFalse(view.GetComponent<Canvas>().enabled);
            }
            yield return Until(() => Instances<HelpTooltip>().Length == 0);
            map.CloseAsync().Forget();
            yield return Until(() => !map);
            foreach (GuiInterface view in views)
            {
                Assert.IsTrue(view.GetComponent<Canvas>().enabled);
            }
            Assert.IsFalse(action.Status.IsCompleted());
            yield return Until(() => Instances<HelpTooltip>().Length == 1);
            if (shouldDispose)
            {
                Gui.Dispose();
            }
            else
            {
                owner.CloseAsync().Forget();
            }
            yield return Until(() => action.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, action.GetAwaiter().GetResult().Status);
            Assert.IsEmpty(Instances<GuiInterface>());
        }

        [UnityTest]
        public IEnumerator BackUsesDisplayOrderAcrossKindsAndRestoresPreviousFocus()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            Button(Prefab<MenuScreen>("menu"));
            Prefab<MapScreen>("map");
            Button(Prefab<PanelWindow>("panel"));
            Button(Prefab<MenuPopup>("popup"));
            Button(Prefab<ConfirmDialog>("confirm"));
            StartGui();
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            MapScreen map = Success(Gui.OpenScreenAsync<MapScreen, int>(1));
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(map));
            MenuPopup popup = Success(Gui.OpenPopupAsync<MenuPopup>(window, new PopupPlacement(Vector2.zero)));
            ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui, true));
            foreach (GuiInterface top in new GuiInterface[] { dialog, popup, window, map })
            {
                Assert.AreSame(top, Gui.FocusedInterface);
                yield return Press(keyboard, Key.Escape);
                yield return Until(() => !top);
            }
            Assert.AreSame(menu, Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator OnlyPopupExtendsPointerCoverageAndNoneOfTheOverlaysBlockGameInput()
        {
            Mouse mouse = AddDevice<Mouse>();
            Touchscreen touch = AddDevice<Touchscreen>();
            Button(Prefab<PanelWindow>("panel")).gameObject.AddComponent<GuiTooltipTrigger>();
            Prefab<HelpTooltip>("help");
            Prefab<MenuPopup>("popup");
            Prefab<SlowToast>("slow");
            SnackbarPrefab();
            Prefab<HintCallout>("hint");
            Config.TooltipDelay = 0;
            StartGui();
            Gui.CalloutCamera = Child<Camera>(Events, "Camera_World");
            Transform target = Child<Transform>(Events, "Target_World");
            target.position = Vector3.forward * 10;
            PanelWindow panel = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            panel.GetComponentInChildren<GuiTooltipTrigger>().Configure<HelpTooltip>();
            Success(Gui.OpenToastAsync<SlowToast>(Gui));
            Success(Gui.OpenSnackbarAsync<UndoSnackbar>(Gui));
            Success(Gui.OpenCalloutAsync<HintCallout>(Gui, target));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.one });
            yield return Until(() => Instances<HelpTooltip>().Length == 1);
            Assert.IsFalse(Gui.IsBlocking || Gui.IsMouseOverGui);
            MenuPopup popup = Success(Gui.OpenPopupAsync<MenuPopup>(Gui,
                new PopupPlacement(new Vector2(Screen.width, Screen.height) * .5f)));
            Assert.IsFalse(Gui.IsBlocking);
            yield return null;
            Assert.IsTrue(Gui.IsMouseOverGui);
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = 7, position = popup.transform.position,
                phase = UnityEngine.InputSystem.TouchPhase.Began });
            yield return null;
            Assert.IsTrue(Gui.IsTouchOverGui(7));
            Assert.IsFalse(Gui.IsBlocking);
        }

        [UnityTest]
        public IEnumerator WindowCoalescesPendingRequestsAndReopeningChangesOwnerWithoutCycles()
        {
            Prefab<PanelWindow>("panel");
            ControlledLoader loader = new();
            StartGui(loader);
            PanelWindow owner = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            UniTask<GuiResult<SettingsWindow>> first = Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 1);
            UniTask<GuiResult<SettingsWindow>> second = Gui.OpenWindowAsync<SettingsWindow, int>(owner, 2);
            using CancellationTokenSource token = new();
            UniTask<GuiResult<SettingsWindow>> third = Gui.OpenWindowAsync<SettingsWindow, int>(
                Gui, 3, cancellationToken: token.Token);
            token.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, third.GetAwaiter().GetResult().Status);
            Assert.AreEqual(1, loader.Loads.Count);
            loader.Loads[0].Succeed(Prefab<SettingsWindow>());
            SettingsWindow settings = Success(first);
            Assert.AreSame(settings, Success(second));
            Assert.AreEqual(2, settings.Number);
            PanelWindow child = Success(Gui.OpenWindowAsync<PanelWindow>(settings));
            Assert.AreSame(settings, Success(Gui.OpenWindowAsync<SettingsWindow, int>(child, 4)));
            Assert.Greater(Order(child), Order(settings));
            Assert.AreSame(settings, Gui.FocusedInterface);
            Assert.AreEqual(4, settings.Number);
            owner.CloseAsync().Forget();
            yield return Until(() => !settings && !child);
        }
    }

    [GuiContent("settings")]
    public sealed class SettingsWindow : WindowBase<int>
    {
        public event System.Action<int> NumberChanged;

        public int Number { get; private set; }

        protected override void OnParameters(int parameter)
        {
            Number = parameter;
            NumberChanged?.Invoke(parameter);
        }
    }
}
