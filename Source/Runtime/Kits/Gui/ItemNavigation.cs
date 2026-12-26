using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    internal sealed class ItemNavigation : MonoBehaviour, IUpdateSelectedHandler, IMoveHandler
    {
        internal GuiCollection Owner;
        internal RectTransform Item;
        internal Selectable Control;

        private Navigation original;
        private Navigation redirect;
        private (int step, bool isHorizontal, bool shouldOnlyReveal) pending;

        private void OnDisable() => Restore();

        private void LateUpdate() => Restore();

        public void OnUpdateSelected(BaseEventData eventData)
        {
            if (eventData.used || Owner == null || !Owner.isActiveAndEnabled || Control == null ||
                !Control.isActiveAndEnabled)
            {
                return;
            }

            Vector2 move = GuiNavigation.Move(EventSystem.current);
            bool isHorizontal = Mathf.Abs(move.x) > Mathf.Abs(move.y);
            if (move == Vector2.zero)
            {
                return;
            }

            int step = (isHorizontal ? move.x : -move.y) > 0 ? 1 : -1;
            bool isOffscreen = Owner.IsOffscreen(Item);
            bool shouldKeepInput = KeepsInput(isHorizontal, step);
            // Only OnMove confirms a move. A held stick also sends updates between repeats.
            if (isOffscreen)
            {
                pending = (step, isHorizontal, shouldKeepInput);
            }
            if (shouldKeepInput)
            {
                return;
            }

            // A null link lets uGUI change a slider or scrollbar value. Point back
            // to the control while waiting for its line, or at a navigation boundary.
            Selectable next = Control;
            if (!isOffscreen)
            {
                Selectable native = NativeTarget(isHorizontal, step);
                Selectable target = Target(isHorizontal, step, native);
                next = target ? target : Control;
                if (next == native)
                {
                    return;
                }
            }

            // Avoid a transient selection before the collection resolves the move.
            original = Control.navigation;
            redirect = new Navigation { mode = Navigation.Mode.Explicit };
            if (isHorizontal)
            {
                redirect.selectOnLeft = redirect.selectOnRight = next;
            }
            else
            {
                redirect.selectOnUp = redirect.selectOnDown = next;
            }
            GuiInput.SetNavigation(Control, redirect);
        }

        public void OnMove(AxisEventData eventData)
        {
            (int step, bool isHorizontal, bool shouldOnlyReveal) = pending;
            Restore();
            if (step == 0 || Owner == null || !Owner.isActiveAndEnabled || eventData.selectedObject != gameObject)
            {
                return;
            }

            Owner.RevealLine(Item);
            if (shouldOnlyReveal || this == null || Owner == null || Control == null || eventData.used ||
                eventData.selectedObject != gameObject)
            {
                return;
            }
            Selectable next = Target(isHorizontal, step, NativeTarget(isHorizontal, step));
            if (next != null && next.isActiveAndEnabled)
            {
                eventData.selectedObject = next.gameObject;
            }
        }

        private bool KeepsInput(bool isHorizontal, int step)
        {
            Navigation links = Control.navigation;
            if (links.mode == Navigation.Mode.None)
            {
                return true;
            }
            bool canAdjustValue = Control switch
            {
                Slider slider => isHorizontal == (slider.direction == Slider.Direction.LeftToRight ||
                    slider.direction == Slider.Direction.RightToLeft),
                Scrollbar bar => isHorizontal == (bar.direction == Scrollbar.Direction.LeftToRight ||
                    bar.direction == Scrollbar.Direction.RightToLeft),
                _ => false
            };
            if (!canAdjustValue)
            {
                return false;
            }
            if (links.mode == Navigation.Mode.Explicit)
            {
                Selectable target = isHorizontal
                    ? (step > 0 ? links.selectOnRight : links.selectOnLeft)
                    : (step > 0 ? links.selectOnDown : links.selectOnUp);
                return target == null;
            }
            Navigation.Mode axis = isHorizontal ? Navigation.Mode.Horizontal : Navigation.Mode.Vertical;
            // Slider and Scrollbar reserve their value axis in Automatic mode.
            return links.mode == Navigation.Mode.Automatic || (links.mode & axis) == 0;
        }

        private Selectable NativeTarget(bool isHorizontal, int step) => isHorizontal
            ? (step > 0 ? Control.FindSelectableOnRight() : Control.FindSelectableOnLeft())
            : (step > 0 ? Control.FindSelectableOnDown() : Control.FindSelectableOnUp());

        private Selectable Target(bool isHorizontal, int step, Selectable native)
        {
            if (native != null && native.transform.IsChildOf(Item))
            {
                return native;
            }
            return Owner.Neighbor(this, step, isHorizontal != Owner.IsHorizontal, native);
        }

        private void Restore()
        {
            // The GUI may already have restored the unrestricted links at the end of input.
            if (redirect.mode == Navigation.Mode.Explicit && Control != null && Control.navigation.Equals(redirect))
            {
                GuiInput.SetNavigation(Control, original);
            }
            redirect = default;
            original = default;
            pending = default;
        }
    }
}
