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
            Prefab<MenuScreen>("menu");
            Prefab<MeterHud>("meter");
            Prefab<PanelWindow>("panel");
            Prefab<ConfirmDialog>("confirm");
            Prefab<MenuPopup>("popup");
            Prefab<SlowToast>("slow");
            SnackbarPrefab();
            Prefab<HintCallout>("hint");
            StartGui();
            Gui.CalloutCamera = Child<Camera>(Events, "Camera_World");
            Transform target = Child<Transform>(Events, "Target_World");
            target.position = Vector3.forward * 10;
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            GuiInterface view = kind switch
            {
                Kind.Hud => Success(Gui.OpenHudAsync<MeterHud, int>(screen, 1)),
                Kind.Window => Success(Gui.OpenWindowAsync<PanelWindow>(screen)),
                Kind.Dialog => Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(screen)),
                Kind.Popup => Success(Gui.OpenPopupAsync<MenuPopup>(screen, default)),
                Kind.Toast => Success(Gui.OpenToastAsync<SlowToast>(screen, 10)),
                Kind.Snackbar => Success(Gui.OpenSnackbarAsync<UndoSnackbar>(screen, 10)),
                Kind.Callout => Success(Gui.OpenCalloutAsync<HintCallout>(screen, target)),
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
            Prefab<MenuScreen>("menu");
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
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
            Prefab<MenuPopup>("popup");
            Prefab<SlowToast>("slow");
            SnackbarPrefab();
            StartGui();
            MenuPopup popup = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, new PopupPlacement(Vector2.zero)));
            SlowToast toast = Success(Gui.OpenToastAsync<SlowToast>(Gui, .01f));
            UndoSnackbar bar = Success(Gui.OpenSnackbarAsync<UndoSnackbar>(Gui, .01f));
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
            Prefab<GuideWindow>("guide").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            StartGui();
            UniTask<GuiResult<GuideWindow>> opening = Gui.OpenWindowAsync<GuideWindow>(Gui,
                isBlocking: true, canCloseOnBack: dismissal == Dismissal.Back);
            yield return Until(() => opening.Status.IsCompleted());
            GuideWindow window = Success(opening);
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
            Prefab<PanelWindow>("panel");
            Prefab<GuideWindow>("guide").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            StartGui();
            PanelWindow owner = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            UniTask<GuiResult<GuideWindow>> opening = Gui.OpenWindowAsync<GuideWindow>(owner);
            yield return Until(() => opening.Status.IsCompleted());
            GuideWindow window = Success(opening);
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
            Prefab<GuideWindow>("guide").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            using CancellationTokenSource token = new();
            UniTask<GuiResult<GuideWindow>> opening = Gui.OpenWindowAsync<GuideWindow>(Gui, cancellationToken: token.Token);
            GuideWindow window = Instances<GuideWindow>()[0];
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
            GuideWindow template = Prefab<GuideWindow>("guide");
            template.ShouldCloseOnShow = true;
            ControlledTransition transition = template.gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldEntrance = transition.shouldHoldExit = true;
            StartGui();
            UniTask<GuiResult<GuideWindow>> opening = Gui.OpenWindowAsync<GuideWindow>(Gui);
            GuideWindow window = Instances<GuideWindow>()[0];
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
            Prefab<MenuScreen>("menu");
            Prefab<MapScreen>("map");
            Prefab<GuideWindow>("guide");
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            GuideWindow window = Success(Gui.OpenWindowAsync<GuideWindow>(screen));
            UniTask<GuiResult> wait = window.WaitForCloseAsync();
            window.ShouldFailOnHide = shouldFailOnHide;
            LogAssert.Expect(LogType.Error, new Regex(shouldFailOnHide ? "window hide fault" : "window show fault"));
            MapScreen map = Success(Gui.OpenScreenAsync<MapScreen, int>(1));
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
    public sealed class GuideWindow : WindowBase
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
