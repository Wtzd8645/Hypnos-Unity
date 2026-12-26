using System.Collections;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiBackTests : GuiFixture
    {
        private static readonly bool[] BothStates = { false, true };

        [UnityTest]
        public IEnumerator BackSkipsOnlyNonBlockingWindowsThatDisallowClose()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            Prefab<ScreenMenu>("menu");
            Prefab<ScreenMap>("map");
            Prefab<WindowSettings>("settings");
            Prefab<WindowPanel>("panel");
            Prefab<PopupMenu>("popup");
            Prefab<DialogConfirm>("confirm");
            StartGui();
            int calls = 0;
            Gui.BackRequested += () => ++calls;
            ScreenMenu menu = Success(Gui.OpenScreenAsync<ScreenMenu>());
            ScreenMap map = Success(Gui.OpenScreenAsync<ScreenMap, int>(1));
            WindowSettings skip = Success(Gui.OpenWindowAsync<WindowSettings, int>(Gui, 1, canCloseOnBack: false));
            WindowPanel window = Success(Gui.OpenWindowAsync<WindowPanel>(Gui));
            PopupMenu popup = Success(Gui.OpenPopupAsync<PopupMenu>(Gui, new PopupPlacement(Vector2.zero)));
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(!popup && window && skip && map);
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(!window && skip && map);
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(!map && skip && menu);
            Assert.AreEqual(0, calls);
            yield return Press(keyboard, Key.Escape);
            Assert.AreEqual(1, calls);

            Success(Gui.OpenWindowAsync<WindowSettings, int>(Gui, 2, isBlocking: true, canCloseOnBack: false));
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(skip);
            Assert.AreEqual(1, calls);
            Success(Gui.OpenWindowAsync<WindowSettings, int>(Gui, 3, isBlocking: true, canCloseOnBack: true));
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(!skip);
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui));
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(dialog);
            Assert.AreEqual(1, calls);
        }

        [UnityTest]
        public IEnumerator BackReachesGameWhileFirstScreenIsLoadingWithoutADisplayedTarget()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            ControlledLoader loader = new();
            StartGui(loader);
            int calls = 0;
            Gui.BackRequested += () => ++calls;
            UniTask<GuiResult<ScreenMenu>> opening = Gui.OpenScreenAsync<ScreenMenu>();
            yield return Press(keyboard, Key.Escape);
            Assert.AreEqual(1, calls);
            Assert.IsFalse(opening.Status.IsCompleted());
            loader.Loads[0].Cancel();
            Assert.AreEqual(GuiStatus.Canceled, opening.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator BackStopsAtTransitioningWindowButClosesItDuringScreenLoad()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            ControlledLoader loader = new();
            Prefab<WindowSettings>("settings");
            ControlledTransition motion = Prefab<WindowPanel>("panel").gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldEntrance = motion.shouldHoldExit = true;
            StartGui(loader);
            int calls = 0;
            Gui.BackRequested += () => ++calls;
            WindowSettings behind = Success(Gui.OpenWindowAsync<WindowSettings, int>(Gui, 1));
            UniTask<GuiResult<WindowPanel>> pending = Gui.OpenWindowAsync<WindowPanel>(Gui);
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(behind);
            Assert.IsFalse(pending.Status.IsCompleted());
            motion = Instances<WindowPanel>()[0].GetComponent<ControlledTransition>();
            motion.Complete();
            yield return Until(() => pending.Status.IsCompleted());
            WindowPanel window = Success(pending);
            UniTask<GuiResult<ScreenMenu>> loading = Gui.OpenScreenAsync<ScreenMenu>();
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(motion.IsExiting);
            loader.Loads[0].Cancel();
            Assert.AreEqual(GuiStatus.Canceled, loading.GetAwaiter().GetResult().Status);
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(window && behind);
            Assert.AreEqual(0, calls);
            motion.Complete();
            yield return Until(() => !window);
            Assert.IsTrue(behind);
        }

        [UnityTest]
        public IEnumerator OnePressEndsEditingThenCancelsDialogThenPopsScreenThenNotifiesGame(
            [ValueSource(nameof(BothStates))] bool shouldUseGamepad)
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            Gamepad pad = AddDevice<Gamepad>();
            Mouse mouse = AddDevice<Mouse>();
            Prefab<ScreenMenu>("menu");
            Prefab<ScreenHome>("home");
            InputField(Prefab<DialogConfirm>("confirm"));
            Prefab<DialogPrompt>("prompt");
            Config.IsNavigationEnabled = false;
            StartGui();
            int calls = 0;
            Gui.BackRequested += () => ++calls;
            IEnumerator Back() => shouldUseGamepad ? Press(pad, GamepadButton.East) : Press(keyboard, Key.Escape);
            ScreenMenu menu = Success(Gui.OpenScreenAsync<ScreenMenu>());
            ScreenHome home = Success(Gui.OpenScreenAsync<ScreenHome, int>(0));
            DialogPrompt locked = Success(Gui.OpenDialogAsync<DialogPrompt, int>(Gui));
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui, true));
            UniTask<GuiResult<bool>> choice = dialog.WaitAsync();
            yield return Click(mouse);
            yield return Until(() => Gui.IsEnteringText);
            yield return Back();
            Assert.IsFalse(dialog.GetComponentInChildren<TMP_InputField>().isFocused);
            Assert.IsFalse(Gui.IsEnteringText);
            Assert.IsFalse(choice.Status.IsCompleted());
            yield return Back();
            yield return Until(() => choice.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, choice.GetAwaiter().GetResult().Status);
            yield return Back();
            Assert.IsTrue(locked.GetComponent<Canvas>().enabled);
            UniTask close = locked.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Gui.IsBackEnabled = false;
            yield return Back();
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);
            Gui.IsBackEnabled = true;
            yield return Back();
            yield return Until(() => !home);
            Assert.IsTrue(menu.GetComponent<Canvas>().enabled);
            Assert.AreEqual(0, calls);
            if (shouldUseGamepad)
            {
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.East));
            }
            else
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            }
            yield return null;
            yield return null;
            yield return null;
            Assert.AreEqual(1, calls);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            close = menu.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            yield return Back();
            Assert.AreEqual(2, calls);
            Gui.IsBackEnabled = false;
            yield return Back();
            Assert.AreEqual(2, calls);
        }

        [UnityTest]
        public IEnumerator FieldCancelDuringModuleProcessingCannotAlsoDismissDialog(
            [ValueSource(nameof(BothStates))] bool isBackEnabled)
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            InputField(Prefab<DialogConfirm>("confirm"));
            Config.IsBackEnabled = isBackEnabled;
            StartGui();
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui, true));
            TMP_InputField field = dialog.GetComponentInChildren<TMP_InputField>();
            // TMP 3 consumes UpdateSelected and has no ICancelHandler. Give that field
            // its own Escape handling at the point where it reads native keyboard events.
            if (!(field is ICancelHandler))
            {
                EventTrigger.Entry cancel = new EventTrigger.Entry { eventID = EventTriggerType.UpdateSelected };
                cancel.callback.AddListener(data =>
                {
                    if (keyboard.escapeKey.wasPressedThisFrame)
                    {
                        field.DeactivateInputField();
                        data.Use();
                    }
                });
                field.gameObject.AddComponent<EventTrigger>().triggers.Add(cancel);
            }
            yield return Until(() => Gui.IsEnteringText);
            yield return Press(keyboard, Key.Escape);
            Assert.IsFalse(field.isFocused);
            Assert.IsFalse(Gui.IsEnteringText);
            Assert.IsTrue(dialog && dialog.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator BackIgnoresScreenRequestsAndTransitionsButStillReachesDialogDuringLoad()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            ControlledLoader loader = new ControlledLoader();
            ControlledTransition screen = Prefab<ScreenMenu>("menu").gameObject.AddComponent<ControlledTransition>();
            screen.shouldHoldEntrance = screen.shouldHoldExit = true;
            ControlledTransition dialog = Prefab<DialogConfirm>("confirm").gameObject.AddComponent<ControlledTransition>();
            dialog.shouldHoldEntrance = dialog.shouldHoldExit = true;
            StartGui(loader);
            int calls = 0;
            Gui.BackRequested += () => ++calls;
            UniTask<GuiResult<ScreenMenu>> opening = Gui.OpenScreenAsync<ScreenMenu>();
            yield return Press(keyboard, Key.Escape);
            Assert.IsFalse(opening.Status.IsCompleted());
            Instances<ScreenMenu>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => opening.Status.IsCompleted());
            ScreenMenu menu = Success(opening);
            UniTask<GuiResult<ScreenMap>> map = Gui.OpenScreenAsync<ScreenMap, int>(1);
            yield return Press(keyboard, Key.Escape);
            Assert.AreEqual(0, calls);
            UniTask<GuiResult<DialogConfirm>> prompt = Gui.OpenDialogAsync<DialogConfirm, bool>(Gui, true);
            yield return Press(keyboard, Key.Escape);
            Assert.IsFalse(prompt.Status.IsCompleted());
            Instances<DialogConfirm>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => prompt.Status.IsCompleted());
            DialogConfirm confirm = Success(prompt);
            UniTask<GuiResult<bool>> choice = confirm.WaitAsync();
            yield return Press(keyboard, Key.Escape);
            Assert.IsTrue(confirm.GetComponent<ControlledTransition>().IsExiting);
            loader.Loads[0].Cancel();
            Assert.AreEqual(GuiStatus.Canceled, map.GetAwaiter().GetResult().Status);
            yield return Press(keyboard, Key.Escape);
            Assert.IsFalse(choice.Status.IsCompleted());
            confirm.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => choice.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, choice.GetAwaiter().GetResult().Status);
            UniTask close = menu.CloseAsync();
            yield return Press(keyboard, Key.Escape);
            Assert.IsFalse(close.Status.IsCompleted());
            menu.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => close.Status.IsCompleted());
            Assert.AreEqual(0, calls);
        }

        [UnityTest]
        public IEnumerator BackAndNavigationSwitchIndependentlyWhilePointerStillWorks()
        {
            Gamepad pad = AddDevice<Gamepad>();
            Keyboard keyboard = AddDevice<Keyboard>();
            Mouse mouse = AddDevice<Mouse>();
            ScreenMenu template = Prefab<ScreenMenu>("menu");
            Button(template);
            Button(template, "Button_Next", Vector2.right * 160);
            Prefab<DialogConfirm>("confirm");
            Config.IsBackEnabled = Config.IsNavigationEnabled = false;
            StartGui();
            int calls = 0;
            int presses = 0;
            Gui.BackRequested += () => ++calls;
            ScreenMenu menu = Success(Gui.OpenScreenAsync<ScreenMenu>());
            Button[] buttons = menu.GetComponentsInChildren<Button>();
            buttons[0].onClick.AddListener(() => ++presses);
            yield return Press(keyboard, Key.Escape);
            Assert.AreEqual(0, calls);
            Assert.IsFalse(Events.sendNavigationEvents);
            Assert.IsNull(Events.currentSelectedGameObject);
            yield return Click(mouse);
            Assert.AreEqual(1, presses);
            yield return Press(pad, GamepadButton.DpadRight);
            yield return Press(pad, GamepadButton.South);
            Assert.AreSame(buttons[0].gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(1, presses);
            Gui.IsNavigationEnabled = true;
            yield return null;
            Assert.IsTrue(Events.sendNavigationEvents);
            yield return Press(keyboard, Key.Enter);
            Assert.AreEqual(2, presses);
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui, true));
            yield return Press(pad, GamepadButton.East);
            Assert.IsTrue(dialog.GetComponent<Canvas>().enabled);
            Gui.IsBackEnabled = true;
            Gui.IsNavigationEnabled = false;
            yield return Press(keyboard, Key.Escape);
            yield return Until(() => !dialog);
            Assert.IsNull(Events.currentSelectedGameObject);
            yield return Press(pad, GamepadButton.East);
            Assert.AreEqual(1, calls);
            Gui.IsNavigationEnabled = true;
            Gui.IsBackEnabled = false;
            yield return null;
            Assert.AreSame(buttons[0].gameObject, Events.currentSelectedGameObject);
            yield return Press(keyboard, Key.Escape);
            Assert.AreEqual(1, calls);
        }

        [UnityTest]
        public IEnumerator ConfiguredActionWorksIndependentlyOfModuleAndPreservesSharedState(
            [ValueSource(nameof(BothStates))] bool isInitiallyEnabled)
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            InputActionAsset asset = ScriptableObject.CreateInstance<InputActionAsset>();
            InputAction action = asset.AddActionMap("Game").AddAction("Return", InputActionType.Button, "<Keyboard>/b");
            Config.BackAction = InputActionReference.Create(action);
            try
            {
                if (isInitiallyEnabled)
                {
                    action.Enable();
                }
                StartGui();
                int calls = 0;
                Gui.BackRequested += () => ++calls;
                Events.GetComponent<InputSystemUIInputModule>().enabled = false;
                yield return Press(keyboard, Key.Escape);
                Assert.AreEqual(0, calls);
                yield return Press(keyboard, Key.B);
                Assert.AreEqual(1, calls);
                Gui.Dispose();
                Assert.AreEqual(isInitiallyEnabled, action.enabled);
                yield return Press(keyboard, Key.B);
                Assert.AreEqual(1, calls);
            }
            finally
            {
                action.Disable();
                Object.Destroy(Config.BackAction);
                Object.Destroy(asset);
            }
        }
    }
}
