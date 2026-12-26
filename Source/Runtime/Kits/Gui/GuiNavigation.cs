using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace Blanketmen.Hypnos.Gui
{
    internal static class GuiNavigation
    {
        internal static bool ShouldReveal(EventSystem events, GameObject selected, GameObject previous)
        {
            if (selected == null)
            {
                return false;
            }
            bool hasNavigated = events is GuiEventSystem gui && gui.Input != null
                ? selected == gui.Input.NavigationTarget
                : selected != previous && Move(events) != Vector2.zero;
            // The module processes pointer presses after navigation, even with a stick held.
            return hasNavigated && !(events.currentInputModule is InputSystemUIInputModule module &&
                module.leftClick && module.leftClick.action?.WasPressedThisFrame() == true);
        }

        internal static Vector2 Move(EventSystem events)
        {
            return events != null && events.sendNavigationEvents &&
                events.currentInputModule is InputSystemUIInputModule module && module.move != null &&
                module.move.action != null ? module.move.action.ReadValue<Vector2>() : Vector2.zero;
        }
    }
}
