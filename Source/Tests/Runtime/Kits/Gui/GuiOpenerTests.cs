using System.Collections;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiOpenerTests : OverlayFixture
    {
        private static readonly Source[] Sources = (Source[])System.Enum.GetValues(typeof(Source));
        private static readonly bool[] Flags = { false, true };

        public enum Source
        {
            Gui, Screen, Window, Hud, Dialog, Popup, Callout, Toast, Snackbar
        }

        [Test]
        public void MissingUnopenedOrForeignOpenerNeverStartsLoading()
        {
            WindowPanel template = Prefab<WindowPanel>();
            Prefab<PopupMenu>("popup");
            StartGui();
            GuiManager other = Gui;
            PopupMenu foreign = Success(other.OpenPopupAsync<PopupMenu>(other, default));
            other.Dispose();
            ControlledLoader loader = new();
            StartGui(loader);
            Assert.Throws<System.ArgumentNullException>(() => Gui.OpenAndWaitAsync<DialogPrompt, int>(null));
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenWindowAsync<WindowPanel>(template).GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenWindowAsync<WindowPanel>(other).GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenWindowAsync<WindowPanel>(foreign).GetAwaiter().GetResult().Status);
            Assert.IsEmpty(loader.Loads);
        }

        [UnityTest]
        public IEnumerator EachKindClosesWithItsNearestEligibleOwner([ValueSource(nameof(Sources))] Source source)
        {
            Config.SnackbarLimit = Config.ToastLimit = 5;
            Config.SnackbarDuration = Config.ToastDuration = 60;
            Prefab<ScreenMenu>("menu");
            Prefab<WindowPanel>("panel");
            Prefab<HudMeter>("meter");
            Prefab<DialogPrompt>("prompt");
            Prefab<PopupMenu>("popup");
            Prefab<CalloutHint>("hint");
            Prefab<ToastSlow>("slow");
            SnackbarPrefab();
            StartGui();
            Gui.CalloutCamera = Child<Camera>(Events, "Camera_World");
            Transform target = Child<Transform>(Events, "Target_Hero");
            target.position = Vector3.forward * 10;
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(screen));
            IGuiOpener opener = source switch
            {
                Source.Gui => Gui,
                Source.Screen => screen,
                Source.Window => window,
                Source.Hud => Success(Gui.OpenHudAsync<HudMeter, int>(window, 0)),
                Source.Dialog => Success(Gui.OpenDialogAsync<DialogPrompt, int>(window)),
                Source.Popup => Success(Gui.OpenPopupAsync<PopupMenu>(window, default)),
                Source.Callout => Success(Gui.OpenCalloutAsync<CalloutHint>(window, target)),
                Source.Toast => Success(Gui.OpenToastAsync<ToastSlow>(window)),
                Source.Snackbar => Success(Gui.OpenSnackbarAsync<SnackbarUndo>(window)),
                _ => throw new System.ArgumentOutOfRangeException(nameof(source))
            };

            HudMeter hud = Success(Gui.OpenHudAsync<HudMeter, int>(opener, 1));
            WindowPanel panel = Success(Gui.OpenWindowAsync<WindowPanel>(opener));
            DialogPrompt dialog = Success(Gui.OpenDialogAsync<DialogPrompt, int>(opener));
            PopupMenu popup = Success(Gui.OpenPopupAsync<PopupMenu>(opener, default));
            GuiInterface[] opened =
            {
                hud, panel, dialog, popup,
                Success(Gui.OpenCalloutAsync<CalloutHint>(opener, target)),
                Success(Gui.OpenToastAsync<ToastSlow>(opener)),
                Success(Gui.OpenSnackbarAsync<SnackbarUndo>(opener))
            };

            if (opener is CalloutHint hint)
            {
                Assert.IsTrue(popup.GetComponent<Canvas>().enabled);
                target.gameObject.SetActive(false);
                yield return Until(() => !hint.GetComponent<Canvas>().enabled);
                Assert.IsFalse(popup.GetComponent<Canvas>().enabled);
                Assert.IsTrue(dialog.GetComponent<Canvas>().enabled);
            }
            if (opener is GuiInterface view && view != screen && view != window)
            {
                UniTask close = view.CloseAsync();
                yield return Until(() => close.Status.IsCompleted());
                Assert.IsTrue(window);
                foreach (GuiInterface item in opened)
                {
                    bool shouldClose = source == Source.Hud ||
                        item is PopupMenu && source is Source.Dialog or Source.Popup or Source.Callout;
                    Assert.AreEqual(shouldClose, item == null, item.GetType().Name + " after opener closes");
                }
            }
            UniTask closeWindow = window.CloseAsync();
            yield return Until(() => closeWindow.Status.IsCompleted());
            Assert.IsTrue(screen);
            foreach (GuiInterface item in opened)
            {
                Assert.AreEqual(source is Source.Screen or Source.Gui, item != null, item.GetType().Name + " after Window closes");
            }
            if (source is Source.Screen or Source.Gui)
            {
                UniTask closeScreen = screen.CloseAsync();
                yield return Until(() => closeScreen.Status.IsCompleted());
                foreach (GuiInterface item in opened)
                {
                    Assert.AreEqual(source == Source.Gui, item != null, item.GetType().Name + " after Screen closes");
                }
            }
        }

        [UnityTest]
        public IEnumerator WindowOwnsDialogsAndWindowsOpenedThroughDialogAndPopup()
        {
            Prefab<ScreenMenu>("menu");
            Prefab<WindowPanel>("panel");
            Prefab<DialogPrompt>("prompt");
            Prefab<PopupMenu>("popup");
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(screen));
            DialogPrompt first = Success(Gui.OpenDialogAsync<DialogPrompt, int>(window));
            PopupMenu menu = Success(Gui.OpenPopupAsync<PopupMenu>(first, default));
            DialogPrompt next = Success(Gui.OpenDialogAsync<DialogPrompt, int>(menu));
            WindowPanel panel = Success(Gui.OpenWindowAsync<WindowPanel>(menu));
            UniTask close = first.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(!menu && next && panel);
            close = window.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(!next && !panel && screen);
        }

        [UnityTest]
        public IEnumerator GuiOwnedOpenerLeavesWindowAcrossScreenSwitchAndClose(
            [ValueSource(nameof(Flags))] bool isPopup)
        {
            Prefab<ScreenMenu>("menu");
            Prefab<ScreenMap>("map");
            Prefab<WindowPanel>("panel");
            Prefab<DialogPrompt>("prompt");
            Prefab<PopupMenu>("popup");
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            GuiInterface opener = isPopup ? Success(Gui.OpenPopupAsync<PopupMenu>(Gui, default))
                : Success(Gui.OpenDialogAsync<DialogPrompt, int>(Gui));
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(opener));
            Success(Gui.OpenScreenAsync<ScreenMap, int>(1));
            Assert.IsFalse(screen.GetComponent<Canvas>().enabled);
            Assert.IsTrue(window.GetComponent<Canvas>().enabled);
            UniTask close = opener.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(window && window.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator ReopeningThroughPopupKeepsSelfOutOfOwnershipAndAcceptsAnotherWindow()
        {
            Prefab<ScreenMenu>("menu");
            Prefab<WindowSettings>("settings");
            Prefab<WindowPanel>("panel");
            Prefab<PopupMenu>("popup");
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            WindowSettings settings = Success(Gui.OpenWindowAsync<WindowSettings, int>(screen, 1));
            PopupMenu menu = Success(Gui.OpenPopupAsync<PopupMenu>(settings, default));
            Assert.AreSame(settings, Success(Gui.OpenWindowAsync<WindowSettings, int>(menu, 2)));
            UniTask close = menu.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(settings);
            close = screen.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsFalse(settings);

            settings = Success(Gui.OpenWindowAsync<WindowSettings, int>(Gui, 3));
            WindowPanel panel = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            menu = Success(Gui.OpenPopupAsync<PopupMenu>(panel, default));
            Assert.AreSame(settings, Success(Gui.OpenWindowAsync<WindowSettings, int>(menu, 4)));
            close = menu.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(settings);
            close = panel.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsFalse(settings);
        }

        [UnityTest]
        public IEnumerator LaterDialogTakesPressAndRemainsWaitingWhenEarlierCloses(
            [ValueSource(nameof(Flags))] bool isGuiOwned, [ValueSource(nameof(Flags))] bool isViaPopup)
        {
            Mouse mouse = AddDevice<Mouse>();
            Prefab<ScreenMenu>("menu");
            Button(Prefab<DialogPrompt>("prompt"));
            Prefab<PopupMenu>("popup");
            StartGui();
            IGuiOpener opener = isGuiOwned ? Gui : Success(Gui.OpenScreenAsync<ScreenMenu>());
            DialogPrompt first = Success(Gui.OpenDialogAsync<DialogPrompt, int>(opener));
            GuiInterface nextOpener = isViaPopup ? Success(Gui.OpenPopupAsync<PopupMenu>(first, default)) : first;
            DialogPrompt next = Success(Gui.OpenDialogAsync<DialogPrompt, int>(nextOpener));
            UniTask<GuiResult<int>> wait = next.WaitAsync();
            int clicks = 0;
            next.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            Assert.Greater(Order(next), Order(first));
            Assert.Greater(Order(next), Order(nextOpener));
            Assert.AreSame(next, Gui.FocusedInterface);
            yield return Click(mouse);
            Assert.AreEqual(1, clicks);
            UniTask close = first.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(next);
            Assert.IsFalse(wait.Status.IsCompleted());
            next.Submit(3);
            yield return Until(() => wait.Status.IsCompleted());
            Assert.AreEqual(3, Success(wait));
        }

        [UnityTest]
        public IEnumerator MenuCanRequestAChoiceDuringInitializationAndImmediatelyCloseItself(
            [ValueSource(nameof(Flags))] bool shouldCloseWindow)
        {
            Prefab<WindowPanel>("panel");
            Prefab<PopupConfirmation>("confirmation");
            Prefab<DialogPrompt>("prompt");
            StartGui();
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            PopupConfirmation menu = Success(Gui.OpenPopupAsync<PopupConfirmation>(window, default));
            UniTask<GuiResult<int>> wait = menu.Choice;
            yield return Until(() => !menu);
            Assert.IsFalse(wait.Status.IsCompleted());
            DialogPrompt dialog = (DialogPrompt)Gui.FocusedInterface;
            if (shouldCloseWindow)
            {
                window.CloseAsync().Forget();
                yield return Until(() => wait.Status.IsCompleted());
                Assert.AreEqual(GuiStatus.Canceled, wait.GetAwaiter().GetResult().Status);
            }
            else
            {
                dialog.Submit(5);
                yield return Until(() => wait.Status.IsCompleted());
                Assert.AreEqual(5, Success(wait));
            }
            Assert.IsTrue(!dialog);
        }

        [UnityTest]
        public IEnumerator MenuClosingDuringLoadOrEntranceLeavesCombinedChoicePending(
            [ValueSource(nameof(Flags))] bool isLoading)
        {
            ControlledLoader loader = new();
            DialogPrompt template = Prefab<DialogPrompt>();
            template.gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            Prefab<PopupMenu>("popup");
            StartGui(loader);
            PopupMenu menu = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, default));
            UniTask<GuiResult<int>> wait = Gui.OpenAndWaitAsync<DialogPrompt, int>(menu);
            if (!isLoading)
            {
                loader.Loads[0].Succeed(template);
                Assert.AreEqual(1, Instances<DialogPrompt>()[0].GetComponent<ControlledTransition>().Entrances);
            }
            UniTask close = menu.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            if (isLoading)
            {
                Assert.IsFalse(loader.Loads[0].Token.IsCancellationRequested);
                loader.Loads[0].Succeed(template);
            }
            Assert.IsFalse(wait.Status.IsCompleted());
            DialogPrompt dialog = Instances<DialogPrompt>()[0];
            dialog.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => Gui.FocusedInterface == dialog);
            dialog.Submit(7);
            yield return Until(() => wait.Status.IsCompleted());
            Assert.AreEqual(7, Success(wait));
        }

        [UnityTest]
        public IEnumerator ClosingAndDestroyedMenuCanOpenSiblingsButCannotOwnNewPopups()
        {
            Prefab<WindowPanel>("panel");
            Prefab<PopupMenu>("popup").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            Prefab<DialogPrompt>("prompt");
            StartGui();
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            UniTask<GuiResult<PopupMenu>> opening = Gui.OpenPopupAsync<PopupMenu>(window, default);
            yield return Until(() => opening.Status.IsCompleted());
            PopupMenu menu = Success(opening);
            UniTask close = menu.CloseAsync();
            Assert.IsTrue(menu.GetComponent<ControlledTransition>().IsExiting);
            DialogPrompt during = Success(Gui.OpenDialogAsync<DialogPrompt, int>(menu));
            menu.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsFalse(menu);
            DialogPrompt after = Success(Gui.OpenDialogAsync<DialogPrompt, int>(menu));
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenPopupAsync<PopupMenu>(menu, default).GetAwaiter().GetResult().Status);
            Assert.IsTrue(during && after);
            close = window.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(!during && !after);
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenDialogAsync<DialogPrompt, int>(menu).GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator OnlyWindowCloseCancelsPendingLoadThroughMenuAndReleasesLateContent()
        {
            Prefab<WindowPanel>("panel");
            Prefab<PopupMenu>("popup");
            ControlledLoader loader = new();
            StartGui(loader);
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            PopupMenu menu = Success(Gui.OpenPopupAsync<PopupMenu>(window, default));
            UniTask<GuiResult<DialogPrompt>> opening = Gui.OpenDialogAsync<DialogPrompt, int>(menu);
            UniTask close = menu.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsFalse(opening.Status.IsCompleted());
            close = window.CloseAsync();
            yield return Until(() => close.Status.IsCompleted() && opening.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, opening.GetAwaiter().GetResult().Status);
            Assert.IsTrue(loader.Loads[0].Token.IsCancellationRequested);
            loader.Loads[0].Succeed(Prefab<DialogPrompt>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.IsEmpty(Instances<DialogPrompt>());
        }

        [UnityTest]
        public IEnumerator WindowOpenedOnTooltipShowClosesWithTheControlsWindow()
        {
            Config.TooltipDelay = 0;
            Prefab<ScreenMenu>("menu");
            Button(Prefab<WindowPanel>("panel")).gameObject.AddComponent<UiTooltipTrigger>();
            Prefab<TooltipSettings>("settingsTip");
            Button(Prefab<WindowSettings>("settings"));
            StartGui();
            ScreenMenu screen = Success(Gui.OpenScreenAsync<ScreenMenu>());
            WindowPanel panel = Success(Gui.OpenWindowAsync<WindowPanel>(screen));
            panel.GetComponentInChildren<UiTooltipTrigger>().Configure<TooltipSettings>();
            yield return Until(() => Gui.FocusedInterface is WindowSettings);
            WindowSettings settings = (WindowSettings)Gui.FocusedInterface;
            yield return Until(() => Instances<TooltipSettings>().Length == 0);
            Assert.IsTrue(settings);
            UniTask close = panel.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(!settings && screen);
        }
    }

    [GuiContent("confirmation")]
    public sealed class PopupConfirmation : PopupBase
    {
        public UniTask<GuiResult<int>> Choice { get; private set; }

        protected override void OnInitialize()
        {
            Choice = Gui.OpenAndWaitAsync<DialogPrompt, int>(this);
            CloseAsync().Forget();
        }
    }

    [GuiContent("settingsTip")]
    public sealed class TooltipSettings : TooltipBase
    {
        protected override void OnShow() => Gui.OpenWindowAsync<WindowSettings, int>(this, 1).Forget();
    }
}
