using System.Collections;
using Blanketmen.Hypnos.Gui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    public abstract class OverlayFixture : GuiFixture
    {
        protected static int Order(Component view) => view.GetComponent<Canvas>().sortingOrder;

        protected static IEnumerator ClickAt(Mouse mouse, Vector2 point)
        {
            MouseState state = new MouseState { position = point };
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
            yield return null;
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
            yield return null;
        }

        protected UndoSnackbar SnackbarPrefab()
        {
            UndoSnackbar template = Prefab<UndoSnackbar>("undo");
            ((RectTransform)template.transform).sizeDelta = new Vector2(320, 100);
            Child<Image>(template, "Button_Undo").gameObject.AddComponent<GuiSnackbarAction>();
            return template;
        }
    }
}
