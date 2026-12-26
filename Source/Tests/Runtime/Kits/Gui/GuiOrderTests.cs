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
    public sealed class GuiOrderTests : OverlayFixture
    {
        private static readonly bool[] Flags = { false, true };

        [UnityTest]
        public IEnumerator WindowOpenedByDialogReceivesClickAndOutlivesDialog(
            [ValueSource(nameof(Flags))] bool isGuiOwned, [ValueSource(nameof(Flags))] bool isBlocking)
        {
            Mouse mouse = AddDevice<Mouse>();
            Prefab<ScreenMenu>("menu");
            Prefab<DialogConfirm>("confirm");
            Button(Prefab<WindowPanel>("panel"));
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(isGuiOwned ? Gui : screen));
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(dialog, isBlocking: isBlocking));
            int clicks = 0;
            window.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            Assert.Greater(Order(window), Order(dialog));
            yield return Click(mouse);
            Assert.AreEqual(1, clicks);
            Assert.AreSame(window, Gui.FocusedInterface);
            dialog.CloseAsync().Forget();
            yield return Until(() => !dialog);
            Assert.IsTrue(window);
        }

        [UnityTest]
        public IEnumerator PressingOwnerRaisesBothWindowsAndReopeningMovesWholeBranch(
            [ValueSource(nameof(Flags))] bool isBlocking)
        {
            Mouse mouse = AddDevice<Mouse>();
            Button(Prefab<WindowSettings>("settings"));
            Prefab<WindowPanel>("panel");
            Prefab<PopupMenu>("popup");
            StartGui();
            WindowSettings owner = Success(Gui.OpenWindowAsync<WindowSettings, int>(Gui, 1, isBlocking: isBlocking));
            WindowPanel child = Success(Gui.OpenWindowAsync<WindowPanel>(owner));
            ((RectTransform)child.transform).anchoredPosition = Vector2.right * 150;
            int clicks = 0;
            owner.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            yield return Click(mouse);
            Assert.AreEqual(1, clicks);
            Assert.AreSame(owner, Gui.FocusedInterface);
            Assert.Less(Order(owner), Order(child));
            WindowPanel other = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            ((RectTransform)other.transform).anchoredPosition = Vector2.left * 150;
            yield return Click(mouse);
            Assert.AreEqual(2, clicks);
            Assert.AreSame(owner, Gui.FocusedInterface);
            Assert.Less(Order(other), Order(owner));
            Assert.Less(Order(owner), Order(child));

            PopupMenu popup = Success(Gui.OpenPopupAsync<PopupMenu>(child, new PopupPlacement(Vector2.zero)));
            WindowPanel front = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            Assert.Greater(Order(front), Order(popup));
            Assert.AreSame(owner, Success(Gui.OpenWindowAsync<WindowSettings, int>(front, 2, isBlocking: isBlocking)));
            Assert.Less(Order(front), Order(owner));
            Assert.Less(Order(owner), Order(child));
            Assert.Less(Order(child), Order(popup));
        }

        [UnityTest]
        public IEnumerator ScreenDialogAndPopupTakeFocusWithoutRaising()
        {
            Mouse mouse = AddDevice<Mouse>();
            Button(Prefab<ScreenMenu>("menu"));
            Button(Prefab<DialogConfirm>("confirm"));
            Button(Prefab<PopupMenu>("popup"));
            Prefab<WindowPanel>("panel");
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            ((RectTransform)window.transform).anchoredPosition = Vector2.right * 150;
            yield return PressBehindWindow(screen, window);

            DialogConfirm first = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui));
            DialogConfirm second = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(screen));
            Assert.Less(Order(first), Order(second));
            window = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            ((RectTransform)window.transform).anchoredPosition = Vector2.right * 150;
            yield return PressBehindWindow(second, window);

            PopupMenu popup = Success(Gui.OpenPopupAsync<PopupMenu>(second, new PopupPlacement(Vector2.zero)));
            window = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            yield return PressBehindWindow(popup, window);

            IEnumerator PressBehindWindow(GuiInterface view, WindowPanel front)
            {
                Assert.Less(Order(view), Order(front));
                Assert.AreSame(front, Gui.FocusedInterface);
                int clicks = 0;
                view.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
                yield return ClickAt(mouse, view.transform.position);
                Assert.AreEqual(1, clicks);
                Assert.AreSame(view, Gui.FocusedInterface);
                Assert.Less(Order(view), Order(front));
            }
        }

        [UnityTest]
        public IEnumerator ScreenRestorePreservesOrderIncludingHiddenCreationsAndPendingWindow()
        {
            ControlledLoader loader = new();
            Prefab<ScreenMenu>("menu");
            Prefab<ScreenMap>("map");
            Prefab<WindowPanel>("panel");
            Prefab<DialogConfirm>("confirm");
            StartGui(loader);
            ScreenMenu menu = Success(Gui.OpenScreenAsync<ScreenMenu>());
            DialogConfirm first = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(menu));
            WindowPanel panel = Success(Gui.OpenWindowAsync<WindowPanel>(menu));
            ScreenMap map = Success(Gui.OpenScreenAsync<ScreenMap, int>(1));
            Assert.IsFalse(panel.GetComponent<Canvas>().enabled);
            UniTask<GuiResult<WindowSettings>> pending = Gui.OpenWindowAsync<WindowSettings, int>(menu, 1);
            DialogConfirm hidden = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(menu));
            loader.Loads[0].Succeed(Prefab<WindowSettings>());
            WindowSettings slow = Success(pending);
            Assert.IsFalse(hidden.GetComponent<Canvas>().enabled);
            Assert.IsFalse(slow.GetComponent<Canvas>().enabled);
            WindowPanel other = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            map.CloseAsync().Forget();
            yield return Until(() => !map);
            Assert.IsTrue(hidden.GetComponent<Canvas>().enabled);
            Assert.IsTrue(slow.GetComponent<Canvas>().enabled);
            Assert.Less(Order(first), Order(panel));
            Assert.Less(Order(panel), Order(slow));
            Assert.Less(Order(slow), Order(hidden));
            Assert.Less(Order(hidden), Order(other));
        }

        [UnityTest]
        public IEnumerator DialogStaysInFrontWhenItsWindowReopensAndClosesWithIt(
            [ValueSource(nameof(Flags))] bool isGuiOwned, [ValueSource(nameof(Flags))] bool isBlocking)
        {
            Prefab<ScreenMenu>("menu");
            Prefab<WindowSettings>("settings");
            Prefab<WindowPanel>("panel");
            Prefab<DialogConfirm>("confirm");
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            IGuiOpener opener = isGuiOwned ? Gui : screen;
            WindowSettings owner = Success(Gui.OpenWindowAsync<WindowSettings, int>(opener, 1, isBlocking: isBlocking));
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(owner));
            Assert.Greater(Order(dialog), Order(owner));
            Assert.AreSame(dialog, Gui.FocusedInterface);
            WindowPanel other = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            Assert.AreSame(owner, Success(Gui.OpenWindowAsync<WindowSettings, int>(opener, 2, isBlocking: isBlocking)));
            Assert.Less(Order(other), Order(owner));
            Assert.Less(Order(owner), Order(dialog));
            Assert.AreSame(dialog, Gui.FocusedInterface);
            owner.CloseAsync().Forget();
            yield return Until(() => !owner);
            Assert.IsTrue(!dialog && other);
        }

        [Test]
        public void SlowWindowStaysBehindNewBlockerButSlowPopupStaysAboveReopenedOwner(
            [Values] bool isDialog)
        {
            ControlledLoader loader = new();
            Prefab<WindowSettings>("settings");
            Prefab<DialogConfirm>("confirm");
            StartGui(loader);
            UniTask<GuiResult<WindowPanel>> pending = Gui.OpenWindowAsync<WindowPanel>(Gui);
            GuiInterface blocker = isDialog
                ? Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui))
                : Success(Gui.OpenWindowAsync<WindowSettings, int>(Gui, 1, isBlocking: true));
            loader.Loads[0].Succeed(Prefab<WindowPanel>());
            Assert.Less(Order(Success(pending)), Order(blocker));
            Assert.AreSame(blocker, Gui.FocusedInterface);

            WindowSettings owner = Success(Gui.OpenWindowAsync<WindowSettings, int>(Gui, 2, isBlocking: true));
            UniTask<GuiResult<PopupMenu>> popup = Gui.OpenPopupAsync<PopupMenu>(owner, new PopupPlacement(Vector2.zero));
            Success(Gui.OpenWindowAsync<WindowSettings, int>(Gui, 3, isBlocking: true));
            loader.Loads[1].Succeed(Prefab<PopupMenu>());
            Assert.Greater(Order(Success(popup)), Order(owner));
        }

        [UnityTest]
        public IEnumerator WorldHudScreenFloatingNotificationsAndTooltipKeepTheirLayers()
        {
            Mouse mouse = AddDevice<Mouse>();
            Config.TooltipDelay = 0;
            Prefab<CalloutHint>("hint");
            Prefab<HudMeter>("meter");
            Prefab<ScreenMenu>("menu");
            Prefab<ToastSlow>("slow");
            SnackbarPrefab();
            Prefab<TooltipHelp>("help");
            Button(Prefab<WindowPanel>("panel")).gameObject.AddComponent<UiTooltipTrigger>();
            StartGui();
            Gui.CalloutCamera = Child<Camera>(Events, "Camera_World");
            Transform target = Child<Transform>(Events, "Target_World");
            target.position = Vector3.forward * 10;
            ToastSlow toast = Success(Gui.OpenToastAsync<ToastSlow>(Gui, 10));
            SnackbarUndo bar = Success(Gui.OpenSnackbarAsync<SnackbarUndo>(Gui, 10));
            WindowPanel panel = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            HudMeter hud = Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 1));
            CalloutHint hint = Success(Gui.OpenCalloutAsync<CalloutHint>(Gui, target));
            panel.GetComponentInChildren<UiTooltipTrigger>().Configure<TooltipHelp>();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = panel.transform.position });
            yield return Until(() => Instances<TooltipHelp>().Length == 1);
            TooltipHelp tooltip = Instances<TooltipHelp>()[0];
            Assert.Less(Order(hint), Order(hud));
            Assert.Less(Order(hud), Order(screen));
            Assert.Less(Order(screen), Order(panel));
            Assert.Less(Order(panel), Order(toast));
            Assert.Less(Order(panel), Order(bar));
            Assert.Less(Order(toast), Order(tooltip));
            Assert.Less(Order(bar), Order(tooltip));
            UniTask<GuiResult> wait = tooltip.WaitForCloseAsync();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.one });
            yield return Until(() => wait.Status.IsCompleted());
            Assert.IsTrue(!tooltip);
            Assert.AreEqual(GuiStatus.Succeeded, wait.GetAwaiter().GetResult().Status);
        }

        [Test]
        public void LastUncanceledRequestPlacesSharedWindowBetweenNewerAndOlderDialogs()
        {
            ControlledLoader loader = new();
            Prefab<DialogPrompt>("prompt");
            StartGui(loader);
            UniTask<GuiResult<WindowSettings>> first = Gui.OpenWindowAsync<WindowSettings, int>(Gui, 1);
            DialogPrompt earlier = Success(Gui.OpenDialogAsync<DialogPrompt, int>(Gui));
            UniTask<GuiResult<WindowSettings>> second = Gui.OpenWindowAsync<WindowSettings, int>(Gui, 2);
            DialogPrompt later = Success(Gui.OpenDialogAsync<DialogPrompt, int>(Gui));
            using CancellationTokenSource token = new();
            UniTask<GuiResult<WindowSettings>> third = Gui.OpenWindowAsync<WindowSettings, int>(
                Gui, 3, cancellationToken: token.Token);
            token.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, third.GetAwaiter().GetResult().Status);
            loader.Loads[0].Succeed(Prefab<WindowSettings>());
            WindowSettings window = Success(first);
            Assert.AreSame(window, Success(second));
            Assert.Less(Order(earlier), Order(window));
            Assert.Less(Order(window), Order(later));
            Assert.AreSame(later, Gui.FocusedInterface);
        }

        [Test]
        public void RaisingHudLeavesOwnedWindowsInPlace()
        {
            Prefab<HudHints>("hints");
            Prefab<HudMeter>("meter");
            Prefab<WindowPanel>("panel");
            StartGui();
            HudHints hints = Success(Gui.OpenHudAsync<HudHints>(Gui));
            HudMeter meter = Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 1));
            WindowPanel child = Success(Gui.OpenWindowAsync<WindowPanel>(hints));
            WindowPanel front = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            Assert.Less(Order(hints), Order(meter));
            Success(Gui.OpenHudAsync<HudHints>(Gui));
            Assert.Less(Order(meter), Order(hints));
            Assert.Less(Order(hints), Order(child));
            Assert.Less(Order(child), Order(front));
        }
    }
}
