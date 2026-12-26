using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    internal sealed partial class GuiInput
    {
        // Both dropdown implementations create a list above a transparent blocker.
        // uGUI 1.0 has no IsExpanded. Only generated canvases may override sorting inside a view.
        private const int DropdownOrder = 30000;

        internal static int MaxInterfaceOrder => DropdownOrder - 2;

        private static void HideDropdown(Selectable control)
        {
            if (control is Dropdown dropdown)
            {
                dropdown.Hide();
            }
            else if (control is TMP_Dropdown tmp)
            {
                tmp.Hide();
            }
        }

        private readonly List<Canvas> canvases = new();
        private Selectable expanded;

        private Selectable RefreshDropdownInput()
        {
            if (!root)
            {
                return null;
            }
            root.GetComponentsInChildren(canvases);
            for (int i = canvases.Count - 1; i >= 0; --i)
            {
                Canvas canvas = canvases[i];
                if (canvas.overrideSorting && canvas.sortingOrder == DropdownOrder)
                {
                    Selectable dropdown = FindDropdown(canvas);
                    GuiEntry owner = OwnerOf(dropdown);
                    CanvasGroup group = canvas.GetComponent<CanvasGroup>();
                    if (owner == null || !group || !group.blocksRaycasts)
                    {
                        continue;
                    }
                    // Hide removes the blocker first. The list can still cover a button during its fade.
                    if (FindBlocker(dropdown, owner))
                    {
                        return dropdown;
                    }
                    group.blocksRaycasts = false;
                    group.interactable = false;
                }
            }
            return null;
        }

        private Selectable FindDropdown(Canvas list)
        {
            Selectable parent = list.GetComponentInParent<Selectable>();
            if (parent is Dropdown || parent is TMP_Dropdown)
            {
                return parent;
            }
            // A template may be a sibling of its dropdown. The list is cloned beside it.
            GuiInterface view = list.GetComponentInParent<GuiInterface>();
            if (view)
            {
                view.GetComponentsInChildren(controls);
                foreach (Selectable control in controls)
                {
                    RectTransform template = control is Dropdown dropdown ? dropdown.template :
                        control is TMP_Dropdown tmp ? tmp.template : null;
                    if (template && template.parent == list.transform.parent)
                    {
                        return control;
                    }
                }
            }
            return null;
        }

        private Canvas FindBlocker(Selectable dropdown, GuiEntry owner)
        {
            Transform parent = dropdown is TMP_Dropdown ? root.transform : owner.view.transform;
            for (int i = parent.childCount - 1; i >= 0; --i)
            {
                Transform child = parent.GetChild(i);
                if (child.TryGetComponent(out Canvas blocker) && blocker.isActiveAndEnabled &&
                    blocker.overrideSorting && blocker.sortingOrder == DropdownOrder - 1)
                {
                    return blocker;
                }
            }
            return null;
        }

        internal void CollapseDropdowns(GuiEntry entry)
        {
            if (!entry.view)
            {
                return;
            }
            entry.view.GetComponentsInChildren(canvases);
            foreach (Canvas canvas in canvases)
            {
                if (!canvas.overrideSorting || canvas.sortingOrder != DropdownOrder)
                {
                    continue;
                }
                Selectable dropdown = FindDropdown(canvas);
                // Hide() selects the dropdown and leaves the list visible during its fade.
                // OnDisable releases it immediately, but Unity defers destruction until frame end.
                if (dropdown && dropdown.enabled)
                {
                    dropdown.enabled = false;
                    dropdown.enabled = true;
                }
                canvas.gameObject.SetActive(false);
                Canvas blocker = FindBlocker(dropdown, entry);
                if (blocker)
                {
                    blocker.gameObject.SetActive(false);
                }
            }
        }
    }
}
