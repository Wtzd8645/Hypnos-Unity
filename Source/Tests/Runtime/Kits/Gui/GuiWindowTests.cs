using System.Collections;
using System.Threading;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiWindowTests : OverlayFixture
    {
        [UnityTest]
        public IEnumerator ReopeningImmediatelyChangesPointerNavigationAndEditingBehindWindow()
        {
            Mouse mouse = AddDevice<Mouse>();
            Gamepad pad = AddDevice<Gamepad>();
            MenuScreen template = Prefab<MenuScreen>("menu");
            Button(template, "Button_First", Vector2.left * 150);
            Button(template, "Button_Next");
            TMP_InputField input = InputField(template);
            input.textViewport.gameObject.AddComponent<RectMask2D>();
            ((RectTransform)input.transform).anchoredPosition = Vector2.left * 300;
            Prefab<SettingsWindow>("settings");
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            Button[] buttons = screen.GetComponentsInChildren<Button>();
            TMP_InputField field = screen.GetComponentInChildren<TMP_InputField>();
            int clicks = 0;
            buttons[0].onClick.AddListener(() => ++clicks);
            SettingsWindow window = Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 1));
            ((RectTransform)window.transform).anchoredPosition = Vector2.right * 160;
            yield return UseScreen(1);
            yield return ClickAt(mouse, field.transform.position);
            yield return Until(() => field.isFocused && Gui.IsEnteringText);
            Assert.AreSame(window, Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 2, isBlocking: true)));
            Assert.IsFalse(field.isFocused);
            yield return ClickAt(mouse, buttons[0].transform.position);
            yield return Press(pad, GamepadButton.DpadRight);
            Assert.IsTrue(Gui.IsBlocking && Gui.IsMouseOverGui);
            Assert.IsFalse(Gui.IsEnteringText);
            Assert.AreSame(window, Gui.FocusedInterface);
            Assert.IsNull(Events.currentSelectedGameObject);
            Assert.AreEqual(1, clicks);

            Assert.AreSame(window, Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 3, isBlocking: false)));
            yield return UseScreen(2);
            yield return ClickAt(mouse, field.transform.position);
            yield return Until(() => field.isFocused && Gui.IsEnteringText);

            IEnumerator UseScreen(int expectedClicks)
            {
                yield return ClickAt(mouse, buttons[0].transform.position);
                Assert.IsTrue(Gui.IsBlocking && Gui.IsMouseOverGui);
                Assert.AreSame(screen, Gui.FocusedInterface);
                Assert.AreEqual(expectedClicks, clicks);
                yield return Press(pad, GamepadButton.DpadRight);
                Assert.AreSame(buttons[1].gameObject, Events.currentSelectedGameObject);
            }
        }

        [UnityTest]
        public IEnumerator BlockingCoversOutsidePressFromEntranceThroughExit()
        {
            Mouse mouse = AddDevice<Mouse>();
            Gamepad pad = AddDevice<Gamepad>();
            Button(Prefab<PanelWindow>("panel"));
            ControlledTransition template = Prefab<SettingsWindow>("settings").gameObject.AddComponent<ControlledTransition>();
            template.shouldHoldEntrance = template.shouldHoldExit = true;
            StartGui();
            PanelWindow behind = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            int clicks = 0;
            behind.GetComponentInChildren<Button>().onClick.AddListener(() => ++clicks);
            Assert.IsFalse(Gui.IsBlocking);
            UniTask<GuiResult<SettingsWindow>> pending = Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 1, isBlocking: true);
            SettingsWindow window = Instances<SettingsWindow>()[0];
            ((RectTransform)window.transform).anchoredPosition = Vector2.right * 160;
            ControlledTransition motion = window.GetComponent<ControlledTransition>();
            yield return CheckBlocked();
            Assert.IsFalse(pending.Status.IsCompleted());
            motion.Complete();
            yield return Until(() => pending.Status.IsCompleted());
            Assert.AreSame(window, Success(pending));
            yield return CheckBlocked();
            Assert.AreSame(window, Gui.FocusedInterface);
            UniTask close = window.CloseAsync();
            yield return CheckBlocked();
            Assert.IsFalse(close.Status.IsCompleted());
            motion.Complete();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsFalse(Gui.IsBlocking);
            yield return Click(mouse);
            Assert.AreEqual(1, clicks);

            IEnumerator CheckBlocked()
            {
                Assert.IsTrue(Gui.IsBlocking);
                yield return Click(mouse);
                yield return Press(pad, GamepadButton.South);
                Assert.AreEqual(0, clicks);
                Assert.IsTrue(window && behind);
                yield return ClickAt(mouse, Vector2.one);
                Assert.IsTrue(Gui.IsMouseOverGui);
            }
        }

        [UnityTest]
        public IEnumerator CanceledReopensRestoreLastLiveSettingsDuringLoadAndEntrance()
        {
            Mouse mouse = AddDevice<Mouse>();
            Keyboard keyboard = AddDevice<Keyboard>();
            ControlledLoader loader = new();
            Prefab<PanelWindow>("panel");
            StartGui(loader);
            PanelWindow owner = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            UniTask<GuiResult<SettingsWindow>> first = Gui.OpenWindowAsync<SettingsWindow, int>(
                owner, 1, isBlocking: true, canCloseOnBack: false);
            using CancellationTokenSource second = new();
            UniTask<GuiResult<SettingsWindow>> canceled = Gui.OpenWindowAsync<SettingsWindow, int>(
                Gui, 2, cancellationToken: second.Token);
            second.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            SettingsWindow template = Prefab<SettingsWindow>();
            template.gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            loader.Loads[0].Succeed(template);
            SettingsWindow window = Instances<SettingsWindow>()[0];
            Assert.AreEqual(1, window.Number);
            Assert.IsTrue(Gui.IsBlocking);
            using CancellationTokenSource third = new();
            UniTask<GuiResult<SettingsWindow>> next = Gui.OpenWindowAsync<SettingsWindow, int>(
                Gui, 3, cancellationToken: third.Token);
            Assert.AreEqual(3, window.Number);
            Assert.IsFalse(Gui.IsBlocking);
            third.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, next.GetAwaiter().GetResult().Status);
            Assert.IsTrue(Gui.IsBlocking);
            Assert.AreEqual(1, window.Number);
            window.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => first.Status.IsCompleted());
            Assert.AreSame(window, Success(first));
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(window && owner);
            yield return ClickAt(mouse, Vector2.one);
            Assert.IsTrue(Gui.IsMouseOverGui);
            Success(Gui.OpenWindowAsync<SettingsWindow, int>(owner, 4));
            Assert.IsFalse(Gui.IsBlocking);
            yield return null;
            Assert.IsFalse(Gui.IsMouseOverGui);
            owner.CloseAsync().Forget();
            yield return Until(() => !owner);
            Assert.IsTrue(!window);
        }

        [UnityTest]
        public IEnumerator CancelingDuringReopenCancelsOnlyTheResultAndAppliesAllSettings()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            Prefab<SettingsWindow>("settings");
            Prefab<PanelWindow>("panel");
            StartGui();
            SettingsWindow window = Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 1));
            PanelWindow owner = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            Assert.Less(Order(window), Order(owner));
            using CancellationTokenSource token = new();
            int deliveries = 0;
            window.NumberChanged += _ =>
            {
                ++deliveries;
                token.Cancel();
            };
            UniTask<GuiResult<SettingsWindow>> canceled = Gui.OpenWindowAsync<SettingsWindow, int>(
                owner, 2, isBlocking: true, canCloseOnBack: false, cancellationToken: token.Token);
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            Assert.AreEqual(1, deliveries);
            Assert.AreEqual(2, window.Number);
            Assert.Greater(Order(window), Order(owner));
            Assert.AreSame(window, Gui.FocusedInterface);
            Assert.IsTrue(Gui.IsBlocking);
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(window && owner);
            owner.CloseAsync().Forget();
            yield return Until(() => !owner);
            Assert.IsTrue(!window);
        }

        [UnityTest]
        public IEnumerator SameWindowRemainsDraggableWhenBlockingChanges()
        {
            Mouse mouse = AddDevice<Mouse>();
            SettingsWindow template = Prefab<SettingsWindow>("settings");
            Child<Image>(template, "Handle_Move").gameObject.AddComponent<GuiWindowDrag>();
            StartGui();
            SettingsWindow window = Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 1));
            yield return Drag(Vector2.right);
            Assert.AreSame(window, Success(Gui.OpenWindowAsync<SettingsWindow, int>(Gui, 2, isBlocking: true)));
            yield return Drag(Vector2.left);

            IEnumerator Drag(Vector2 direction)
            {
                Vector2 start = window.transform.position;
                MouseState state = new MouseState { position = start };
                InputSystem.QueueStateEvent(mouse, state);
                yield return null;
                InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
                yield return null;
                state.position += direction * 40;
                InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
                yield return null;
                Assert.Greater(Vector2.Dot((Vector2)window.transform.position - start, direction), 0);
            }
        }

        [UnityTest]
        public IEnumerator WindowBackgroundRaisesItAndTransitionsIgnoreBack()
        {
            Mouse mouse = AddDevice<Mouse>();
            Keyboard keyboard = AddDevice<Keyboard>();
            PanelWindow template = Prefab<PanelWindow>("panel");
            template.gameObject.AddComponent<Image>().raycastTarget = false;
            ControlledTransition transition = template.gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldEntrance = transition.shouldHoldExit = true;
            StartGui();
            UniTask<GuiResult<PanelWindow>> opening = Gui.OpenWindowAsync<PanelWindow>(Gui);
            yield return Press(keyboard, Key.Escape);
            Assert.IsFalse(opening.Status.IsCompleted());
            Instances<PanelWindow>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => opening.Status.IsCompleted());
            PanelWindow first = Success(opening);
            transition.shouldHoldEntrance = false;
            opening = Gui.OpenWindowAsync<PanelWindow>(Gui);
            yield return Until(() => opening.Status.IsCompleted());
            PanelWindow second = Success(opening);
            ((RectTransform)second.transform).anchoredPosition = Vector2.right * 140;
            yield return Click(mouse);
            Assert.AreSame(first, Gui.FocusedInterface);
            Assert.Greater(Order(first), Order(second));
            yield return Press(keyboard, Key.Escape);
            yield return Press(keyboard, Key.Escape);
            first.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => !first);
            Assert.AreSame(second, Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator PressRaisesOnlyTheHitWindowAndScreenNavigationStaysBehind()
        {
            Mouse mouse = AddDevice<Mouse>();
            Gamepad pad = AddDevice<Gamepad>();
            Button(Prefab<PanelWindow>("panel"));
            MenuScreen template = Prefab<MenuScreen>("menu");
            Button(template, "Button_Left", Vector2.left * 240);
            Button(template, "Button_Right", Vector2.left * 125);
            StartGui();
            MenuScreen screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            PanelWindow first = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            PanelWindow second = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            PanelWindow third = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            ((RectTransform)second.transform).anchoredPosition = Vector2.right * 60;
            ((RectTransform)third.transform).anchoredPosition = Vector2.right * 90;
            int presses = 0;
            first.GetComponentInChildren<Button>().onClick.AddListener(() => ++presses);
            Assert.AreSame(third, Gui.FocusedInterface);
            yield return Click(mouse);
            Assert.AreEqual(1, presses);
            Assert.AreSame(first, Gui.FocusedInterface);
            Assert.Greater(Order(first), Order(third));
            Assert.Greater(Order(third), Order(second));
            Button[] buttons = screen.GetComponentsInChildren<Button>();
            yield return ClickAt(mouse, buttons[0].transform.position);
            Assert.AreSame(screen, Gui.FocusedInterface);
            Assert.Greater(Order(second), Order(screen));
            yield return Press(pad, GamepadButton.DpadRight);
            yield return Press(pad, GamepadButton.DpadRight);
            Assert.AreSame(buttons[1].gameObject, Events.currentSelectedGameObject);
        }
    }

    [GuiContent("panel", AllowsMultiple = true)]
    public sealed class PanelWindow : WindowBase { }
}
