using System;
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
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiNotificationTests : OverlayFixture
    {
        private static readonly bool[] Flags = { false, true };

        private static IEnumerator PressAndRelease(InputDevice device, Vector2 down, Vector2 up)
        {
            if (device is Mouse mouse)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = down });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = down }.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = up });
            }
            else
            {
                InputSystem.QueueStateEvent(device, new TouchState { touchId = 1, position = down, phase = TouchPhase.Began });
                yield return null;
                InputSystem.QueueStateEvent(device, new TouchState { touchId = 1, position = up, phase = TouchPhase.Ended });
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator OnlyPressAndReleaseOnTheActionSucceedsAfterDestruction(
            [ValueSource(nameof(Flags))] bool isTouch)
        {
            InputDevice device = isTouch ? AddDevice<Touchscreen>() : AddDevice<Mouse>();
            SnackbarPrefab();
            StartGui();
            SnackbarUndo bar = Success(Gui.OpenSnackbarAsync<SnackbarUndo>(Gui));
            UniTask<GuiResult> action = bar.WaitAsync();
            Vector2 inside = bar.ActionPosition;
            Vector2 outside = bar.transform.TransformPoint(Vector3.right * 110);
            yield return PressAndRelease(device, outside, inside);
            Assert.IsFalse(action.Status.IsCompleted());
            yield return PressAndRelease(device, inside, outside);
            Assert.IsFalse(action.Status.IsCompleted());

            if (device is Mouse mouse)
            {
                MouseState state = new MouseState { position = inside };
                InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Right));
                yield return null;
                InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Right, false));
                yield return null;
                Assert.IsFalse(action.Status.IsCompleted());
            }

            Image graphic = bar.GetComponentInChildren<SnackbarAction>().GetComponent<Image>();
            graphic.raycastTarget = false;
            yield return PressAndRelease(device, inside, inside);
            Assert.IsFalse(action.Status.IsCompleted());
            graphic.raycastTarget = true;
            yield return PressAndRelease(device, inside, inside);
            yield return Until(() => action.Status.IsCompleted());
            Assert.IsTrue(!bar);
            Assert.AreEqual(GuiStatus.Succeeded, action.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator CancelingOneActionWaitLeavesTheParameterizedSnackbarOperable()
        {
            Mouse mouse = AddDevice<Mouse>();
            Child<Image>(Prefab<SnackbarRetry>("retry"), "Button_Retry");
            StartGui();
            SnackbarRetry bar = Success(Gui.OpenSnackbarAsync<SnackbarRetry, string>(Gui, "Offline"));
            Assert.AreEqual("Offline", bar.Message);
            using CancellationTokenSource source = new();
            UniTask<GuiResult> canceled = bar.WaitAsync(source.Token);
            UniTask<GuiResult> action = bar.WaitAsync();
            source.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            Assert.IsFalse(action.Status.IsCompleted());
            yield return ClickAt(mouse, bar.GetComponentInChildren<SnackbarAction>().transform.position);
            yield return Until(() => action.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Succeeded, action.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator ClicksDuringEntranceAndAfterDismissalDoNotCommitAnAction()
        {
            Mouse mouse = AddDevice<Mouse>();
            ControlledTransition motion = SnackbarPrefab().gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldEntrance = motion.shouldHoldExit = true;
            StartGui();
            UniTask<GuiResult<SnackbarUndo>> opening = Gui.OpenSnackbarAsync<SnackbarUndo>(Gui);
            SnackbarUndo bar = Instances<SnackbarUndo>()[0];
            yield return ClickAt(mouse, bar.ActionPosition);
            ControlledTransition transition = bar.GetComponent<ControlledTransition>();
            Assert.IsFalse(transition.IsExiting);
            transition.Complete();
            yield return Until(() => opening.Status.IsCompleted());
            UniTask<GuiResult> action = Success(opening).WaitAsync();
            bar.CloseAsync().Forget();
            Assert.IsTrue(transition.IsExiting);
            yield return ClickAt(mouse, bar.ActionPosition);
            Assert.IsFalse(action.Status.IsCompleted());
            transition.Complete();
            yield return Until(() => action.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, action.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator LoadingFailureAndCancellationAdvanceOnlyTheirOwnQueue()
        {
            Config.ToastLimit = 2;
            Config.SnackbarLimit = 1;
            ControlledLoader loader = new();
            SnackbarPrefab();
            Prefab<ToastNotice>("notice");
            Prefab<ScreenMenu>("menu");
            StartGui(loader);
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            UniTask<GuiResult<ToastSlow>> first = Gui.OpenToastAsync<ToastSlow>(Gui);
            UniTask<GuiResult<ToastNotice>> next = Gui.OpenToastAsync<ToastNotice, int>(Gui, 1);
            Assert.IsFalse(next.Status.IsCompleted());
            Assert.IsEmpty(Instances<ToastNotice>());
            SnackbarUndo bar = Success(Gui.OpenSnackbarAsync<SnackbarUndo>(Gui));
            Assert.IsFalse(first.Status.IsCompleted());
            loader.Loads[0].Fail("offline", 17);
            Assert.AreEqual(GuiStatus.Failed, first.GetAwaiter().GetResult().Status);
            Assert.AreEqual(1, Success(next).Number);
            using CancellationTokenSource token = new();
            first = Gui.OpenToastAsync<ToastSlow>(Gui, cancellationToken: token.Token);
            next = Gui.OpenToastAsync<ToastNotice, int>(Gui, 2);
            Assert.IsFalse(next.Status.IsCompleted());
            token.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, first.GetAwaiter().GetResult().Status);
            ToastNotice second = Success(next);
            Assert.AreEqual(2, second.Number);
            loader.Loads[1].Succeed(Prefab<ToastSlow>());
            Assert.AreEqual(1, loader.Loads[1].Releases);
            UniTask<GuiResult<ToastNotice>> owned = Gui.OpenToastAsync<ToastNotice, int>(screen, 3);
            using CancellationTokenSource queued = new();
            UniTask<GuiResult<ToastNotice>> canceled = Gui.OpenToastAsync<ToastNotice, int>(Gui, 4, cancellationToken: queued.Token);
            next = Gui.OpenToastAsync<ToastNotice, int>(Gui, 5);
            Assert.IsFalse(owned.Status.IsCompleted() || canceled.Status.IsCompleted() || next.Status.IsCompleted());
            Assert.AreEqual(2, Instances<ToastNotice>().Length);
            queued.Cancel();
            screen.CloseAsync().Forget();
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, owned.GetAwaiter().GetResult().Status);
            second.CloseAsync().Forget();
            Assert.IsFalse(next.Status.IsCompleted());
            yield return Until(() => next.Status.IsCompleted());
            Assert.AreEqual(5, Success(next).Number);
            Assert.AreEqual(2, Instances<ToastNotice>().Length);
            Assert.IsTrue(bar);
        }

        [UnityTest]
        public IEnumerator HiddenSnackbarKeepsItsSlotUntilTimeoutAfterEntranceAndOwnerCloseCancelsAction()
        {
            Config.SnackbarLimit = 1;
            Prefab<ScreenMenu>("menu");
            Prefab<ScreenMap>("map");
            ControlledTransition motion = SnackbarPrefab().gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldEntrance = true;
            StartGui();
            ScreenMenu owner = Success(Gui.OpenScreenAsync<ScreenMenu>());
            const float duration = .14f;
            UniTask<GuiResult<SnackbarUndo>> opening = Gui.OpenSnackbarAsync<SnackbarUndo>(owner, duration);
            double entering = Time.unscaledTimeAsDouble;
            // Even an entrance longer than the display duration must not consume it.
            yield return Until(() =>
            {
                Assert.IsFalse(opening.Status.IsCompleted());
                return Time.unscaledTimeAsDouble - entering >= duration;
            });
            motion.shouldHoldEntrance = false;
            Instances<SnackbarUndo>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => opening.Status.IsCompleted());
            SnackbarUndo first = Success(opening);
            double start = Time.unscaledTimeAsDouble;
            UniTask<GuiResult> action = first.WaitAsync();
            ScreenMap map = Success(Gui.OpenScreenAsync<ScreenMap, int>(1));
            Assert.IsFalse(first.GetComponent<Canvas>().enabled);
            opening = Gui.OpenSnackbarAsync<SnackbarUndo>(map);
            Assert.IsFalse(opening.Status.IsCompleted());
            Assert.AreEqual(1, Instances<SnackbarUndo>().Length);
            yield return Until(() => action.Status.IsCompleted());
            Assert.GreaterOrEqual(Time.unscaledTimeAsDouble - start, .13);
            Assert.AreEqual(GuiStatus.Canceled, action.GetAwaiter().GetResult().Status);
            yield return Until(() => opening.Status.IsCompleted());
            action = Success(opening).WaitAsync();
            map.CloseAsync().Forget();
            yield return Until(() => action.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, action.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator SnackbarSelectablePressDoesNotClearNavigationSelection()
        {
            Mouse mouse = AddDevice<Mouse>();
            Button(Prefab<ScreenMenu>("menu"));
            Button(SnackbarPrefab());
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            GameObject selected = Events.currentSelectedGameObject;
            SnackbarUndo bar = Success(Gui.OpenSnackbarAsync<SnackbarUndo>(Gui));
            yield return ClickAt(mouse, bar.transform.position);
            Assert.AreSame(screen, Gui.FocusedInterface);
            Assert.AreSame(selected, Events.currentSelectedGameObject);
        }

        [Test]
        public void DurationsMustBePositiveAndFinite()
        {
            StartGui();
            foreach (float invalid in new[] { 0, -1, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => Gui.OpenToastAsync<ToastSlow>(Gui, invalid));
                Assert.Throws<ArgumentOutOfRangeException>(() => Gui.OpenSnackbarAsync<SnackbarUndo>(Gui, invalid));
            }
        }

        [UnityTest]
        public IEnumerator PointerActionAbovePopupClosesGroupAndCommitsThroughExit(
            [ValueSource(nameof(Flags))] bool shouldShutdown)
        {
            Mouse mouse = AddDevice<Mouse>();
            Prefab<PopupMenu>("popup");
            Prefab<ScreenMenu>("menu");
            SnackbarUndo template = SnackbarPrefab();
            template.gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            StartGui();
            ScreenMenu owner = Success(Gui.OpenScreenAsync<ScreenMenu>());
            PopupPlacement placement = new PopupPlacement(Vector2.zero);
            PopupMenu root = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, placement));
            PopupMenu child = Success(Gui.OpenPopupAsync<PopupMenu>(root, placement));
            PopupMenu last = Success(Gui.OpenPopupAsync<PopupMenu>(child, placement));
            UniTask<GuiResult<SnackbarUndo>> opening = Gui.OpenSnackbarAsync<SnackbarUndo>(owner);
            yield return Until(() => opening.Status.IsCompleted());
            SnackbarUndo bar = Success(opening);
            Assert.AreSame(last, Gui.FocusedInterface);
            UniTask<GuiResult> action = bar.WaitAsync();
            yield return ClickAt(mouse, bar.ActionPosition);
            Assert.IsTrue(!root && !child && !last);
            Assert.IsTrue(bar.GetComponent<ControlledTransition>().IsExiting);
            Assert.IsFalse(action.Status.IsCompleted());
            if (shouldShutdown)
            {
                Gui.Dispose();
            }
            else
            {
                owner.CloseAsync().Forget();
            }
            yield return Until(() => action.Status.IsCompleted());
            Assert.IsTrue(!bar);
            Assert.AreEqual(GuiStatus.Succeeded, action.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator NotificationsLeaveNavigationAndTypingIntactEvenOnActionPress(
            [ValueSource(nameof(Flags))] bool isTouch)
        {
            InputDevice device = isTouch ? AddDevice<Touchscreen>() : AddDevice<Mouse>();
            Gamepad pad = AddDevice<Gamepad>();
            ScreenMenu template = Prefab<ScreenMenu>("menu");
            Button(template, "Button_Start", Vector2.left * 130);
            InputField(template);
            SnackbarUndo snackbar = SnackbarPrefab();
            Button(snackbar, "Button_Detail", Vector2.right * 140);
            Button(Prefab<ToastSlow>("slow"));
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            GameObject selected = Events.currentSelectedGameObject;
            ToastSlow toast = Success(Gui.OpenToastAsync<ToastSlow>(Gui));
            Assert.IsFalse(toast.TryGetComponent(out GraphicRaycaster raycaster) && raycaster.enabled);
            SnackbarUndo bar = Success(Gui.OpenSnackbarAsync<SnackbarUndo>(Gui));
            Assert.AreEqual(Navigation.Mode.None, bar.GetComponentInChildren<Button>().navigation.mode);
            Assert.AreSame(selected, Events.currentSelectedGameObject);
            yield return Press(pad, GamepadButton.DpadRight);
            TMPro.TMP_InputField field = screen.GetComponentInChildren<TMPro.TMP_InputField>();
            yield return Until(() => field.isFocused);
            field.text = "kept";
            Success(Gui.OpenToastAsync<ToastSlow>(Gui));
            int endings = 0;
            int deselections = 0;
            field.onEndEdit.AddListener(_ => ++endings);
            field.onDeselect.AddListener(_ => ++deselections);
            UniTask<GuiResult> action = bar.WaitAsync();
            yield return PressAndRelease(device, bar.ActionPosition, bar.ActionPosition);
            yield return Until(() => action.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Succeeded, action.GetAwaiter().GetResult().Status);
            Assert.AreEqual(0, endings);
            Assert.AreEqual(0, deselections);
            Assert.AreSame(field.gameObject, Events.currentSelectedGameObject);
            Assert.IsTrue(field.isFocused && Gui.IsEnteringText);
            Assert.AreEqual("kept", field.text);
            Assert.AreSame(screen, Gui.FocusedInterface);
        }
    }

    [GuiContent("notice")]
    public sealed class ToastNotice : ToastBase<int>
    {
        public int Number { get; private set; }
        protected override void OnParameters(int parameter) => Number = parameter;
    }

    [GuiContent("slow")]
    public sealed class ToastSlow : ToastBase { }

    [GuiContent("undo")]
    public sealed class SnackbarUndo : SnackbarBase
    {
        public Vector2 ActionPosition => GetComponentInChildren<SnackbarAction>().transform.position;
    }

    [GuiContent("retry")]
    public sealed class SnackbarRetry : SnackbarBase<string>
    {
        public string Message { get; private set; }

        protected override void OnParameters(string parameter)
        {
            Message = parameter;
            GetComponentInChildren<Image>().gameObject.AddComponent<SnackbarAction>();
        }
    }
}
