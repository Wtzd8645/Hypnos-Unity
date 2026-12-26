using System;
using System.Collections;
using System.Text.RegularExpressions;
using System.Threading;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiCloseTests : OverlayFixture
    {
        private static readonly bool[] Flags = { false, true };
        private static readonly Kind[] Kinds = (Kind[])Enum.GetValues(typeof(Kind));
        private static readonly Dismissal[] Dismissals = (Dismissal[])Enum.GetValues(typeof(Dismissal));

        public enum Kind
        {
            Hud, Window, Dialog, Popup, Toast, Snackbar, Callout
        }

        public enum Dismissal
        {
            Self, Consumer, Back
        }

        [UnityTest]
        public IEnumerator ConsumerCloseSucceedsAndOwnerCloseCancelsEvenIfClosedAgain(
            [ValueSource(nameof(Kinds))] Kind kind, [ValueSource(nameof(Flags))] bool shouldCloseOwner)
        {
            Prefab<ScreenMenu>("menu");
            Prefab<HudMeter>("meter");
            Prefab<WindowPanel>("panel");
            Prefab<DialogConfirm>("confirm");
            Prefab<PopupMenu>("popup");
            Prefab<ToastSlow>("slow");
            SnackbarPrefab();
            Prefab<CalloutHint>("hint");
            StartGui();
            Gui.CalloutCamera = Child<Camera>(Events, "Camera_World");
            Transform target = Child<Transform>(Events, "Target_World");
            target.position = Vector3.forward * 10;
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            GuiInterface view = kind switch
            {
                Kind.Hud => Success(Gui.OpenHudAsync<HudMeter, int>(screen, 1)),
                Kind.Window => Success(Gui.OpenWindowAsync<WindowPanel>(screen)),
                Kind.Dialog => Success(Gui.OpenDialogAsync<DialogConfirm, bool>(screen)),
                Kind.Popup => Success(Gui.OpenPopupAsync<PopupMenu>(screen, default)),
                Kind.Toast => Success(Gui.OpenToastAsync<ToastSlow>(screen, 10)),
                Kind.Snackbar => Success(Gui.OpenSnackbarAsync<SnackbarUndo>(screen, 10)),
                Kind.Callout => Success(Gui.OpenCalloutAsync<CalloutHint>(screen, target)),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            UniTask<GuiResult> wait = view.WaitForCloseAsync();
            Assert.IsFalse(wait.Status.IsCompleted());
            if (shouldCloseOwner)
            {
                screen.CloseAsync().Forget();
            }
            UniTask close = view.CloseAsync();
            yield return Until(() => wait.Status.IsCompleted());
            Assert.IsTrue(!view);
            Assert.IsTrue(close.Status.IsCompleted());
            GuiStatus expected = shouldCloseOwner ? GuiStatus.Canceled : GuiStatus.Succeeded;
            Assert.AreEqual(expected, wait.GetAwaiter().GetResult().Status);
            UniTask<GuiResult> late = view.WaitForCloseAsync();
            Assert.IsTrue(late.Status.IsCompleted());
            Assert.AreEqual(expected, late.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator CancelingOneScreenWaitLeavesTheScreenAndOtherWaitIntact()
        {
            Prefab<ScreenMenu>("menu");
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            using CancellationTokenSource token = new();
            UniTask<GuiResult> first = screen.WaitForCloseAsync(token.Token);
            UniTask<GuiResult> second = screen.WaitForCloseAsync();
            token.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, first.GetAwaiter().GetResult().Status);
            Assert.AreSame(screen, Gui.FocusedInterface);
            Assert.IsFalse(second.Status.IsCompleted());
            screen.CloseAsync().Forget();
            yield return Until(() => second.Status.IsCompleted());
            Assert.IsTrue(!screen);
            Assert.AreEqual(GuiStatus.Succeeded, second.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator OutsidePressAndNotificationTimeoutsAreNormalCloses()
        {
            Mouse mouse = AddDevice<Mouse>();
            Prefab<PopupMenu>("popup");
            Prefab<ToastSlow>("slow");
            SnackbarPrefab();
            StartGui();
            PopupMenu popup = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, new PopupPlacement(Vector2.zero)));
            ToastSlow toast = Success(Gui.OpenToastAsync<ToastSlow>(Gui, .01f));
            SnackbarUndo bar = Success(Gui.OpenSnackbarAsync<SnackbarUndo>(Gui, .01f));
            UniTask<GuiResult> menu = popup.WaitForCloseAsync();
            UniTask<GuiResult> notice = toast.WaitForCloseAsync();
            UniTask<GuiResult> undo = bar.WaitForCloseAsync();
            yield return Click(mouse);
            yield return Until(() => menu.Status.IsCompleted() && notice.Status.IsCompleted() && undo.Status.IsCompleted());
            Assert.IsTrue(!popup && !toast && !bar);
            Assert.AreEqual(GuiStatus.Succeeded, menu.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Succeeded, notice.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Succeeded, undo.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator NormalCloseSucceedsOnlyAfterExitAndDestruction(
            [ValueSource(nameof(Dismissals))] Dismissal dismissal)
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            Prefab<WindowGuide>("guide").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            StartGui();
            UniTask<GuiResult<WindowGuide>> opening = Gui.OpenWindowAsync<WindowGuide>(Gui,
                isBlocking: true, canCloseOnBack: dismissal == Dismissal.Back);
            yield return Until(() => opening.Status.IsCompleted());
            WindowGuide window = Success(opening);
            UniTask<GuiResult> wait = window.WaitForCloseAsync();
            ControlledTransition exit = window.GetComponent<ControlledTransition>();
            if (dismissal == Dismissal.Back)
            {
                yield return Press(keyboard, Key.Escape);
            }
            else if (dismissal == Dismissal.Consumer)
            {
                window.CloseAsync().Forget();
            }
            else
            {
                window.Finish();
            }
            Assert.IsTrue(exit.IsExiting);
            Assert.IsFalse(wait.Status.IsCompleted());
            Assert.IsTrue(Gui.IsBlocking);
            exit.Complete();
            yield return Until(() => wait.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Succeeded, wait.GetAwaiter().GetResult().Status);
            Assert.IsTrue(!window);
            Assert.IsFalse(Gui.IsBlocking);
        }

        [UnityTest]
        public IEnumerator OwnerCloseOrShutdownDuringExitPreservesNormalClose(
            [ValueSource(nameof(Flags))] bool shouldShutdown)
        {
            Prefab<WindowPanel>("panel");
            Prefab<WindowGuide>("guide").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            StartGui();
            WindowPanel owner = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            UniTask<GuiResult<WindowGuide>> opening = Gui.OpenWindowAsync<WindowGuide>(owner);
            yield return Until(() => opening.Status.IsCompleted());
            WindowGuide window = Success(opening);
            UniTask<GuiResult> ownerWait = owner.WaitForCloseAsync();
            UniTask<GuiResult> wait = window.WaitForCloseAsync();
            window.Finish();
            Assert.IsTrue(window.GetComponent<ControlledTransition>().IsExiting);
            Assert.IsFalse(wait.Status.IsCompleted());
            if (shouldShutdown)
            {
                Gui.Dispose();
            }
            else
            {
                owner.CloseAsync().Forget();
            }
            yield return Until(() => wait.Status.IsCompleted() && ownerWait.Status.IsCompleted());
            Assert.IsTrue(!window && !owner);
            Assert.AreEqual(GuiStatus.Succeeded, wait.GetAwaiter().GetResult().Status);
            Assert.AreEqual(shouldShutdown ? GuiStatus.Canceled : GuiStatus.Succeeded, ownerWait.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator CancelingAllOpeningRequestsDuringEntranceInterruptsCloseWait()
        {
            Prefab<WindowGuide>("guide").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            using CancellationTokenSource token = new();
            UniTask<GuiResult<WindowGuide>> opening = Gui.OpenWindowAsync<WindowGuide>(Gui, cancellationToken: token.Token);
            WindowGuide window = Instances<WindowGuide>()[0];
            Assert.AreEqual(1, window.GetComponent<ControlledTransition>().Entrances);
            UniTask<GuiResult> wait = window.WaitForCloseAsync();
            token.Cancel();
            Assert.IsTrue(opening.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, opening.GetAwaiter().GetResult().Status);
            yield return Until(() => wait.Status.IsCompleted());
            Assert.IsTrue(!window);
            Assert.AreEqual(GuiStatus.Canceled, wait.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator SelfCloseDuringEntranceCancelsOpeningButSucceedsAfterExit()
        {
            WindowGuide template = Prefab<WindowGuide>("guide");
            template.ShouldCloseOnShow = true;
            ControlledTransition transition = template.gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldEntrance = transition.shouldHoldExit = true;
            StartGui();
            UniTask<GuiResult<WindowGuide>> opening = Gui.OpenWindowAsync<WindowGuide>(Gui);
            WindowGuide window = Instances<WindowGuide>()[0];
            UniTask<GuiResult> wait = window.WaitForCloseAsync();
            ControlledTransition motion = window.GetComponent<ControlledTransition>();
            Assert.AreEqual(1, motion.Entrances);
            Assert.IsTrue(motion.IsExiting);
            Assert.IsFalse(wait.Status.IsCompleted());
            motion.Complete();
            yield return Until(() => wait.Status.IsCompleted() && opening.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Succeeded, wait.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, opening.GetAwaiter().GetResult().Status);
            Assert.IsTrue(!window);
        }

        [UnityTest]
        public IEnumerator HideOrRestoreFaultCancelsWait(
            [ValueSource(nameof(Flags))] bool shouldFailOnHide)
        {
            Prefab<ScreenMenu>("menu");
            Prefab<ScreenMap>("map");
            Prefab<WindowGuide>("guide");
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            WindowGuide window = Success(Gui.OpenWindowAsync<WindowGuide>(screen));
            UniTask<GuiResult> wait = window.WaitForCloseAsync();
            window.ShouldFailOnHide = shouldFailOnHide;
            LogAssert.Expect(LogType.Error, new Regex(shouldFailOnHide ? "window hide fault" : "window show fault"));
            ScreenMap map = Success(Gui.OpenScreenAsync<ScreenMap, int>(1));
            if (!shouldFailOnHide)
            {
                Assert.IsFalse(window.GetComponent<Canvas>().enabled);
                Assert.IsFalse(wait.Status.IsCompleted());
                window.ShouldFailOnShow = true;
                map.CloseAsync().Forget();
            }
            yield return Until(() => wait.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, wait.GetAwaiter().GetResult().Status);
            Assert.IsTrue(!window && screen);
        }
    }

    [GuiContent("guide")]
    public sealed class WindowGuide : WindowBase
    {
        [field: SerializeField] public bool ShouldCloseOnShow { get; set; }
        [field: SerializeField] public bool ShouldFailOnShow { get; set; }
        [field: SerializeField] public bool ShouldFailOnHide { get; set; }

        protected override void OnShow()
        {
            if (ShouldFailOnShow)
            {
                throw new InvalidOperationException("window show fault");
            }
            if (ShouldCloseOnShow)
            {
                Finish();
            }
        }

        protected override void OnHide()
        {
            if (ShouldFailOnHide)
            {
                throw new InvalidOperationException("window hide fault");
            }
        }

        public void Finish() => CloseAsync().Forget();
    }
}
