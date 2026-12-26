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
            Prefab<MenuScreen>("menu");
            Prefab<ConfirmDialog>("confirm");
            Button(Prefab<PanelWindow>("panel"));
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(isGuiOwned ? Gui : screen));
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(dialog, isBlocking: isBlocking));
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
            Button(Prefab<SettingsWindow>("settings"));
            Prefab<PanelWindow>("panel");
            Prefab<MenuPopup>("popup");
            StartGui();
            SettingsWindow owner = Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 1, isBlocking: isBlocking));
            PanelWindow child = Success(Gui.OpenWindowAsync<PanelWindow>(owner));
            ((RectTransform)child.transform).anchoredPosition = Vector2.right * 150;
            int clicks = 0;
            owner.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            yield return Click(mouse);
            Assert.AreEqual(1, clicks);
            Assert.AreSame(owner, Gui.FocusedInterface);
            Assert.Less(Order(owner), Order(child));
            PanelWindow other = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            ((RectTransform)other.transform).anchoredPosition = Vector2.left * 150;
            yield return Click(mouse);
            Assert.AreEqual(2, clicks);
            Assert.AreSame(owner, Gui.FocusedInterface);
            Assert.Less(Order(other), Order(owner));
            Assert.Less(Order(owner), Order(child));

            MenuPopup popup = Success(Gui.OpenPopupAsync<MenuPopup>(child, new PopupPlacement(Vector2.zero)));
            PanelWindow front = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            Assert.Greater(Order(front), Order(popup));
            Assert.AreSame(owner, Success(Gui.OpenWindowAsync<SettingsWindow, int>(front, 2, isBlocking: isBlocking)));
            Assert.Less(Order(front), Order(owner));
            Assert.Less(Order(owner), Order(child));
            Assert.Less(Order(child), Order(popup));
        }

        [UnityTest]
        public IEnumerator ScreenDialogAndPopupTakeFocusWithoutRaising()
        {
            Mouse mouse = AddDevice<Mouse>();
            Button(Prefab<MenuScreen>("menu"));
            Button(Prefab<ConfirmDialog>("confirm"));
            Button(Prefab<MenuPopup>("popup"));
            Prefab<PanelWindow>("panel");
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            ((RectTransform)window.transform).anchoredPosition = Vector2.right * 150;
            yield return PressBehindWindow(screen, window);

            ConfirmDialog first = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui));
            ConfirmDialog second = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(screen));
            Assert.Less(Order(first), Order(second));
            window = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            ((RectTransform)window.transform).anchoredPosition = Vector2.right * 150;
            yield return PressBehindWindow(second, window);

            MenuPopup popup = Success(Gui.OpenPopupAsync<MenuPopup>(second, new PopupPlacement(Vector2.zero)));
            window = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            yield return PressBehindWindow(popup, window);

            IEnumerator PressBehindWindow(GuiInterface view, PanelWindow front)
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
            Prefab<MenuScreen>("menu");
            Prefab<MapScreen>("map");
            Prefab<PanelWindow>("panel");
            Prefab<ConfirmDialog>("confirm");
            StartGui(loader);
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            ConfirmDialog first = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(menu));
            PanelWindow panel = Success(Gui.OpenWindowAsync<PanelWindow>(menu));
            MapScreen map = Success(Gui.OpenScreenAsync<MapScreen, int>(1));
            Assert.IsFalse(panel.GetComponent<Canvas>().enabled);
            UniTask<GuiResult<SettingsWindow>> pending = Gui.OpenWindowAsync<SettingsWindow, int>(menu, 1);
            ConfirmDialog hidden = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(menu));
            loader.Loads[0].Succeed(Prefab<SettingsWindow>());
            SettingsWindow slow = Success(pending);
            Assert.IsFalse(hidden.GetComponent<Canvas>().enabled);
            Assert.IsFalse(slow.GetComponent<Canvas>().enabled);
            PanelWindow other = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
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
            Prefab<MenuScreen>("menu");
            Prefab<SettingsWindow>("settings");
            Prefab<PanelWindow>("panel");
            Prefab<ConfirmDialog>("confirm");
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            IGuiOpener opener = isGuiOwned ? Gui : screen;
            SettingsWindow owner = Success(Gui.OpenWindowAsync<SettingsWindow, int>(opener, 1, isBlocking: isBlocking));
            ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(owner));
            Assert.Greater(Order(dialog), Order(owner));
            Assert.AreSame(dialog, Gui.FocusedInterface);
            PanelWindow other = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            Assert.AreSame(owner, Success(Gui.OpenWindowAsync<SettingsWindow, int>(opener, 2, isBlocking: isBlocking)));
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
            Prefab<SettingsWindow>("settings");
            Prefab<ConfirmDialog>("confirm");
            StartGui(loader);
            UniTask<GuiResult<PanelWindow>> pending = Gui.OpenWindowAsync<PanelWindow>(Gui);
            GuiInterface blocker = isDialog
                ? Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui))
                : Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 1, isBlocking: true));
            loader.Loads[0].Succeed(Prefab<PanelWindow>());
            Assert.Less(Order(Success(pending)), Order(blocker));
            Assert.AreSame(blocker, Gui.FocusedInterface);

            SettingsWindow owner = Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 2, isBlocking: true));
            UniTask<GuiResult<MenuPopup>> popup = Gui.OpenPopupAsync<MenuPopup>(owner, new PopupPlacement(Vector2.zero));
            Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 3, isBlocking: true));
            loader.Loads[1].Succeed(Prefab<MenuPopup>());
            Assert.Greater(Order(Success(popup)), Order(owner));
        }

        [UnityTest]
        public IEnumerator WorldHudScreenFloatingNotificationsAndTooltipKeepTheirLayers()
        {
            Mouse mouse = AddDevice<Mouse>();
            Config.TooltipDelay = 0;
            Prefab<HintCallout>("hint");
            Prefab<MeterHud>("meter");
            Prefab<MenuScreen>("menu");
            Prefab<SlowToast>("slow");
            SnackbarPrefab();
            Prefab<HelpTooltip>("help");
            Button(Prefab<PanelWindow>("panel")).gameObject.AddComponent<GuiTooltipTrigger>();
            StartGui();
            Gui.CalloutCamera = Child<Camera>(Events, "Camera_World");
            Transform target = Child<Transform>(Events, "Target_World");
            target.position = Vector3.forward * 10;
            SlowToast toast = Success(Gui.OpenToastAsync<SlowToast>(Gui, 10));
            UndoSnackbar bar = Success(Gui.OpenSnackbarAsync<UndoSnackbar>(Gui, 10));
            PanelWindow panel = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            MeterHud hud = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 1));
            HintCallout hint = Success(Gui.OpenCalloutAsync<HintCallout>(Gui, target));
            panel.GetComponentInChildren<GuiTooltipTrigger>().Configure<HelpTooltip>();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = panel.transform.position });
            yield return Until(() => Instances<HelpTooltip>().Length == 1);
            HelpTooltip tooltip = Instances<HelpTooltip>()[0];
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
            Prefab<PromptDialog>("prompt");
            StartGui(loader);
            UniTask<GuiResult<SettingsWindow>> first = Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 1);
            PromptDialog earlier = Success(Gui.OpenDialogAsync<PromptDialog, int>(Gui));
            UniTask<GuiResult<SettingsWindow>> second = Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 2);
            PromptDialog later = Success(Gui.OpenDialogAsync<PromptDialog, int>(Gui));
            using CancellationTokenSource token = new();
            UniTask<GuiResult<SettingsWindow>> third = Gui.OpenWindowAsync<SettingsWindow, int>(
                Gui, 3, cancellationToken: token.Token);
            token.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, third.GetAwaiter().GetResult().Status);
            loader.Loads[0].Succeed(Prefab<SettingsWindow>());
            SettingsWindow window = Success(first);
            Assert.AreSame(window, Success(second));
            Assert.Less(Order(earlier), Order(window));
            Assert.Less(Order(window), Order(later));
            Assert.AreSame(later, Gui.FocusedInterface);
        }

        [Test]
        public void RaisingHudLeavesOwnedWindowsInPlace()
        {
            Prefab<HintsHud>("hints");
            Prefab<MeterHud>("meter");
            Prefab<PanelWindow>("panel");
            StartGui();
            HintsHud hints = Success(Gui.OpenHudAsync<HintsHud>(Gui));
            MeterHud meter = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 1));
            PanelWindow child = Success(Gui.OpenWindowAsync<PanelWindow>(hints));
            PanelWindow front = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            Assert.Less(Order(hints), Order(meter));
            Success(Gui.OpenHudAsync<HintsHud>(Gui));
            Assert.Less(Order(meter), Order(hints));
            Assert.Less(Order(hints), Order(child));
            Assert.Less(Order(child), Order(front));
        }
    }
}
