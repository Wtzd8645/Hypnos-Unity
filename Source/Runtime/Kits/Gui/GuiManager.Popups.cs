using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    // Keep a replaced popup branch available until its replacement finishes opening.
    public sealed partial class GuiManager
    {
        private GuiEntry deferredPopupClose;
        private Vector2 popupResolution;
        private ScreenOrientation popupOrientation;

        private GuiEntry FindPopup(GuiEntry parent)
        {
            foreach (GuiEntry item in interfaces)
            {
                if (item.kind.GroupsWithOwner && item.replacement == null && item.PopupParent == parent)
                {
                    return item;
                }
            }
            return null;
        }

        private void PrepareGroup(GuiEntry entry)
        {
            popupResolution = EnvironmentManager.ScreenResolution;
            popupOrientation = Screen.orientation;
            GuiEntry parent = entry.PopupParent;
            GuiEntry previous = FindPopup(parent);
            if (previous?.IsClosing == true)
            {
                Close(previous, isImmediate: true);
                previous = FindPopup(parent);
            }
            if (previous != null)
            {
                // Keep the previous branch recoverable until the new entrance succeeds.
                previous.replacement = entry;
                entry.replaces = previous;
            }
        }

        internal void ClosePopupsOutside(GuiEntry hit)
        {
            GuiEntry popup = FindPopup(hit?.kind.GroupsWithOwner == true ? hit : null);
            if (popup != null && popup.isOperable)
            {
                if (popup.blocker)
                {
                    // Keep the blocker through this dispatch so the original press cannot pass through.
                    deferredPopupClose = popup;
                }
                CloseAsync(popup).Forget();
            }
        }

        internal void FinishPopupClose()
        {
            GuiEntry group = deferredPopupClose;
            if (group != null && group.motion == GuiMotion.None && interfaces.Contains(group))
            {
                Dispatch(() => DestroyEntry(group));
            }
            deferredPopupClose = null;
        }

        private void CheckResolution()
        {
            GuiEntry group = FindPopup(null);
            if (group != null && (popupResolution != EnvironmentManager.ScreenResolution ||
                popupOrientation != Screen.orientation))
            {
                Close(group, isImmediate: true);
            }
        }
    }
}
