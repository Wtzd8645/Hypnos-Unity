using System.Collections;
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
    public sealed class GuiTextInputTests : GuiFixture
    {
        // Virtual text events do not enter Unity's native IMGUI queue in batch mode.
        // Forward characters to TMP through its public keyboard event API.
        private Keyboard AddKeyboard()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            keyboard.onTextInput += character =>
            {
                GameObject selected = Events.currentSelectedGameObject;
                if (selected && selected.TryGetComponent(out TMP_InputField field) && field.isFocused)
                {
                    field.ProcessEvent(new Event { type = EventType.KeyDown, character = character });
                }
            };
            return keyboard;
        }

        [UnityTest]
        public IEnumerator HudOnlyTakesFocusWhileEditingAndKeepsTextWhenBlocked()
        {
            Mouse mouse = AddDevice<Mouse>();
            Keyboard keyboard = AddKeyboard();
            Gamepad pad = AddDevice<Gamepad>();
            HintsHud template = Prefab<HintsHud>("hints");
            InputField(template);
            Button(template, "Button_Send", Vector2.right * 160);
            ControlledTransition motion = Prefab<ConfirmDialog>("confirm").gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldEntrance = true;
            StartGui();
            HintsHud hud = Success(Gui.OpenHudAsync<HintsHud>(Gui));
            TMP_InputField field = hud.GetComponentInChildren<TMP_InputField>();
            Assert.IsNull(Gui.FocusedInterface);
            yield return Click(mouse);
            yield return Until(() => field.isFocused);
            InputSystem.QueueTextEvent(keyboard, 'x');
            yield return null;
            Assert.AreEqual("x", field.text);
            Assert.IsTrue(Gui.IsEnteringText);
            Assert.AreSame(hud, Gui.FocusedInterface);
            yield return Press(pad, GamepadButton.DpadRight);
            Assert.AreSame(field.gameObject, Events.currentSelectedGameObject);
            Assert.IsTrue(field.isFocused);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.one }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.one });
            yield return null;
            Assert.IsFalse(field.isFocused);
            Assert.IsFalse(Gui.IsEnteringText);
            Assert.IsNull(Gui.FocusedInterface);
            Gui.IsNavigationEnabled = false;
            yield return Click(mouse);
            yield return Until(() => field.isFocused);
            InputSystem.QueueTextEvent(keyboard, 'y');
            yield return null;
            string text = field.text;
            Assert.IsTrue(text.Contains("y"));
            Assert.IsFalse(Gui.IsBlocking);
            UniTask<GuiResult<ConfirmDialog>> opening = Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui);
            Assert.IsTrue(Gui.IsBlocking);
            Assert.IsNull(Gui.FocusedInterface);
            Assert.IsTrue(Gui.IsEnteringText);
            Assert.IsFalse(field.isFocused);
            Assert.AreEqual(text, field.text);
            yield return null;
            Assert.IsFalse(Gui.IsEnteringText);
            Instances<ConfirmDialog>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => opening.Status.IsCompleted());
            ConfirmDialog dialog = Success(opening);
            Assert.AreSame(dialog, Gui.FocusedInterface);
            UniTask close = dialog.CloseAsync();
            Assert.IsTrue(Gui.IsBlocking);
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsFalse(Gui.IsBlocking);
            Assert.IsNull(Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator DialogOpenedBeforeFieldActivationPreventsLateKeyboardInput()
        {
            Keyboard keyboard = AddKeyboard();
            InputField(Prefab<MenuScreen>("menu"));
            Button(Prefab<ConfirmDialog>("confirm"));
            StartGui();
            yield return null;
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            TMP_InputField field = menu.GetComponentInChildren<TMP_InputField>();
            Assert.AreSame(field.gameObject, Events.currentSelectedGameObject);
            ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui));
            InputSystem.QueueTextEvent(keyboard, 'a');
            yield return null;
            Assert.IsEmpty(field.text);
            Assert.IsFalse(field.isFocused);
            Assert.AreSame(dialog.GetComponentInChildren<Button>().gameObject, Events.currentSelectedGameObject);
        }

        [UnityTest]
        public IEnumerator DialogBlocksKeyboardTextAndSubmitThroughoutEntranceAndExit()
        {
            Keyboard keyboard = AddKeyboard();
            Gamepad pad = AddDevice<Gamepad>();
            Mouse mouse = AddDevice<Mouse>();
            MenuScreen template = Prefab<MenuScreen>("menu");
            Button(template, "Button_Send", Vector2.right * 160);
            InputField(template);
            ControlledTransition transition = Prefab<ConfirmDialog>("confirm").gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldEntrance = transition.shouldHoldExit = true;
            StartGui();
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            TMP_InputField field = menu.GetComponentInChildren<TMP_InputField>();
            int presses = 0;
            menu.GetComponentInChildren<Button>().onClick.AddListener(() => ++presses);
            yield return Click(mouse);
            yield return Until(() => field.isFocused);
            InputSystem.QueueTextEvent(keyboard, 'a');
            yield return null;
            Assert.AreEqual("a", field.text);
            UniTask<GuiResult<ConfirmDialog>> opening = Gui.OpenDialogAsync<ConfirmDialog, bool>(menu);
            IEnumerator TryInput()
            {
                InputSystem.QueueTextEvent(keyboard, 'b');
                yield return Press(pad, GamepadButton.DpadRight);
                yield return Press(pad, GamepadButton.South);
                Assert.AreEqual("a", field.text);
                Assert.IsFalse(field.isFocused);
                Assert.AreEqual(0, presses);
                Assert.IsNull(Events.currentSelectedGameObject);
            }
            yield return TryInput();
            Assert.IsFalse(opening.Status.IsCompleted());
            Instances<ConfirmDialog>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => opening.Status.IsCompleted());
            yield return TryInput();
            UniTask close = Success(opening).CloseAsync();
            yield return TryInput();
            Assert.IsTrue(Gui.IsBlocking);
            Assert.IsFalse(close.Status.IsCompleted());
            Instances<ConfirmDialog>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => close.Status.IsCompleted());
            Assert.AreSame(menu, Gui.FocusedInterface);
        }
    }
}
