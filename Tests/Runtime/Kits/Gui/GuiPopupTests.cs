using System.Collections;
using System.Text.RegularExpressions;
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
    public sealed class GuiPopupTests : OverlayFixture
    {
        private static readonly bool[] Flags = { false, true };

        private static PopupPlacement At(float fraction) =>
            new PopupPlacement(new Vector2(Screen.width * fraction, Screen.height * .6f));

        [UnityTest]
        public IEnumerator DialogPressPreservesTheGroupUntilItsOwnPopupOpensSuccessfully()
        {
            Mouse mouse = AddDevice<Mouse>();
            Prefab<PopupMenu>("popup");
            Button(Prefab<DialogConfirm>("confirm"));
            ControlledLoader loader = new();
            StartGui(loader);
            PopupMenu root = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f)));
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(root));
            int clicks = 0;
            dialog.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            Assert.Less(Order(root), Order(dialog));
            yield return Click(mouse);
            Assert.AreEqual(1, clicks);
            Assert.IsTrue(root && dialog);
            UniTask<GuiResult<PopupOther>> failed = Gui.OpenPopupAsync<PopupOther>(dialog, At(.75f));
            Assert.IsTrue(root.GetComponent<Canvas>().enabled);
            loader.Loads[0].Fail("offline", 1);
            Assert.AreEqual(GuiStatus.Failed, failed.GetAwaiter().GetResult().Status);
            Assert.IsTrue(root.GetComponent<Canvas>().enabled);
            PopupMenu next = Success(Gui.OpenPopupAsync<PopupMenu>(dialog, At(.75f)));
            yield return null;
            Assert.IsTrue(!root && dialog && next);
            Assert.Less(Order(dialog), Order(next));
            yield return Click(mouse);
            Assert.IsTrue(!next && dialog);
            Assert.AreEqual(1, clicks);
        }

        [UnityTest]
        public IEnumerator SnackbarActionOpenedFromMenuClosesTheGroupAndSucceeds()
        {
            Mouse mouse = AddDevice<Mouse>();
            Config.SnackbarDuration = 60;
            Prefab<PopupMenu>("popup");
            SnackbarPrefab();
            StartGui();
            PopupMenu root = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f)));
            PopupMenu child = Success(Gui.OpenPopupAsync<PopupMenu>(root, At(.25f)));
            SnackbarUndo bar = Success(Gui.OpenSnackbarAsync<SnackbarUndo>(child));
            UniTask<GuiResult> wait = bar.WaitAsync();
            yield return ClickAt(mouse, bar.ActionPosition);
            yield return Until(() => wait.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Succeeded, wait.GetAwaiter().GetResult().Status);
            Assert.IsTrue(!root && !child);
        }

        [UnityTest]
        public IEnumerator WindowOpenedFromMenuReceivesDismissalPress(
            [ValueSource(nameof(Flags))] bool isScreenOwned)
        {
            Mouse mouse = AddDevice<Mouse>();
            Prefab<ScreenMenu>("menu");
            Prefab<PopupMenu>("popup");
            Button(Prefab<WindowPanel>("panel"));
            StartGui();
            IGuiOpener opener = isScreenOwned ? Success(Gui.OpenScreenAsync<ScreenMenu>()) : Gui;
            PopupMenu menu = Success(Gui.OpenPopupAsync<PopupMenu>(opener, At(.1f)));
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(menu));
            Assert.Greater(Order(window), Order(menu));
            int clicks = 0;
            window.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            yield return Click(mouse);
            Assert.IsTrue(!menu && window);
            Assert.AreEqual(1, clicks);
        }

        [UnityTest]
        public IEnumerator FinalReplacementRetiresTheEntirePreviousBranch([ValueSource(nameof(Flags))] bool isChild)
        {
            Prefab<PopupMenu>("popup");
            Prefab<PopupOther>("other").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            Prefab<HudHints>("hints");
            StartGui();
            IGuiOpener opener = isChild ? Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f))) : Gui;
            PopupMenu first = Success(Gui.OpenPopupAsync<PopupMenu>(opener, At(.25f)));
            UniTask<GuiResult<PopupOther>> middle = Gui.OpenPopupAsync<PopupOther>(opener, At(.4f));
            PopupMenu last = Success(Gui.OpenPopupAsync<PopupMenu>(opener, At(.65f)));
            yield return Until(() => middle.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, middle.GetAwaiter().GetResult().Status);
            Success(Gui.OpenHudAsync<HudHints>(Gui));
            Assert.IsTrue(!first);
            Assert.AreEqual(isChild ? 2 : 1, Instances<PopupMenu>().Length);
            Assert.AreSame(last, Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator CancelingBothEntrancesRestoresTheOriginalRegardlessOfOrder(
            [ValueSource(nameof(Flags))] bool shouldCancelMiddleFirst)
        {
            Prefab<PopupMenu>("popup");
            ControlledTransition motion = Prefab<PopupOther>("other").gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldEntrance = true;
            StartGui();
            PopupMenu first = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f)));
            using CancellationTokenSource middleToken = new();
            using CancellationTokenSource lastToken = new();
            UniTask<GuiResult<PopupOther>> middle = Gui.OpenPopupAsync<PopupOther>(Gui, At(.3f), middleToken.Token);
            UniTask<GuiResult<PopupOther>> last = Gui.OpenPopupAsync<PopupOther>(Gui, At(.6f), lastToken.Token);
            if (shouldCancelMiddleFirst)
            {
                middleToken.Cancel();
                Assert.IsFalse(first.GetComponent<Canvas>().enabled);
                lastToken.Cancel();
            }
            else
            {
                lastToken.Cancel();
                middleToken.Cancel();
            }
            Assert.AreEqual(GuiStatus.Canceled, middle.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, last.GetAwaiter().GetResult().Status);
            yield return Until(() => Gui.FocusedInterface == first);
            Assert.IsTrue(first.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator PressOnEnteringChildStaysInsideGroup()
        {
            Mouse mouse = AddDevice<Mouse>();
            Prefab<PopupMenu>("popup");
            PopupOther template = Prefab<PopupOther>("other");
            Button(template);
            template.gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            PopupMenu root = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f)));
            UniTask<GuiResult<PopupOther>> opening = Gui.OpenPopupAsync<PopupOther>(root, At(.6f));
            PopupOther child = Instances<PopupOther>()[0];
            int presses = 0;
            child.GetComponentInChildren<Button>().onClick.AddListener(() => ++presses);
            yield return ClickAt(mouse, child.transform.position);
            Assert.IsTrue(root && child);
            Assert.AreEqual(0, presses);
            child.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => opening.Status.IsCompleted());
            Assert.AreSame(child, Success(opening));
        }

        [UnityTest]
        public IEnumerator CancelDuringReplacementEntranceRestoresExistingPopupAndBackWaitsForExit()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            Prefab<PopupMenu>("popup");
            ControlledTransition transition = Prefab<PopupOther>("other").gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldEntrance = true;
            StartGui();
            PopupMenu root = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f)));
            using CancellationTokenSource token = new();
            UniTask<GuiResult<PopupOther>> replacement = Gui.OpenPopupAsync<PopupOther>(Gui, At(.2f), token.Token);
            yield return Press(keyboard, Key.Escape);
            Assert.IsFalse(replacement.Status.IsCompleted());
            token.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, replacement.GetAwaiter().GetResult().Status);
            yield return Until(() => Gui.FocusedInterface == root);
            Assert.IsTrue(root.GetComponent<Canvas>().enabled);
            transition.shouldHoldEntrance = false;
            transition.shouldHoldExit = true;
            UniTask<GuiResult<PopupOther>> opening = Gui.OpenPopupAsync<PopupOther>(root, At(.25f));
            yield return Until(() => opening.Status.IsCompleted());
            PopupOther child = Success(opening);
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(child.GetComponent<ControlledTransition>().IsExiting);
            yield return Press(keyboard, Key.Escape);
            child.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => !child);
            Assert.AreSame(root, Gui.FocusedInterface);
        }

        [Test]
        public void ReplacingGroupCancelsStillLoadingDescendantsWithoutLosingTheNewResult()
        {
            Prefab<PopupMenu>("popup");
            ControlledLoader loader = new();
            StartGui(loader);
            PopupMenu old = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f)));
            UniTask<GuiResult<PopupOther>> pending = Gui.OpenPopupAsync<PopupOther>(old, At(.25f));
            PopupMenu replacement = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.5f)));
            Assert.AreEqual(GuiStatus.Canceled, pending.GetAwaiter().GetResult().Status);
            Assert.IsTrue(loader.Loads[0].Token.IsCancellationRequested);
            loader.Loads[0].Succeed(Prefab<PopupOther>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.AreSame(replacement, Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator AReplacementEndsAnExitingGroupBeforeItCanBlockTheNewGroup()
        {
            Prefab<PopupMenu>("popup");
            Prefab<PopupOther>("other").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            Prefab<ScreenMenu>("menu");
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            UniTask<GuiResult<PopupOther>> opening = Gui.OpenPopupAsync<PopupOther>(Gui, At(.5f));
            yield return Until(() => opening.Status.IsCompleted());
            PopupOther old = Success(opening);
            old.CloseAsync().Forget();
            PopupMenu replacement = Success(Gui.OpenPopupAsync<PopupMenu>(screen, At(.1f)));
            Assert.AreSame(replacement, Gui.FocusedInterface);
            Assert.IsFalse(old.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator ClosingTheMiddleOwnerDuringReplacementDoesNotResurrectTheOldGroup()
        {
            Prefab<WindowPanel>("panel");
            Prefab<PopupMenu>("popup");
            ControlledTransition motion = Prefab<PopupOther>("other").gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldEntrance = true;
            StartGui();
            WindowPanel owner = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            PopupMenu first = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f)));
            UniTask<GuiResult<PopupOther>> middle = Gui.OpenPopupAsync<PopupOther>(owner, At(.3f));
            motion.shouldHoldEntrance = false;
            UniTask<GuiResult<PopupOther>> last = Gui.OpenPopupAsync<PopupOther>(Gui, At(.6f));
            UniTask close = owner.CloseAsync();
            Assert.IsFalse(first.GetComponent<Canvas>().enabled);
            yield return Until(() => last.Status.IsCompleted() && middle.Status.IsCompleted() && close.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, middle.GetAwaiter().GetResult().Status);
            Assert.AreSame(Success(last), Gui.FocusedInterface);
            yield return null;
            Assert.IsTrue(!first);
        }

        [UnityTest]
        public IEnumerator FailedReplacementAfterOwnerCloseKeepsTheOriginalGroup()
        {
            ControlledLoader loader = new();
            Prefab<PopupMenu>("popup");
            Prefab<WindowPanel>("panel");
            Prefab<PopupOther>("other").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui(loader);
            WindowPanel owner = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            PopupMenu first = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f)));
            PopupMenu child = Success(Gui.OpenPopupAsync<PopupMenu>(first, At(.2f)));
            UniTask<GuiResult<PopupOther>> middle = Gui.OpenPopupAsync<PopupOther>(owner, At(.3f));
            UniTask<GuiResult<PopupCallback>> last = Gui.OpenPopupAsync<PopupCallback, System.Action>(Gui,
                () => throw new System.InvalidOperationException("show"), At(.6f));
            owner.CloseAsync().Forget();
            loader.Loads[0].Succeed(Prefab<PopupCallback>());
            yield return Until(() => last.Status.IsCompleted() && middle.Status.IsCompleted());
            Assert.Throws<System.InvalidOperationException>(() => last.GetAwaiter().GetResult());
            Assert.AreEqual(GuiStatus.Canceled, middle.GetAwaiter().GetResult().Status);
            Assert.IsTrue(first.GetComponent<Canvas>().enabled);
            Assert.AreSame(child, Gui.FocusedInterface);
            Assert.AreEqual(1, loader.Loads[0].Releases);
        }

        [UnityTest]
        public IEnumerator FaultHidingPreviousPopupDoesNotSkipReplacementEntrance()
        {
            Prefab<PopupCallback>("callback");
            Prefab<PopupOther>("other").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            PopupCallback old = Success(Gui.OpenPopupAsync<PopupCallback, System.Action>(Gui, () => { }, At(.1f)));
            old.Hidden += () => throw new System.InvalidOperationException("popup hide fault");
            LogAssert.Expect(LogType.Error, new Regex("popup hide fault"));
            UniTask<GuiResult<PopupOther>> opening = Gui.OpenPopupAsync<PopupOther>(Gui, At(.5f));
            PopupOther replacement = Instances<PopupOther>()[0];
            ControlledTransition motion = replacement.GetComponent<ControlledTransition>();
            Assert.AreEqual(1, motion.Entrances);
            Assert.IsFalse(opening.Status.IsCompleted());
            motion.Complete();
            yield return Until(() => opening.Status.IsCompleted() && !old);
            Assert.AreSame(replacement, Success(opening));
            Assert.AreSame(replacement, Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator ThrowingAfterCancelInShowStillReportsTheOpeningFault()
        {
            Prefab<PopupMenu>("popup");
            Prefab<PopupCallback>("callback");
            StartGui();
            PopupMenu first = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f)));
            using CancellationTokenSource source = new();
            System.Exception fault = new System.InvalidOperationException("fault in show");
            UniTask<GuiResult<PopupCallback>> opening = Gui.OpenPopupAsync<PopupCallback, System.Action>(Gui, () =>
            {
                source.Cancel();
                throw fault;
            }, At(.5f), source.Token);
            yield return Until(() => opening.Status.IsCompleted());
            Assert.AreSame(fault, Assert.Throws<System.InvalidOperationException>(() => opening.GetAwaiter().GetResult()));
            Assert.AreSame(first, Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator DisposeInPointerClickDestroysTheHierarchyAndReleasesContentBeforeReturning()
        {
            Mouse mouse = AddDevice<Mouse>();
            ControlledLoader loader = new();
            PopupMenu template = Prefab<PopupMenu>();
            Button(template);
            StartGui(loader);
            UniTask<GuiResult<PopupMenu>> opening = Gui.OpenPopupAsync<PopupMenu>(Gui, At(.2f));
            loader.Loads[0].Succeed(template);
            PopupMenu menu = Success(opening);
            Transform root = menu.transform.root;
            UniTask<GuiResult<PopupOther>> pending = Gui.OpenPopupAsync<PopupOther>(menu, At(.5f));
            bool wasDestroyed = false;
            int releases = 0;
            bool wasCanceled = false;
            menu.GetComponentInChildren<Button>().onClick.AddListener(() =>
            {
                Gui.Dispose();
                wasDestroyed = !menu && !root;
                releases = loader.Loads[0].Releases;
                wasCanceled = pending.Status.IsCompleted() && loader.Loads[1].Token.IsCancellationRequested;
            });
            yield return ClickAt(mouse, menu.transform.position);
            Assert.IsTrue(wasDestroyed);
            Assert.AreEqual(1, releases);
            Assert.IsTrue(wasCanceled);
            Assert.AreEqual(GuiStatus.Canceled, pending.GetAwaiter().GetResult().Status);
            loader.Loads[1].Succeed(Prefab<PopupOther>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.AreEqual(1, loader.Loads[1].Releases);
        }

        [UnityTest]
        public IEnumerator AQuickOutsidePressAfterChildExitClosesTheGroupWithoutClickingThrough(
            [ValueSource(nameof(Flags))] bool isTouch)
        {
            Mouse mouse = AddDevice<Mouse>();
            Touchscreen touch = AddDevice<Touchscreen>();
            Button(Prefab<ScreenMenu>("menu"));
            Prefab<PopupMenu>("popup");
            ControlledTransition motion = Prefab<PopupOther>("other").gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldExit = true;
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            int clicks = 0;
            screen.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            PopupMenu root = Success(Gui.OpenPopupAsync<PopupMenu>(screen, At(.1f)));
            UniTask<GuiResult<PopupOther>> opening = Gui.OpenPopupAsync<PopupOther>(root, At(.7f));
            yield return Until(() => opening.Status.IsCompleted());
            PopupOther child = Success(opening);
            UniTask close = child.CloseAsync();
            yield return ClickAt(mouse, child.transform.position);
            Assert.IsTrue(root && child);
            child.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => close.Status.IsCompleted());
            if (isTouch)
            {
                TouchState state = new TouchState { touchId = 7, position = root.transform.position, phase = TouchPhase.Began };
                InputSystem.QueueStateEvent(touch, state);
                yield return null;
                state.position = screen.transform.position;
                state.phase = TouchPhase.Moved;
                InputSystem.QueueStateEvent(touch, state);
                yield return null;
                state.phase = TouchPhase.Ended;
                InputSystem.QueueStateEvent(touch, state);
                yield return null;
                Assert.IsTrue(root);
                state.touchId = 8;
                state.phase = TouchPhase.Began;
                InputSystem.QueueStateEvent(touch, state);
                state.phase = TouchPhase.Ended;
                InputSystem.QueueStateEvent(touch, state);
            }
            else
            {
                MouseState state = new MouseState { position = screen.transform.position };
                InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
                InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
            }
            yield return null;
            yield return null;
            Assert.IsTrue(!root);
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator ParentPressPrunesChildrenAndOutsidePressNeverReachesScreen()
        {
            Mouse mouse = AddDevice<Mouse>();
            Button(Prefab<PopupMenu>("popup"));
            Button(Prefab<ScreenMenu>("menu"));
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            int behind = 0;
            screen.GetComponentInChildren<Button>().onClick.AddListener(() => ++behind);
            PopupMenu root = Success(Gui.OpenPopupAsync<PopupMenu>(screen, At(.1f)));
            PopupMenu child = Success(Gui.OpenPopupAsync<PopupMenu>(root, At(.25f)));
            PopupMenu last = Success(Gui.OpenPopupAsync<PopupMenu>(child, At(.75f)));
            int clicks = 0;
            root.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            yield return null;
            yield return ClickAt(mouse, root.transform.position);
            Assert.AreEqual(1, clicks);
            Assert.IsTrue(!child && !last);
            Assert.AreSame(root, Gui.FocusedInterface);
            child = Success(Gui.OpenPopupAsync<PopupMenu>(root, At(.25f)));
            last = Success(Gui.OpenPopupAsync<PopupMenu>(child, At(.75f)));
            yield return Click(mouse);
            Assert.AreEqual(0, behind);
            Assert.IsTrue(!root && !child && !last);
            yield return Click(mouse);
            Assert.AreEqual(1, behind);
        }

        [UnityTest]
        public IEnumerator PopupCoversEarlierWindowAndDialogPressPreservesBlockedGroup()
        {
            Mouse mouse = AddDevice<Mouse>();
            Prefab<ScreenMenu>("menu");
            Button(Prefab<WindowPanel>("panel"));
            Prefab<PopupMenu>("popup");
            Button(Prefab<DialogConfirm>("confirm"));
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            PopupMenu root = Success(Gui.OpenPopupAsync<PopupMenu>(screen, At(.1f)));
            Assert.Less(Order(screen), Order(root));
            Assert.Greater(Order(root), Order(window));
            int windowClicks = 0;
            window.GetComponentInChildren<Button>().onClick.AddListener(() => ++windowClicks);
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(root));
            Assert.Less(Order(root), Order(dialog));
            int presses = 0;
            dialog.GetComponentInChildren<Button>().onClick.AddListener(() => ++presses);
            UniTask<GuiResult<bool>> choice = dialog.WaitAsync();
            yield return Click(mouse);
            Assert.AreEqual(1, presses);
            Assert.IsTrue(root && dialog);
            Assert.IsFalse(choice.Status.IsCompleted());
            dialog.Confirm();
            yield return Until(() => choice.Status.IsCompleted());
            Assert.IsTrue(Success(choice));
            yield return ClickAt(mouse, window.transform.position);
            Assert.IsTrue(!root);
            Assert.AreEqual(0, windowClicks);
            Assert.AreSame(window, Gui.FocusedInterface);
            yield return ClickAt(mouse, window.transform.position);
            Assert.AreEqual(1, windowClicks);
            DialogConfirm owner = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui));
            PopupMenu menu = Success(Gui.OpenPopupAsync<PopupMenu>(owner, At(.2f)));
            DialogConfirm front = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui));
            Assert.Less(Order(owner), Order(menu));
            Assert.Less(Order(menu), Order(front));
            yield return Click(mouse);
            Assert.IsTrue(menu);
        }

        [UnityTest]
        public IEnumerator ReplacementPrunesOnlyTheChildBranchAndIncludesHiddenGroups()
        {
            Prefab<ScreenMenu>("menu");
            Prefab<ScreenMap>("map");
            Prefab<PopupMenu>("popup");
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            PopupMenu root = Success(Gui.OpenPopupAsync<PopupMenu>(screen, At(.1f)));
            PopupMenu child = Success(Gui.OpenPopupAsync<PopupMenu>(root, At(.25f)));
            PopupMenu last = Success(Gui.OpenPopupAsync<PopupMenu>(child, At(.75f)));
            PopupMenu other = Success(Gui.OpenPopupAsync<PopupMenu>(root, At(.4f)));
            yield return null;
            Assert.IsTrue(!child && !last && root && other);
            Success(Gui.OpenScreenAsync<ScreenMap, int>(1));
            Assert.IsFalse(root.GetComponent<Canvas>().enabled);
            Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.6f)));
            yield return null;
            Assert.IsTrue(!root && !other);
        }

        [UnityTest]
        public IEnumerator FailureAndCancellationKeepTheCurrentGroupAndBackRestoresEachSelection()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            Button(Prefab<PopupMenu>("popup"));
            ControlledLoader loader = new();
            StartGui(loader);
            PopupMenu root = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, At(.1f)));
            PopupMenu child = Success(Gui.OpenPopupAsync<PopupMenu>(root, At(.25f)));
            PopupMenu last = Success(Gui.OpenPopupAsync<PopupMenu>(child, At(.75f)));
            UniTask<GuiResult<PopupOther>> failed = Gui.OpenPopupAsync<PopupOther>(Gui, At(.1f));
            loader.Loads[0].Fail("offline", 1);
            Assert.AreEqual(GuiStatus.Failed, failed.GetAwaiter().GetResult().Status);
            using CancellationTokenSource source = new();
            UniTask<GuiResult<PopupOther>> canceled = Gui.OpenPopupAsync<PopupOther>(Gui, At(.1f), source.Token);
            source.Cancel();
            loader.Loads[1].Succeed(Prefab<PopupOther>());
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            foreach (PopupMenu popup in new[] { last, child, root })
            {
                Assert.AreSame(popup, Gui.FocusedInterface);
                Assert.AreSame(popup.GetComponentInChildren<Button>().gameObject, Events.currentSelectedGameObject);
                yield return Press(keyboard, Key.Escape);
                Assert.IsTrue(!popup);
            }
        }
    }

    [GuiContent("callback")]
    public sealed class PopupCallback : PopupBase<System.Action>
    {
        public event System.Action Hidden;

        private System.Action onShow;

        protected override void OnParameters(System.Action parameter) => onShow = parameter;
        protected override void OnShow() => onShow();
        protected override void OnHide() => Hidden?.Invoke();
    }

    [GuiContent("popup")]
    public sealed class PopupMenu : PopupBase { }

    [GuiContent("other")]
    public sealed class PopupOther : PopupBase { }
}
