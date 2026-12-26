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
            Prefab<MenuPopup>("popup");
            Button(Prefab<ConfirmDialog>("confirm"));
            ControlledLoader loader = new();
            StartGui(loader);
            MenuPopup root = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f)));
            ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(root));
            int clicks = 0;
            dialog.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            Assert.Less(Order(root), Order(dialog));
            yield return Click(mouse);
            Assert.AreEqual(1, clicks);
            Assert.IsTrue(root && dialog);
            UniTask<GuiResult<OtherPopup>> failed = Gui.OpenPopupAsync<OtherPopup>(dialog, At(.75f));
            Assert.IsTrue(root.GetComponent<Canvas>().enabled);
            loader.Loads[0].Fail("offline", 1);
            Assert.AreEqual(GuiStatus.Failed, failed.GetAwaiter().GetResult().Status);
            Assert.IsTrue(root.GetComponent<Canvas>().enabled);
            MenuPopup next = Success(Gui.OpenPopupAsync<MenuPopup>(dialog, At(.75f)));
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
            Prefab<MenuPopup>("popup");
            SnackbarPrefab();
            StartGui();
            MenuPopup root = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f)));
            MenuPopup child = Success(Gui.OpenPopupAsync<MenuPopup>(root, At(.25f)));
            UndoSnackbar bar = Success(Gui.OpenSnackbarAsync<UndoSnackbar>(child));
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
            Prefab<MenuScreen>("menu");
            Prefab<MenuPopup>("popup");
            Button(Prefab<PanelWindow>("panel"));
            StartGui();
            IGuiOpener opener = isScreenOwned ? Success(Gui.OpenScreenAsync<MenuScreen>()) : Gui;
            MenuPopup menu = Success(Gui.OpenPopupAsync<MenuPopup>(opener, At(.1f)));
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(menu));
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
            Prefab<MenuPopup>("popup");
            Prefab<OtherPopup>("other").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            Prefab<HintsHud>("hints");
            StartGui();
            IGuiOpener opener = isChild ? Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f))) : Gui;
            MenuPopup first = Success(Gui.OpenPopupAsync<MenuPopup>(opener, At(.25f)));
            UniTask<GuiResult<OtherPopup>> middle = Gui.OpenPopupAsync<OtherPopup>(opener, At(.4f));
            MenuPopup last = Success(Gui.OpenPopupAsync<MenuPopup>(opener, At(.65f)));
            yield return Until(() => middle.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, middle.GetAwaiter().GetResult().Status);
            Success(Gui.OpenHudAsync<HintsHud>(Gui));
            Assert.IsTrue(!first);
            Assert.AreEqual(isChild ? 2 : 1, Instances<MenuPopup>().Length);
            Assert.AreSame(last, Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator CancelingBothEntrancesRestoresTheOriginalRegardlessOfOrder(
            [ValueSource(nameof(Flags))] bool shouldCancelMiddleFirst)
        {
            Prefab<MenuPopup>("popup");
            ControlledTransition motion = Prefab<OtherPopup>("other").gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldEntrance = true;
            StartGui();
            MenuPopup first = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f)));
            using CancellationTokenSource middleToken = new();
            using CancellationTokenSource lastToken = new();
            UniTask<GuiResult<OtherPopup>> middle = Gui.OpenPopupAsync<OtherPopup>(Gui, At(.3f), middleToken.Token);
            UniTask<GuiResult<OtherPopup>> last = Gui.OpenPopupAsync<OtherPopup>(Gui, At(.6f), lastToken.Token);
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
            Prefab<MenuPopup>("popup");
            OtherPopup template = Prefab<OtherPopup>("other");
            Button(template);
            template.gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            MenuPopup root = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f)));
            UniTask<GuiResult<OtherPopup>> opening = Gui.OpenPopupAsync<OtherPopup>(root, At(.6f));
            OtherPopup child = Instances<OtherPopup>()[0];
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
            Prefab<MenuPopup>("popup");
            ControlledTransition transition = Prefab<OtherPopup>("other").gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldEntrance = true;
            StartGui();
            MenuPopup root = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f)));
            using CancellationTokenSource token = new();
            UniTask<GuiResult<OtherPopup>> replacement = Gui.OpenPopupAsync<OtherPopup>(Gui, At(.2f), token.Token);
            yield return Press(keyboard, Key.Escape);
            Assert.IsFalse(replacement.Status.IsCompleted());
            token.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, replacement.GetAwaiter().GetResult().Status);
            yield return Until(() => Gui.FocusedInterface == root);
            Assert.IsTrue(root.GetComponent<Canvas>().enabled);
            transition.shouldHoldEntrance = false;
            transition.shouldHoldExit = true;
            UniTask<GuiResult<OtherPopup>> opening = Gui.OpenPopupAsync<OtherPopup>(root, At(.25f));
            yield return Until(() => opening.Status.IsCompleted());
            OtherPopup child = Success(opening);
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
            Prefab<MenuPopup>("popup");
            ControlledLoader loader = new();
            StartGui(loader);
            MenuPopup old = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f)));
            UniTask<GuiResult<OtherPopup>> pending = Gui.OpenPopupAsync<OtherPopup>(old, At(.25f));
            MenuPopup replacement = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.5f)));
            Assert.AreEqual(GuiStatus.Canceled, pending.GetAwaiter().GetResult().Status);
            Assert.IsTrue(loader.Loads[0].Token.IsCancellationRequested);
            loader.Loads[0].Succeed(Prefab<OtherPopup>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.AreSame(replacement, Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator AReplacementEndsAnExitingGroupBeforeItCanBlockTheNewGroup()
        {
            Prefab<MenuPopup>("popup");
            Prefab<OtherPopup>("other").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            Prefab<MenuScreen>("menu");
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            UniTask<GuiResult<OtherPopup>> opening = Gui.OpenPopupAsync<OtherPopup>(Gui, At(.5f));
            yield return Until(() => opening.Status.IsCompleted());
            OtherPopup old = Success(opening);
            old.CloseAsync().Forget();
            MenuPopup replacement = Success(Gui.OpenPopupAsync<MenuPopup>(screen, At(.1f)));
            Assert.AreSame(replacement, Gui.FocusedInterface);
            Assert.IsFalse(old.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator ClosingTheMiddleOwnerDuringReplacementDoesNotResurrectTheOldGroup()
        {
            Prefab<PanelWindow>("panel");
            Prefab<MenuPopup>("popup");
            ControlledTransition motion = Prefab<OtherPopup>("other").gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldEntrance = true;
            StartGui();
            PanelWindow owner = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            MenuPopup first = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f)));
            UniTask<GuiResult<OtherPopup>> middle = Gui.OpenPopupAsync<OtherPopup>(owner, At(.3f));
            motion.shouldHoldEntrance = false;
            UniTask<GuiResult<OtherPopup>> last = Gui.OpenPopupAsync<OtherPopup>(Gui, At(.6f));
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
            Prefab<MenuPopup>("popup");
            Prefab<PanelWindow>("panel");
            Prefab<OtherPopup>("other").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui(loader);
            PanelWindow owner = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            MenuPopup first = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f)));
            MenuPopup child = Success(Gui.OpenPopupAsync<MenuPopup>(first, At(.2f)));
            UniTask<GuiResult<OtherPopup>> middle = Gui.OpenPopupAsync<OtherPopup>(owner, At(.3f));
            UniTask<GuiResult<CallbackPopup>> last = Gui.OpenPopupAsync<CallbackPopup, System.Action>(Gui,
                () => throw new System.InvalidOperationException("show"), At(.6f));
            owner.CloseAsync().Forget();
            loader.Loads[0].Succeed(Prefab<CallbackPopup>());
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
            Prefab<CallbackPopup>("callback");
            Prefab<OtherPopup>("other").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            CallbackPopup old = Success(Gui.OpenPopupAsync<CallbackPopup, System.Action>(Gui, () => { }, At(.1f)));
            old.Hidden += () => throw new System.InvalidOperationException("popup hide fault");
            LogAssert.Expect(LogType.Error, new Regex("popup hide fault"));
            UniTask<GuiResult<OtherPopup>> opening = Gui.OpenPopupAsync<OtherPopup>(Gui, At(.5f));
            OtherPopup replacement = Instances<OtherPopup>()[0];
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
            Prefab<MenuPopup>("popup");
            Prefab<CallbackPopup>("callback");
            StartGui();
            MenuPopup first = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f)));
            using CancellationTokenSource source = new();
            System.Exception fault = new System.InvalidOperationException("fault in show");
            UniTask<GuiResult<CallbackPopup>> opening = Gui.OpenPopupAsync<CallbackPopup, System.Action>(Gui, () =>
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
            MenuPopup template = Prefab<MenuPopup>();
            Button(template);
            StartGui(loader);
            UniTask<GuiResult<MenuPopup>> opening = Gui.OpenPopupAsync<MenuPopup>(Gui, At(.2f));
            loader.Loads[0].Succeed(template);
            MenuPopup menu = Success(opening);
            Transform root = menu.transform.root;
            UniTask<GuiResult<OtherPopup>> pending = Gui.OpenPopupAsync<OtherPopup>(menu, At(.5f));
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
            loader.Loads[1].Succeed(Prefab<OtherPopup>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.AreEqual(1, loader.Loads[1].Releases);
        }

        [UnityTest]
        public IEnumerator AQuickOutsidePressAfterChildExitClosesTheGroupWithoutClickingThrough(
            [ValueSource(nameof(Flags))] bool isTouch)
        {
            Mouse mouse = AddDevice<Mouse>();
            Touchscreen touch = AddDevice<Touchscreen>();
            Button(Prefab<MenuScreen>("menu"));
            Prefab<MenuPopup>("popup");
            ControlledTransition motion = Prefab<OtherPopup>("other").gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldExit = true;
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            int clicks = 0;
            screen.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            MenuPopup root = Success(Gui.OpenPopupAsync<MenuPopup>(screen, At(.1f)));
            UniTask<GuiResult<OtherPopup>> opening = Gui.OpenPopupAsync<OtherPopup>(root, At(.7f));
            yield return Until(() => opening.Status.IsCompleted());
            OtherPopup child = Success(opening);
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
            Button(Prefab<MenuPopup>("popup"));
            Button(Prefab<MenuScreen>("menu"));
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            int behind = 0;
            screen.GetComponentInChildren<Button>().onClick.AddListener(() => ++behind);
            MenuPopup root = Success(Gui.OpenPopupAsync<MenuPopup>(screen, At(.1f)));
            MenuPopup child = Success(Gui.OpenPopupAsync<MenuPopup>(root, At(.25f)));
            MenuPopup last = Success(Gui.OpenPopupAsync<MenuPopup>(child, At(.75f)));
            int clicks = 0;
            root.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            yield return null;
            yield return ClickAt(mouse, root.transform.position);
            Assert.AreEqual(1, clicks);
            Assert.IsTrue(!child && !last);
            Assert.AreSame(root, Gui.FocusedInterface);
            child = Success(Gui.OpenPopupAsync<MenuPopup>(root, At(.25f)));
            last = Success(Gui.OpenPopupAsync<MenuPopup>(child, At(.75f)));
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
            Prefab<MenuScreen>("menu");
            Button(Prefab<PanelWindow>("panel"));
            Prefab<MenuPopup>("popup");
            Button(Prefab<ConfirmDialog>("confirm"));
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            MenuPopup root = Success(Gui.OpenPopupAsync<MenuPopup>(screen, At(.1f)));
            Assert.Less(Order(screen), Order(root));
            Assert.Greater(Order(root), Order(window));
            int windowClicks = 0;
            window.GetComponentInChildren<Button>().onClick.AddListener(() => ++windowClicks);
            ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(root));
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
            ConfirmDialog owner = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui));
            MenuPopup menu = Success(Gui.OpenPopupAsync<MenuPopup>(owner, At(.2f)));
            ConfirmDialog front = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui));
            Assert.Less(Order(owner), Order(menu));
            Assert.Less(Order(menu), Order(front));
            yield return Click(mouse);
            Assert.IsTrue(menu);
        }

        [UnityTest]
        public IEnumerator ReplacementPrunesOnlyTheChildBranchAndIncludesHiddenGroups()
        {
            Prefab<MenuScreen>("menu");
            Prefab<MapScreen>("map");
            Prefab<MenuPopup>("popup");
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            MenuPopup root = Success(Gui.OpenPopupAsync<MenuPopup>(screen, At(.1f)));
            MenuPopup child = Success(Gui.OpenPopupAsync<MenuPopup>(root, At(.25f)));
            MenuPopup last = Success(Gui.OpenPopupAsync<MenuPopup>(child, At(.75f)));
            MenuPopup other = Success(Gui.OpenPopupAsync<MenuPopup>(root, At(.4f)));
            yield return null;
            Assert.IsTrue(!child && !last && root && other);
            Success(Gui.OpenScreenAsync<MapScreen, int>(1));
            Assert.IsFalse(root.GetComponent<Canvas>().enabled);
            Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.6f)));
            yield return null;
            Assert.IsTrue(!root && !other);
        }

        [UnityTest]
        public IEnumerator FailureAndCancellationKeepTheCurrentGroupAndBackRestoresEachSelection()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            Button(Prefab<MenuPopup>("popup"));
            ControlledLoader loader = new();
            StartGui(loader);
            MenuPopup root = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, At(.1f)));
            MenuPopup child = Success(Gui.OpenPopupAsync<MenuPopup>(root, At(.25f)));
            MenuPopup last = Success(Gui.OpenPopupAsync<MenuPopup>(child, At(.75f)));
            UniTask<GuiResult<OtherPopup>> failed = Gui.OpenPopupAsync<OtherPopup>(Gui, At(.1f));
            loader.Loads[0].Fail("offline", 1);
            Assert.AreEqual(GuiStatus.Failed, failed.GetAwaiter().GetResult().Status);
            using CancellationTokenSource source = new();
            UniTask<GuiResult<OtherPopup>> canceled = Gui.OpenPopupAsync<OtherPopup>(Gui, At(.1f), source.Token);
            source.Cancel();
            loader.Loads[1].Succeed(Prefab<OtherPopup>());
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            foreach (MenuPopup popup in new[] { last, child, root })
            {
                Assert.AreSame(popup, Gui.FocusedInterface);
                Assert.AreSame(popup.GetComponentInChildren<Button>().gameObject, Events.currentSelectedGameObject);
                yield return Press(keyboard, Key.Escape);
                Assert.IsTrue(!popup);
            }
        }
    }

    [GuiContent("callback")]
    public sealed class CallbackPopup : PopupBase<System.Action>
    {
        public event System.Action Hidden;

        private System.Action onShow;

        protected override void OnParameters(System.Action parameter) => onShow = parameter;
        protected override void OnShow() => onShow();
        protected override void OnHide() => Hidden?.Invoke();
    }

    [GuiContent("popup")]
    public sealed class MenuPopup : PopupBase { }

    [GuiContent("other")]
    public sealed class OtherPopup : PopupBase { }
}
