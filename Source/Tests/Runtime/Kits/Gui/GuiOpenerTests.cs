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
            PanelWindow template = Prefab<PanelWindow>();
            Prefab<MenuPopup>("popup");
            StartGui();
            GuiManager other = Gui;
            MenuPopup foreign = Success(other.OpenPopupAsync<MenuPopup>(other, default));
            other.Dispose();
            ControlledLoader loader = new();
            StartGui(loader);
            Assert.Throws<System.ArgumentNullException>(() => Gui.OpenAndWaitAsync<PromptDialog, int>(null));
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenWindowAsync<PanelWindow>(template).GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenWindowAsync<PanelWindow>(other).GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenWindowAsync<PanelWindow>(foreign).GetAwaiter().GetResult().Status);
            Assert.IsEmpty(loader.Loads);
        }

        [UnityTest]
        public IEnumerator EachKindClosesWithItsNearestEligibleOwner([ValueSource(nameof(Sources))] Source source)
        {
            Config.SnackbarLimit = Config.ToastLimit = 5;
            Config.SnackbarDuration = Config.ToastDuration = 60;
            Prefab<MenuScreen>("menu");
            Prefab<PanelWindow>("panel");
            Prefab<MeterHud>("meter");
            Prefab<PromptDialog>("prompt");
            Prefab<MenuPopup>("popup");
            Prefab<HintCallout>("hint");
            Prefab<SlowToast>("slow");
            SnackbarPrefab();
            StartGui();
            Gui.CalloutCamera = Child<Camera>(Events, "Camera_World");
            Transform target = Child<Transform>(Events, "Target_Hero");
            target.position = Vector3.forward * 10;
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(screen));
            IGuiOpener opener = source switch
            {
                Source.Gui => Gui,
                Source.Screen => screen,
                Source.Window => window,
                Source.Hud => Success(Gui.OpenHudAsync<MeterHud, int>(window, 0)),
                Source.Dialog => Success(Gui.OpenDialogAsync<PromptDialog, int>(window)),
                Source.Popup => Success(Gui.OpenPopupAsync<MenuPopup>(window, default)),
                Source.Callout => Success(Gui.OpenCalloutAsync<HintCallout>(window, target)),
                Source.Toast => Success(Gui.OpenToastAsync<SlowToast>(window)),
                Source.Snackbar => Success(Gui.OpenSnackbarAsync<UndoSnackbar>(window)),
                _ => throw new System.ArgumentOutOfRangeException(nameof(source))
            };

            MeterHud hud = Success(Gui.OpenHudAsync<MeterHud, int>(opener, 1));
            PanelWindow panel = Success(Gui.OpenWindowAsync<PanelWindow>(opener));
            PromptDialog dialog = Success(Gui.OpenDialogAsync<PromptDialog, int>(opener));
            MenuPopup popup = Success(Gui.OpenPopupAsync<MenuPopup>(opener, default));
            GuiInterface[] opened =
            {
                hud, panel, dialog, popup,
                Success(Gui.OpenCalloutAsync<HintCallout>(opener, target)),
                Success(Gui.OpenToastAsync<SlowToast>(opener)),
                Success(Gui.OpenSnackbarAsync<UndoSnackbar>(opener))
            };

            if (opener is HintCallout hint)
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
                        item is MenuPopup && source is Source.Dialog or Source.Popup or Source.Callout;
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
            Prefab<MenuScreen>("menu");
            Prefab<PanelWindow>("panel");
            Prefab<PromptDialog>("prompt");
            Prefab<MenuPopup>("popup");
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(screen));
            PromptDialog first = Success(Gui.OpenDialogAsync<PromptDialog, int>(window));
            MenuPopup menu = Success(Gui.OpenPopupAsync<MenuPopup>(first, default));
            PromptDialog next = Success(Gui.OpenDialogAsync<PromptDialog, int>(menu));
            PanelWindow panel = Success(Gui.OpenWindowAsync<PanelWindow>(menu));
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
            Prefab<MenuScreen>("menu");
            Prefab<MapScreen>("map");
            Prefab<PanelWindow>("panel");
            Prefab<PromptDialog>("prompt");
            Prefab<MenuPopup>("popup");
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            GuiInterface opener = isPopup ? Success(Gui.OpenPopupAsync<MenuPopup>(Gui, default))
                : Success(Gui.OpenDialogAsync<PromptDialog, int>(Gui));
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(opener));
            Success(Gui.OpenScreenAsync<MapScreen, int>(1));
            Assert.IsFalse(screen.GetComponent<Canvas>().enabled);
            Assert.IsTrue(window.GetComponent<Canvas>().enabled);
            UniTask close = opener.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(window && window.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator ReopeningThroughPopupKeepsSelfOutOfOwnershipAndAcceptsAnotherWindow()
        {
            Prefab<MenuScreen>("menu");
            Prefab<SettingsWindow>("settings");
            Prefab<PanelWindow>("panel");
            Prefab<MenuPopup>("popup");
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            SettingsWindow settings = Success(Gui.OpenWindowAsync<SettingsWindow, int>(screen, 1));
            MenuPopup menu = Success(Gui.OpenPopupAsync<MenuPopup>(settings, default));
            Assert.AreSame(settings, Success(Gui.OpenWindowAsync<SettingsWindow, int>(menu, 2)));
            UniTask close = menu.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(settings);
            close = screen.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsFalse(settings);

            settings = Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 3));
            PanelWindow panel = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            menu = Success(Gui.OpenPopupAsync<MenuPopup>(panel, default));
            Assert.AreSame(settings, Success(Gui.OpenWindowAsync<SettingsWindow, int>(menu, 4)));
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
            Prefab<MenuScreen>("menu");
            Button(Prefab<PromptDialog>("prompt"));
            Prefab<MenuPopup>("popup");
            StartGui();
            IGuiOpener opener = isGuiOwned ? Gui : Success(Gui.OpenScreenAsync<MenuScreen>());
            PromptDialog first = Success(Gui.OpenDialogAsync<PromptDialog, int>(opener));
            GuiInterface nextOpener = isViaPopup ? Success(Gui.OpenPopupAsync<MenuPopup>(first, default)) : first;
            PromptDialog next = Success(Gui.OpenDialogAsync<PromptDialog, int>(nextOpener));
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
            Prefab<PanelWindow>("panel");
            Prefab<ConfirmationPopup>("confirmation");
            Prefab<PromptDialog>("prompt");
            StartGui();
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            ConfirmationPopup menu = Success(Gui.OpenPopupAsync<ConfirmationPopup>(window, default));
            UniTask<GuiResult<int>> wait = menu.Choice;
            yield return Until(() => !menu);
            Assert.IsFalse(wait.Status.IsCompleted());
            PromptDialog dialog = (PromptDialog)Gui.FocusedInterface;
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
            PromptDialog template = Prefab<PromptDialog>();
            template.gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            Prefab<MenuPopup>("popup");
            StartGui(loader);
            MenuPopup menu = Success(Gui.OpenPopupAsync<MenuPopup>(Gui, default));
            UniTask<GuiResult<int>> wait = Gui.OpenAndWaitAsync<PromptDialog, int>(menu);
            if (!isLoading)
            {
                loader.Loads[0].Succeed(template);
                Assert.AreEqual(1, Instances<PromptDialog>()[0].GetComponent<ControlledTransition>().Entrances);
            }
            UniTask close = menu.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            if (isLoading)
            {
                Assert.IsFalse(loader.Loads[0].Token.IsCancellationRequested);
                loader.Loads[0].Succeed(template);
            }
            Assert.IsFalse(wait.Status.IsCompleted());
            PromptDialog dialog = Instances<PromptDialog>()[0];
            dialog.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => Gui.FocusedInterface == dialog);
            dialog.Submit(7);
            yield return Until(() => wait.Status.IsCompleted());
            Assert.AreEqual(7, Success(wait));
        }

        [UnityTest]
        public IEnumerator ClosingAndDestroyedMenuCanOpenSiblingsButCannotOwnNewPopups()
        {
            Prefab<PanelWindow>("panel");
            Prefab<MenuPopup>("popup").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            Prefab<PromptDialog>("prompt");
            StartGui();
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            UniTask<GuiResult<MenuPopup>> opening = Gui.OpenPopupAsync<MenuPopup>(window, default);
            yield return Until(() => opening.Status.IsCompleted());
            MenuPopup menu = Success(opening);
            UniTask close = menu.CloseAsync();
            Assert.IsTrue(menu.GetComponent<ControlledTransition>().IsExiting);
            PromptDialog during = Success(Gui.OpenDialogAsync<PromptDialog, int>(menu));
            menu.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsFalse(menu);
            PromptDialog after = Success(Gui.OpenDialogAsync<PromptDialog, int>(menu));
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenPopupAsync<MenuPopup>(menu, default).GetAwaiter().GetResult().Status);
            Assert.IsTrue(during && after);
            close = window.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(!during && !after);
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenDialogAsync<PromptDialog, int>(menu).GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator OnlyWindowCloseCancelsPendingLoadThroughMenuAndReleasesLateContent()
        {
            Prefab<PanelWindow>("panel");
            Prefab<MenuPopup>("popup");
            ControlledLoader loader = new();
            StartGui(loader);
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            MenuPopup menu = Success(Gui.OpenPopupAsync<MenuPopup>(window, default));
            UniTask<GuiResult<PromptDialog>> opening = Gui.OpenDialogAsync<PromptDialog, int>(menu);
            UniTask close = menu.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsFalse(opening.Status.IsCompleted());
            close = window.CloseAsync();
            yield return Until(() => close.Status.IsCompleted() && opening.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, opening.GetAwaiter().GetResult().Status);
            Assert.IsTrue(loader.Loads[0].Token.IsCancellationRequested);
            loader.Loads[0].Succeed(Prefab<PromptDialog>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.IsEmpty(Instances<PromptDialog>());
        }

        [UnityTest]
        public IEnumerator WindowOpenedOnTooltipShowClosesWithTheControlsWindow()
        {
            Config.TooltipDelay = 0;
            Prefab<MenuScreen>("menu");
            Button(Prefab<PanelWindow>("panel")).gameObject.AddComponent<GuiTooltipTrigger>();
            Prefab<SettingsTooltip>("settingsTip");
            Button(Prefab<SettingsWindow>("settings"));
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            PanelWindow panel = Success(Gui.OpenWindowAsync<PanelWindow>(screen));
            panel.GetComponentInChildren<GuiTooltipTrigger>().Configure<SettingsTooltip>();
            yield return Until(() => Gui.FocusedInterface is SettingsWindow);
            SettingsWindow settings = (SettingsWindow)Gui.FocusedInterface;
            yield return Until(() => Instances<SettingsTooltip>().Length == 0);
            Assert.IsTrue(settings);
            UniTask close = panel.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(!settings && screen);
        }
    }

    [GuiContent("confirmation")]
    public sealed class ConfirmationPopup : PopupBase
    {
        public UniTask<GuiResult<int>> Choice { get; private set; }

        protected override void OnInitialize()
        {
            Choice = Gui.OpenAndWaitAsync<PromptDialog, int>(this);
            CloseAsync().Forget();
        }
    }

    [GuiContent("settingsTip")]
    public sealed class SettingsTooltip : TooltipBase
    {
        protected override void OnShow() => Gui.OpenWindowAsync<SettingsWindow, int>(this, 1).Forget();
    }
}
