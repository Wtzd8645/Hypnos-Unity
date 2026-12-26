using System;
using System.Collections;
using System.Text.RegularExpressions;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;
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
    public sealed class GuiTooltipTests : OverlayFixture
    {
        private static readonly bool[] LoadingStates = { true, false };
        private static readonly bool[] Flags = { false, true };

        private static IEnumerator Visible() => Until(() => Instances<HelpTooltip>().Length == 1);

        [UnityTest]
        public IEnumerator MovingSelectionBetweenOtherButtonsRevokesTheHoverHint(
            [ValueSource(nameof(LoadingStates))] bool isLoading)
        {
            Mouse mouse = AddDevice<Mouse>();
            Gamepad pad = AddDevice<Gamepad>();
            Config.TooltipDelay = 0;
            ControlledLoader loader = new();
            MenuScreen template = Prefab<MenuScreen>("menu");
            Button(template, "Button_First", Vector2.left * 140);
            Button(template, "Button_Next");
            Button(template, "Button_Help", Vector2.right * 140).gameObject.AddComponent<GuiTooltipTrigger>();
            StartGui(loader);
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            GuiTooltipTrigger trigger = menu.GetComponentInChildren<GuiTooltipTrigger>();
            trigger.Configure<HelpTooltip>();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = trigger.transform.position });
            yield return Until(() => loader.Loads.Count == 1);
            if (!isLoading)
            {
                loader.Loads[0].Succeed(Prefab<HelpTooltip>());
                yield return Visible();
            }
            yield return Press(pad, GamepadButton.DpadRight);
            Assert.AreEqual("Button_Next", Events.currentSelectedGameObject.name);
            if (isLoading)
            {
                Assert.IsTrue(loader.Loads[0].Token.IsCancellationRequested);
                loader.Loads[0].Succeed(Prefab<HelpTooltip>());
            }
            yield return null;
            Assert.IsEmpty(Instances<HelpTooltip>());
        }

        [UnityTest]
        public IEnumerator HoverReplacesSelectionTooltipAndBlockingDuringLoadCancelsImmediately()
        {
            Mouse mouse = AddDevice<Mouse>();
            ControlledLoader loader = new();
            MenuScreen menu = OpenMenu(loader);
            Gui.IsNavigationEnabled = true;
            yield return Until(() => loader.Loads.Count == 1);
            ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui));
            Assert.IsTrue(loader.Loads[0].Token.IsCancellationRequested);
            loader.Loads[0].Succeed(Prefab<HelpTooltip>());
            Assert.IsEmpty(Instances<HelpTooltip>());
            dialog.CloseAsync().Forget();
            yield return Until(() => loader.Loads.Count == 2);
            loader.Loads[1].Succeed(Prefab<HelpTooltip>());
            yield return Visible();
            HelpTooltip first = Instances<HelpTooltip>()[0];
            Button other = menu.GetComponentsInChildren<Button>()[1];
            InputSystem.QueueStateEvent(mouse, new MouseState { position = other.transform.position });
            yield return Until(() => !first);
            yield return Visible();
            Assert.AreSame(menu, Gui.FocusedInterface);
            other.enabled = false;
            yield return Until(() => Instances<HelpTooltip>().Length == 0);
        }

        [UnityTest]
        public IEnumerator DestroyingJustTheControlCancelsAnOutstandingTooltip()
        {
            Mouse mouse = AddDevice<Mouse>();
            ControlledLoader loader = new();
            MenuScreen menu = OpenMenu(loader);
            Button button = menu.GetComponentInChildren<Button>();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = button.transform.position });
            yield return Until(() => loader.Loads.Count == 1);
            UnityEngine.Object.Destroy(button);
            yield return Until(() => loader.Loads[0].Token.IsCancellationRequested);
            loader.Loads[0].Succeed(Prefab<HelpTooltip>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.IsEmpty(Instances<HelpTooltip>());
        }

        [UnityTest]
        public IEnumerator UnexpectedLoaderFaultAlsoIdentifiesTheTooltipAndItsContent()
        {
            Mouse mouse = AddDevice<Mouse>();
            ControlledLoader loader = new();
            MenuScreen menu = OpenMenu(loader);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = menu.transform.position });
            yield return Until(() => loader.Loads.Count == 1);
            LogAssert.Expect(LogType.Error, new Regex("HelpTooltip.*help.*broken"));
            loader.Loads[0].Throw(new InvalidOperationException("broken"));
        }

        [UnityTest]
        public IEnumerator BlockingTheOwnerFromTooltipShowLeavesNoOrphan()
        {
            Config.TooltipDelay = 0;
            Button(Prefab<MenuScreen>("menu")).gameObject.AddComponent<GuiTooltipTrigger>();
            Prefab<PromptTooltip>("promptTip");
            Prefab<ConfirmDialog>("confirm");
            StartGui();
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            menu.GetComponentInChildren<GuiTooltipTrigger>().Configure<PromptTooltip>();
            yield return Until(() => Gui.FocusedInterface is ConfirmDialog);
            yield return null;
            Assert.IsEmpty(Instances<PromptTooltip>());
        }

        [UnityTest]
        public IEnumerator ReusingAnActiveItemRevokesItsPreviousHint([ValueSource(nameof(LoadingStates))] bool isLoading)
        {
            Mouse mouse = AddDevice<Mouse>();
            Config.IsNavigationEnabled = false;
            Config.TooltipDelay = 0;
            ControlledLoader loader = new();
            MenuScreen template = Prefab<MenuScreen>("menu");
            GuiList viewport = Child<GuiList>(template, "List_Messages");
            viewport.gameObject.AddComponent<RectMask2D>();
            Button item = Button(viewport);
            item.gameObject.AddComponent<GuiTooltipTrigger>();
            item.gameObject.SetActive(false);
            viewport.ItemTemplate = (RectTransform)item.transform;
            StartGui(loader);
            GuiList list = Success(Gui.OpenScreenAsync<MenuScreen>()).GetComponentInChildren<GuiList>();
            RectTransform first = null;
            int current = -1;
            list.Binding += (index, rect) =>
            {
                if (index == 0)
                {
                    first = rect;
                    rect.GetComponent<GuiTooltipTrigger>().Configure<HelpTooltip>();
                }
                if (rect == first)
                {
                    current = index;
                }
            };
            list.ResetCount(100);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = list.transform.position });
            yield return Until(() => loader.Loads.Count == 1);
            if (!isLoading)
            {
                loader.Loads[0].Succeed(Prefab<HelpTooltip>());
                yield return Visible();
            }
            list.ScrollTo(50, GuiAlignment.Start, false).Forget();
            Assert.Greater(current, 0);
            if (isLoading)
            {
                Assert.IsTrue(loader.Loads[0].Token.IsCancellationRequested);
                loader.Loads[0].Succeed(Prefab<HelpTooltip>());
                Assert.AreEqual(1, loader.Loads[0].Releases);
            }
            else
            {
                Assert.IsTrue(Array.TrueForAll(Instances<HelpTooltip>(), tip => !tip.GetComponent<Canvas>().enabled));
            }
            yield return null;
            Assert.IsEmpty(Instances<HelpTooltip>());
        }

        private MenuScreen OpenMenu(ControlledLoader loader = null)
        {
            Config.IsNavigationEnabled = false;
            Config.TooltipDelay = .12f;
            MenuScreen menu = Prefab<MenuScreen>("menu");
            Button(menu).gameObject.AddComponent<GuiTooltipTrigger>();
            Button(menu, "Button_Next", Vector2.right * 150).gameObject.AddComponent<GuiTooltipTrigger>();
            if (loader == null)
            {
                Button(Prefab<HelpTooltip>("help"));
            }
            Prefab<ConfirmDialog>("confirm");
            StartGui(loader);
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            foreach (GuiTooltipTrigger trigger in screen.GetComponentsInChildren<GuiTooltipTrigger>())
            {
                trigger.Configure<HelpTooltip>();
            }
            return screen;
        }

        private IEnumerator AssertTooltipStaysClosed()
        {
            double deadline = Time.unscaledTimeAsDouble + Config.TooltipDelay;
            yield return Until(() =>
            {
                Assert.IsEmpty(Instances<HelpTooltip>());
                return Time.unscaledTimeAsDouble >= deadline;
            });
            // Let the trigger evaluate the deadline in LateUpdate.
            yield return null;
            Assert.IsEmpty(Instances<HelpTooltip>());
        }

        [UnityTest]
        public IEnumerator HoverRequiresDelayAndTooltipNeverInterceptsOrReopensOnPress()
        {
            Mouse mouse = AddDevice<Mouse>();
            MenuScreen menu = OpenMenu();
            Button button = menu.GetComponentInChildren<Button>();
            int presses = 0;
            button.onClick.AddListener(() => ++presses);
            MouseState here = new MouseState { position = button.transform.position };
            MouseState away = new MouseState { position = Vector2.one };
            InputSystem.QueueStateEvent(mouse, here);
            yield return null;
            Assert.IsEmpty(Instances<HelpTooltip>());
            InputSystem.QueueStateEvent(mouse, away);
            yield return AssertTooltipStaysClosed();
            InputSystem.QueueStateEvent(mouse, here);
            yield return Visible();
            HelpTooltip help = Instances<HelpTooltip>()[0];
            Assert.IsFalse(help.TryGetComponent(out GraphicRaycaster raycaster) && raycaster.enabled);
            Assert.AreSame(menu, Gui.FocusedInterface);
            help.transform.position = button.transform.position;
            yield return Click(mouse);
            Assert.AreEqual(1, presses);
            yield return AssertTooltipStaysClosed();
            InputSystem.QueueStateEvent(mouse, away);
            yield return null;
            InputSystem.QueueStateEvent(mouse, here);
            yield return Visible();
            InputSystem.QueueStateEvent(mouse, away);
            yield return Until(() => Instances<HelpTooltip>().Length == 0);
        }

        [UnityTest]
        public IEnumerator TouchHoldShowsHintWhenPressChangesTheInitialSelection(
            [ValueSource(nameof(Flags))] bool isSelectable)
        {
            Touchscreen touch = AddDevice<Touchscreen>();
            Mouse mouse = AddDevice<Mouse>();
            Config.IsNavigationEnabled = true;
            Config.TooltipDelay = .05f;
            MenuScreen template = Prefab<MenuScreen>("menu");
            template.InitialSelection = Button(template, "Button_First", Vector2.left * 150);
            Component target = isSelectable ? Button(template) : Child<Image>(template, "Icon_Help");
            target.gameObject.AddComponent<GuiTooltipTrigger>();
            Prefab<HelpTooltip>("help");
            StartGui();
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            GuiTooltipTrigger trigger = menu.GetComponentInChildren<GuiTooltipTrigger>();
            trigger.Configure<HelpTooltip>();
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = trigger.transform.position });
            yield return Visible();
            HelpTooltip hover = Instances<HelpTooltip>()[0];
            Assert.AreSame(menu.InitialSelection.gameObject, Events.currentSelectedGameObject);
            TouchState state = new() { touchId = 1, phase = TouchPhase.Began, position = trigger.transform.position };
            InputSystem.QueueStateEvent(touch, state);
            yield return Until(() => !hover);
            yield return Visible();
            state.phase = TouchPhase.Ended;
            InputSystem.QueueStateEvent(touch, state);
            yield return Until(() => Instances<HelpTooltip>().Length == 0);
        }

        [UnityTest]
        public IEnumerator HeldIconStillShowsHintAfterAnotherFingerLeaves(
            [ValueSource(nameof(Flags))] bool isSimultaneous)
        {
            Touchscreen touch = AddDevice<Touchscreen>();
            Config.TooltipDelay = .1f;
            MenuScreen template = Prefab<MenuScreen>("menu");
            template.InitialSelection = Button(template, "Button_First", Vector2.left * 150);
            Child<Image>(Button(template), "Icon_Help").gameObject.AddComponent<GuiTooltipTrigger>();
            Prefab<HelpTooltip>("help");
            StartGui();
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            GuiTooltipTrigger trigger = menu.GetComponentInChildren<GuiTooltipTrigger>();
            trigger.Configure<HelpTooltip>();
            yield return null;
            void Touch(int id, TouchPhase phase) => InputSystem.QueueStateEvent(touch,
                new TouchState { touchId = id, phase = phase, position = trigger.transform.position });
            Touch(1, TouchPhase.Began);
            if (!isSimultaneous)
            {
                yield return Visible();
            }
            Touch(2, TouchPhase.Began);
            yield return null;
            Touch(2, TouchPhase.Ended);
            yield return null;
            yield return Visible();
            Touch(1, TouchPhase.Ended);
            yield return Until(() => Instances<HelpTooltip>().Length == 0);
        }

        [UnityTest]
        public IEnumerator TouchHoldShowsUntilReleaseAndShortTouchCancels()
        {
            Touchscreen touch = AddDevice<Touchscreen>();
            MenuScreen menu = OpenMenu();
            void Touch(TouchPhase phase) => InputSystem.QueueStateEvent(touch,
                new TouchState { touchId = 1, phase = phase, position = menu.transform.position });
            int taps = 0;
            menu.GetComponentInChildren<Button>().onClick.AddListener(() => ++taps);
            yield return null;
            // A press lasting even one frame can exceed the hold delay.
            Touch(TouchPhase.Began);
            Touch(TouchPhase.Ended);
            yield return null;
            Assert.AreEqual(1, taps);
            Assert.IsEmpty(Instances<HelpTooltip>());
            yield return AssertTooltipStaysClosed();
            Touch(TouchPhase.Began);
            yield return Visible();
            Touch(TouchPhase.Ended);
            yield return Until(() => Instances<HelpTooltip>().Length == 0);
        }

        [UnityTest]
        public IEnumerator NavigationSelectionChangesCancelDelayAndCloseShownTooltip()
        {
            Gamepad pad = AddDevice<Gamepad>();
            MenuScreen menu = OpenMenu();
            Gui.IsNavigationEnabled = true;
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadRight));
            yield return null;
            Assert.IsEmpty(Instances<HelpTooltip>());
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            Assert.IsEmpty(Instances<HelpTooltip>());
            yield return Visible();
            HelpTooltip first = Instances<HelpTooltip>()[0];
            Assert.AreSame(menu.GetComponentsInChildren<Button>()[1].gameObject, Events.currentSelectedGameObject);
            yield return Press(pad, GamepadButton.DpadLeft);
            Assert.IsTrue(!first);
            yield return Visible();
            Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui));
            yield return Until(() => Instances<HelpTooltip>().Length == 0);
        }

        [UnityTest]
        public IEnumerator DisablingOrDestroyingTheTriggerRevokesEvenUnfinishedContent()
        {
            Mouse mouse = AddDevice<Mouse>();
            ControlledLoader loader = new();
            MenuScreen menu = OpenMenu(loader);
            Button button = menu.GetComponentInChildren<Button>();
            MouseState here = new MouseState { position = button.transform.position };
            InputSystem.QueueStateEvent(mouse, here);
            yield return Until(() => loader.Loads.Count == 1);
            button.gameObject.SetActive(false);
            yield return Until(() => loader.Loads[0].Token.IsCancellationRequested);
            loader.Loads[0].Succeed(Prefab<HelpTooltip>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.IsEmpty(Instances<HelpTooltip>());
            button.gameObject.SetActive(true);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.one });
            yield return null;
            InputSystem.QueueStateEvent(mouse, here);
            yield return Until(() => loader.Loads.Count == 2);
            loader.Loads[1].Succeed(Prefab<HelpTooltip>());
            yield return Visible();
            UnityEngine.Object.Destroy(button.gameObject);
            yield return Until(() => Instances<HelpTooltip>().Length == 0);
        }

        [UnityTest]
        public IEnumerator FailedTooltipLogsTypeIdentifierAndReason()
        {
            Mouse mouse = AddDevice<Mouse>();
            ControlledLoader loader = new();
            MenuScreen menu = OpenMenu(loader);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = menu.transform.position });
            yield return Until(() => loader.Loads.Count == 1);
            LogAssert.Expect(LogType.Error, new Regex("HelpTooltip.*help.*offline"));
            loader.Loads[0].Fail("offline", 17);
        }
    }

    [GuiContent("promptTip")]
    public sealed class PromptTooltip : TooltipBase
    {
        protected override void OnShow() => Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui).Forget();
    }

    [GuiContent("help")]
    public sealed class HelpTooltip : TooltipBase { }
}
