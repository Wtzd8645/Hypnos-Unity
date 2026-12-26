using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;

namespace Blanketmen.Hypnos.Gui
{
    // The input module can miss EndDrag while disabled. Track the original press
    // independently, since a touchscreen can reuse the same control for a later touch.
    internal readonly struct DragPointer
    {
        private readonly int pointerId;
        private readonly ButtonControl button;
        private readonly int touchId;

        internal bool IsPressed => button != null && button.device.added && button.isPressed &&
            (!(button.parent is TouchControl touch) || touch.touchId.ReadValue() == touchId);

        internal bool HasReleased => button != null && !IsPressed;

        internal DragPointer(PointerEventData data)
        {
            pointerId = data.pointerId;
            button = null;
            touchId = 0;
            if (data is ExtendedPointerEventData pointer)
            {
                if (pointer.device is Touchscreen screen)
                {
                    touchId = pointer.touchId;
                    foreach (TouchControl touch in screen.touches)
                    {
                        if (touch.touchId.ReadValue() == touchId && touch.press.isPressed)
                        {
                            button = touch.press;
                            break;
                        }
                    }
                }
                else if (pointer.device is Pointer device)
                {
                    button = device.press;
                }
            }
        }

        internal bool Matches(PointerEventData data) =>
            data.pointerId == pointerId && data.button == PointerEventData.InputButton.Left;
    }
}
