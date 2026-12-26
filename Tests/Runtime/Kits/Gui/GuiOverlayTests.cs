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
                Observe(Gui.OpenWindowAsync<WindowPanel>(opener, cancellationToken: token), "panel"),
                Observe(Gui.OpenPopupAsync<PopupMenu>(opener, new PopupPlacement(Vector2.zero), token), "popup"),
                Observe(Gui.OpenToastAsync<ToastSlow>(opener, cancellationToken: token), "slow"),
                Observe(Gui.OpenSnackbarAsync<SnackbarUndo>(opener, cancellationToken: token), "undo"),
                Observe(Gui.OpenCalloutAsync<CalloutHint>(opener, Events.transform, cancellationToken: token), "hint")
            };
        }

        [UnityTest]
        public IEnumerator FailureOrCancellationSettlesEachOpeningWithoutOrphans([ValueSource(nameof(Outcomes))] bool shouldFail)
        {
            ControlledLoader loader = new();
            Prefab<ScreenMenu>("menu");
            StartGui(loader);
            ScreenMenu owner = Success(Gui.OpenScreenAsync<ScreenMenu>());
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
            UniTask<GuiResult<ToastSlow>> queued = Gui.OpenToastAsync<ToastSlow>(Gui);
            Gui.Dispose();
            foreach (UniTask<GuiStatus> request in requests)
            {
                Assert.AreEqual(GuiStatus.Canceled, request.GetAwaiter().GetResult());
            }
            Assert.AreEqual(GuiStatus.Canceled, queued.GetAwaiter().GetResult().Status);
            foreach (ControlledLoader.Load load in loader.Loads)
            {
                Assert.IsTrue(load.Token.IsCancellationRequested);
                load.Succeed(Prefab<ToastSlow>());
                Assert.AreEqual(1, load.Releases);
            }
            Assert.IsEmpty(Instances<GuiInterface>());
        }

        [UnityTest]
        public IEnumerator OwnerVisibilityAndShutdownApplyToEveryKind([ValueSource(nameof(Outcomes))] bool shouldDispose)
        {
            Mouse mouse = AddDevice<Mouse>();
            Config.TooltipDelay = 0;
            Prefab<ScreenMenu>("menu");
            Prefab<ScreenMap>("map");
            Prefab<WindowPanel>("panel");
            Button(Prefab<PopupMenu>("popup")).gameObject.AddComponent<UiTooltipTrigger>();
            Prefab<TooltipHelp>("help");
            Prefab<ToastSlow>("slow");
            SnackbarPrefab();
            Prefab<CalloutHint>("hint");
            Camera camera = Child<Camera>(Events, "Camera_World");
            Transform target = Child<Transform>(Events, "Target_World");
            target.position = Vector3.forward * 10;
            StartGui();
            Gui.CalloutCamera = camera;
            ScreenMenu owner = Success(Gui.OpenScreenAsync<ScreenMenu>());
            WindowPanel panel = Success(Gui.OpenWindowAsync<WindowPanel>(owner));
            PopupMenu popup = Success(Gui.OpenPopupAsync<PopupMenu>(owner,
                new PopupPlacement(new Vector2(Screen.width, Screen.height) * .8f)));
            ToastSlow toast = Success(Gui.OpenToastAsync<ToastSlow>(owner, 10));
            SnackbarUndo bar = Success(Gui.OpenSnackbarAsync<SnackbarUndo>(owner, 10));
            UniTask<GuiResult> action = bar.WaitAsync();
            CalloutHint hint = Success(Gui.OpenCalloutAsync<CalloutHint>(owner, target));
            popup.GetComponentInChildren<UiTooltipTrigger>().Configure<TooltipHelp>();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = popup.transform.position });
            yield return Until(() => Instances<TooltipHelp>().Length == 1);
            GuiInterface[] views = { panel, popup, toast, bar, hint };
            ScreenMap map = Success(Gui.OpenScreenAsync<ScreenMap, int>(1));
            foreach (GuiInterface view in views)
            {
                Assert.IsFalse(view.GetComponent<Canvas>().enabled);
            }
            yield return Until(() => Instances<TooltipHelp>().Length == 0);
            map.CloseAsync().Forget();
            yield return Until(() => !map);
            foreach (GuiInterface view in views)
            {
                Assert.IsTrue(view.GetComponent<Canvas>().enabled);
            }
            Assert.IsFalse(action.Status.IsCompleted());
            yield return Until(() => Instances<TooltipHelp>().Length == 1);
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
            Button(Prefab<ScreenMenu>("menu"));
            Prefab<ScreenMap>("map");
            Button(Prefab<WindowPanel>("panel"));
            Button(Prefab<PopupMenu>("popup"));
            Button(Prefab<DialogConfirm>("confirm"));
            StartGui();
            ScreenMenu menu = Success(Gui.OpenScreenAsync<ScreenMenu>());
            ScreenMap map = Success(Gui.OpenScreenAsync<ScreenMap, int>(1));
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(map));
            PopupMenu popup = Success(Gui.OpenPopupAsync<PopupMenu>(window, new PopupPlacement(Vector2.zero)));
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui, true));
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
            Button(Prefab<WindowPanel>("panel")).gameObject.AddComponent<UiTooltipTrigger>();
            Prefab<TooltipHelp>("help");
            Prefab<PopupMenu>("popup");
            Prefab<ToastSlow>("slow");
            SnackbarPrefab();
            Prefab<CalloutHint>("hint");
            Config.TooltipDelay = 0;
            StartGui();
            Gui.CalloutCamera = Child<Camera>(Events, "Camera_World");
            Transform target = Child<Transform>(Events, "Target_World");
            target.position = Vector3.forward * 10;
            WindowPanel panel = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            panel.GetComponentInChildren<UiTooltipTrigger>().Configure<TooltipHelp>();
            Success(Gui.OpenToastAsync<ToastSlow>(Gui));
            Success(Gui.OpenSnackbarAsync<SnackbarUndo>(Gui));
            Success(Gui.OpenCalloutAsync<CalloutHint>(Gui, target));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.one });
            yield return Until(() => Instances<TooltipHelp>().Length == 1);
            Assert.IsFalse(Gui.IsBlocking || Gui.IsMouseOverGui);
            PopupMenu popup = Success(Gui.OpenPopupAsync<PopupMenu>(Gui,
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
            Prefab<WindowPanel>("panel");
            ControlledLoader loader = new();
            StartGui(loader);
            WindowPanel owner = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            UniTask<GuiResult<WindowSettings>> first = Gui.OpenWindowAsync<WindowSettings, int>(Gui, 1);
            UniTask<GuiResult<WindowSettings>> second = Gui.OpenWindowAsync<WindowSettings, int>(owner, 2);
            using CancellationTokenSource token = new();
            UniTask<GuiResult<WindowSettings>> third = Gui.OpenWindowAsync<WindowSettings, int>(
                Gui, 3, cancellationToken: token.Token);
            token.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, third.GetAwaiter().GetResult().Status);
            Assert.AreEqual(1, loader.Loads.Count);
            loader.Loads[0].Succeed(Prefab<WindowSettings>());
            WindowSettings settings = Success(first);
            Assert.AreSame(settings, Success(second));
            Assert.AreEqual(2, settings.Number);
            WindowPanel child = Success(Gui.OpenWindowAsync<WindowPanel>(settings));
            Assert.AreSame(settings, Success(Gui.OpenWindowAsync<WindowSettings, int>(child, 4)));
            Assert.Greater(Order(child), Order(settings));
            Assert.AreSame(settings, Gui.FocusedInterface);
            Assert.AreEqual(4, settings.Number);
            owner.CloseAsync().Forget();
            yield return Until(() => !settings && !child);
        }
    }

    [GuiContent("settings")]
    public sealed class WindowSettings : WindowBase<int>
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
