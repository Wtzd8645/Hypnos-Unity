using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    // Resolve presses before uGUI dispatch, then sample mouse and touch positions independently.
    internal sealed partial class GuiInput
    {
        private readonly List<int> touchesOverGui = new();
        private readonly List<GraphicRaycaster> raycasters = new();
        private readonly List<RaycastResult> hits = new();
        private readonly PointerEventData pointer;
        private readonly InputAction press = new("Press", InputActionType.PassThrough);
        private readonly List<InputControl> pressedPointers = new();
        private readonly List<Vector2> blockedPresses = new();
        private bool shouldIncludeTransitions;
        private bool shouldRestoreDeselect;
        private bool shouldPreserveSelection;

        internal bool IsMouseOverGui { get; private set; }

        internal bool IsTouchOverGui(int touchId) => touchesOverGui.Contains(touchId);

        // Probes see shown graphics. The module must not reach a control behind a transitioning hit.
        internal bool CanRaycast(GuiEntry entry, Vector2 point) => shouldIncludeTransitions
            ? entry.IsShown : entry.isOperable && !blockedPresses.Contains(point);

        // Polling button state misses a press and release within one input update on older Input Systems.
        private void OnPressPerformed(InputAction.CallbackContext context)
        {
            if (!events || !events.isActiveAndEnabled || !events.isFocused)
            {
                return;
            }
            InputControl source = context.control.parent;
            bool hasStarted = source is TouchControl touch
                ? touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Began
                : context.ReadValueAsButton();
            if (hasStarted && !pressedPointers.Contains(source))
            {
                pressedPointers.Add(source);
            }
        }

        private void HandlePresses()
        {
            foreach (InputControl source in pressedPointers)
            {
                if (source is Mouse mouse && mouse.enabled)
                {
                    HandlePress(mouse.position.ReadValue());
                }
                else if (source is TouchControl touch && touch.device.enabled)
                {
                    HandlePress(touch.position.ReadValue());
                }
            }
            pressedPointers.Clear();
        }

        private void HandlePress(Vector2 position)
        {
            pointer.position = position;
            shouldIncludeTransitions = true;
            try
            {
                events.RaycastAll(pointer, hits);
            }
            finally
            {
                shouldIncludeTransitions = false;
            }
            GameObject target = hits.Count == 0 ? null : hits[0].gameObject;
            bool isDropdown = target && hits[0].sortingOrder >= DropdownOrder - 1 && target.transform.IsChildOf(root.transform);
            hits.Clear();
            if (isDropdown)
            {
                return;
            }
            // uGUI may size its blocker to the popup instead of the full root canvas.
            if (expanded)
            {
                blockedPresses.Add(position);
                PreserveSelection();
                if (!shouldGoBack && blockedPresses.Count == 1)
                {
                    HideDropdown(expanded);
                }
                return;
            }
            GuiInterface view = target ? target.GetComponentInParent<GuiInterface>() : null;
            GuiEntry hit = view && view.entry?.manager == manager ? view.entry : null;
            if (hit != null && !hit.isOperable)
            {
                blockedPresses.Add(position);
                PreserveSelection();
            }
            else if (hit != null)
            {
                if (target.GetComponentInParent<GuiTooltipTrigger>() is GuiTooltipTrigger trigger && trigger.isActiveAndEnabled)
                {
                    trigger.OnPress();
                }
                if (hit.kind.IsPointerOnly)
                {
                    PreserveSelection();
                }
            }
            manager.ClosePopupsOutside(hit);
            if (hit != null && hit.isOperable && hit.kind.TakesFocus)
            {
                manager.ActivateOnPress(hit);
            }
        }

        private void PreserveSelection()
        {
            shouldPreserveSelection = true;
            if (module && module.deselectOnBackgroundClick)
            {
                shouldRestoreDeselect = true;
                module.deselectOnBackgroundClick = false;
            }
        }

        private void UpdatePointers()
        {
            shouldIncludeTransitions = true;
            try
            {
                SamplePointers();
            }
            finally
            {
                raycasters.Clear();
                shouldIncludeTransitions = false;
            }
        }

        private void SamplePointers()
        {
            touchesOverGui.Clear();
            bool isBlocked = manager.HasPointerBlocker;
            // The UI module may discard the mouse pointer when a touch begins. Sample both
            // independently, using only this GUI's graphic raycasters.
            if (!isBlocked && root && interfaces.Count > 0)
            {
                root.GetComponentsInChildren(raycasters);
            }
            Mouse mouse = Mouse.current;
            IsMouseOverGui = mouse != null && mouse.enabled && (isBlocked || HitsGui(mouse.position.ReadValue()));
            Touchscreen screen = Touchscreen.current;
            if (screen != null && screen.enabled)
            {
                foreach (TouchControl touch in screen.touches)
                {
                    if (touch.isInProgress && (isBlocked || HitsGui(touch.position.ReadValue())))
                    {
                        touchesOverGui.Add(touch.touchId.ReadValue());
                    }
                }
            }
        }

        private bool HitsGui(Vector2 position)
        {
            pointer.position = position;
            foreach (GraphicRaycaster raycaster in raycasters)
            {
                if (!raycaster.isActiveAndEnabled)
                {
                    continue;
                }
                raycaster.Raycast(pointer, hits);
                if (hits.Count > 0)
                {
                    hits.Clear();
                    return true;
                }
            }
            return false;
        }
    }
}
