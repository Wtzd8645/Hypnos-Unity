using System.Collections;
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
    public sealed class GuiNavigationTests : GuiFixture
    {
        private static readonly GamepadButton[] Directions =
        {
            GamepadButton.DpadLeft, GamepadButton.DpadRight, GamepadButton.DpadUp, GamepadButton.DpadDown
        };

        [UnityTest]
        public IEnumerator DialogContainsAutomaticAndExplicitMovesWithoutChangingBackgroundButtons()
        {
            Gamepad pad = AddDevice<Gamepad>();
            MenuScreen template = Prefab<MenuScreen>("menu");
            Button(template, "Button_Left", Vector2.left * 150);
            Button(template, "Button_Right", Vector2.right * 150);
            Button(template, "Button_Up", Vector2.up * 150);
            Button(template, "Button_Down", Vector2.down * 150);
            Button(Prefab<ConfirmDialog>("confirm"));
            StartGui();
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            Button[] behind = menu.GetComponentsInChildren<Button>();
            foreach (Button button in behind)
            {
                ColorBlock tint = button.colors;
                tint.normalColor = Color.cyan;
                button.colors = tint;
            }
            ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(menu));
            Button current = dialog.GetComponentInChildren<Button>();
            yield return Until(() => System.Array.TrueForAll(behind, b => b.targetGraphic.canvasRenderer.GetColor() == Color.cyan));
            Assert.AreSame(current.gameObject, Events.currentSelectedGameObject);
            // A control may also have its own runtime tint, distinct from the normal ColorBlock.
            ColorBlock instant = behind[0].colors;
            instant.fadeDuration = 0;
            behind[0].colors = instant;
            behind[0].targetGraphic.canvasRenderer.SetColor(Color.magenta);
            behind[1].targetGraphic.canvasRenderer.SetColor(Color.yellow);
            Color[] colors = System.Array.ConvertAll(behind, b => b.targetGraphic.canvasRenderer.GetColor());
            Navigation[] settings = System.Array.ConvertAll(behind, b => b.navigation);
            int presses = 0;
            current.onClick.AddListener(() => ++presses);
            foreach (Navigation.Mode mode in new[] { Navigation.Mode.Automatic, Navigation.Mode.Explicit })
            {
                Navigation navigation = new Navigation
                {
                    mode = mode, selectOnLeft = behind[0], selectOnRight = behind[1],
                    selectOnUp = behind[2], selectOnDown = behind[3]
                };
                current.navigation = navigation;
                foreach (GamepadButton direction in Directions)
                {
                    yield return Press(pad, direction);
                    Assert.AreSame(current.gameObject, Events.currentSelectedGameObject);
                    Assert.AreEqual(navigation, current.navigation);
                    for (int i = 0; i < behind.Length; ++i)
                    {
                        Assert.IsTrue(behind[i].IsInteractable());
                        Assert.AreEqual(settings[i], behind[i].navigation);
                        Assert.AreEqual(colors[i], behind[i].targetGraphic.canvasRenderer.GetColor());
                    }
                }
                yield return Press(pad, GamepadButton.South);
            }
            Assert.AreEqual(2, presses);
        }

        [UnityTest]
        public IEnumerator RestrictingNavigationPreservesRuntimeSpriteOverrides()
        {
            Gamepad pad = AddDevice<Gamepad>();
            Button(Prefab<MenuScreen>("menu"));
            Button(Prefab<ConfirmDialog>("confirm"));
            StartGui();
            Button button = Success(Gui.OpenScreenAsync<MenuScreen>()).GetComponentInChildren<Button>();
            Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui));
            button.transition = Selectable.Transition.SpriteSwap;
            Sprite icon = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.zero);
            try
            {
                button.image.overrideSprite = icon;
                yield return Press(pad, GamepadButton.DpadLeft);
                Assert.AreSame(icon, button.image.overrideSprite);
            }
            finally
            {
                Object.Destroy(icon);
            }
        }

        [UnityTest]
        public IEnumerator ReturningRestoresPreviousThenInitialThenFirstUsableControl()
        {
            Gamepad pad = AddDevice<Gamepad>();
            MenuScreen template = Prefab<MenuScreen>("menu");
            Button(template, "Button_First", Vector2.left * 160);
            template.InitialSelection = Button(template, "Button_Start");
            Button(template, "Button_Last", Vector2.right * 160);
            Prefab<ConfirmDialog>("confirm");
            StartGui();
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            Button[] buttons = menu.GetComponentsInChildren<Button>();
            yield return null;
            Assert.AreSame(buttons[1].gameObject, Events.currentSelectedGameObject);
            yield return Press(pad, GamepadButton.DpadRight);
            Assert.AreSame(buttons[2].gameObject, Events.currentSelectedGameObject);
            for (int i = 2; i >= 0; --i)
            {
                ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(menu));
                Assert.IsNull(Events.currentSelectedGameObject);
                if (i == 1)
                {
                    buttons[2].enabled = false;
                }
                if (i == 0)
                {
                    Object.Destroy(buttons[1].gameObject);
                    yield return null;
                }
                UniTask close = dialog.CloseAsync();
                yield return Until(() => close.Status.IsCompleted());
                Assert.AreSame(buttons[i].gameObject, Events.currentSelectedGameObject);
            }
        }

        [UnityTest]
        public IEnumerator BlankClickOrDisabledSelectionConsumesNextMoveOrSubmit()
        {
            Gamepad pad = AddDevice<Gamepad>();
            Mouse mouse = AddDevice<Mouse>();
            MenuScreen template = Prefab<MenuScreen>("menu");
            Button(template, "Button_First", Vector2.left * 160);
            Button(template, "Button_Last", Vector2.right * 160);
            StartGui();
            Button[] buttons = Success(Gui.OpenScreenAsync<MenuScreen>()).GetComponentsInChildren<Button>();
            int presses = 0;
            buttons[1].onClick.AddListener(() => ++presses);
            yield return Click(mouse);
            Assert.IsNull(Events.currentSelectedGameObject);
            yield return Press(pad, GamepadButton.DpadRight);
            Assert.AreSame(buttons[0].gameObject, Events.currentSelectedGameObject);
            buttons[0].enabled = false;
            yield return Press(pad, GamepadButton.South);
            Assert.AreSame(buttons[1].gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(0, presses);
            yield return Press(pad, GamepadButton.South);
            Assert.AreEqual(1, presses);
            buttons[0].enabled = true;
            buttons[0].onClick.AddListener(() => ++presses);
            Object.Destroy(buttons[1].gameObject);
            yield return null;
            yield return Press(pad, GamepadButton.South);
            Assert.AreSame(buttons[0].gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(1, presses);
        }

        [UnityTest]
        public IEnumerator ClickingHudButtonDoesNotGiveItNavigationOrSubmit()
        {
            Gamepad pad = AddDevice<Gamepad>();
            Mouse mouse = AddDevice<Mouse>();
            HintsHud template = Prefab<HintsHud>("hints");
            Button(template);
            Button(template, "Button_Next", Vector2.right * 160);
            StartGui();
            Button[] buttons = Success(Gui.OpenHudAsync<HintsHud>(Gui)).GetComponentsInChildren<Button>();
            int presses = 0;
            foreach (Button button in buttons)
            {
                button.onClick.AddListener(() => ++presses);
            }
            yield return Click(mouse);
            yield return Press(pad, GamepadButton.DpadRight);
            yield return Press(pad, GamepadButton.South);
            Assert.IsNull(Events.currentSelectedGameObject);
            Assert.AreEqual(1, presses);
        }
    }
}
