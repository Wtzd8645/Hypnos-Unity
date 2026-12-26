using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    // One input pass spans the EventSystem update, including callbacks that can dispose the GUI.
    internal sealed partial class GuiInput : IDisposable
    {
        private static bool IsUsable(Selectable control, GuiEntry entry) =>
            entry != null && entry.view && control && control.isActiveAndEnabled && control.IsInteractable() &&
            control.transform.IsChildOf(entry.view.transform);

        private static bool IsEditing(Selectable control) => control &&
            (control is TMP_InputField tmp && tmp.isFocused || control is InputField input && input.isFocused);

        internal static void SetNavigation(Selectable control, Navigation navigation)
        {
            // The navigation setter reapplies the current visual state. Preserve runtime
            // overrides separately on each write so an actual click can still change them.
            Graphic graphic = control.targetGraphic;
            if (graphic && control.transition == Selectable.Transition.ColorTint)
            {
                Color tint = graphic.canvasRenderer.GetColor();
                control.navigation = navigation;
                graphic.CrossFadeColor(tint, 0, true, true);
            }
            else if (graphic is Image image && control.transition == Selectable.Transition.SpriteSwap)
            {
                Sprite sprite = image.overrideSprite;
                control.navigation = navigation;
                if (image.overrideSprite != sprite)
                {
                    image.overrideSprite = sprite;
                }
            }
            else
            {
                control.navigation = navigation;
            }
        }

        internal event Action BackRequested;

        private readonly GuiManager manager;
        private readonly GuiRoot root;
        private readonly IReadOnlyList<GuiEntry> interfaces;
        private readonly GuiEventSystem events;
        private readonly InputSystemUIInputModule module;
        private readonly InputAction back;
        private bool shouldGoBack;
        private readonly List<Selectable> controls = new();
        private readonly List<(Selectable control, Navigation navigation)> savedNavigation = new();
        private Selectable[] selectables = Array.Empty<Selectable>();

        private readonly Dictionary<GuiEntry, long> focusOrder = new();
        private long sequence;
        private readonly Dictionary<GuiEntry, Selectable> selections = new();
        private GuiEntry focus;
        private Selectable beforeNavigation;
        private Selectable editing;
        private bool isNavigationEnabled;
        private bool isMoving;

        // Shared by every enclosing viewport until the next input pass.
        internal GameObject NavigationTarget { get; private set; }

        internal bool IsNavigationEnabled { get; set; }
        internal bool IsBackEnabled { get; set; }
        internal GuiInterface FocusedInterface => focus?.view;
        internal bool IsEnteringText { get; private set; }

        internal GameObject TooltipSelection => isNavigationEnabled && events ? events.currentSelectedGameObject : null;

        private Selectable Selected => events.currentSelectedGameObject
            ? events.currentSelectedGameObject.GetComponent<Selectable>() : null;

        internal GuiInput(GuiManager manager, GuiConfig config, GuiEventSystem eventSystem, GuiRoot root,
            IReadOnlyList<GuiEntry> interfaces)
        {
            this.manager = manager;
            this.root = root;
            this.interfaces = interfaces;
            events = eventSystem;
            pointer = new PointerEventData(events);
            module = events.GetComponent<InputSystemUIInputModule>();
            IsBackEnabled = config.IsBackEnabled;
            back = CreateBackAction(config);
            press.AddBinding("<Mouse>/*Button");
            press.AddBinding("<Touchscreen>/touch*/press");
            press.performed += OnPressPerformed;
            press.Enable();
            isNavigationEnabled = IsNavigationEnabled = config.IsNavigationEnabled;
            events.sendNavigationEvents = isNavigationEnabled;
            events.Input = this;
        }

        public void Dispose()
        {
            back.Disable();
            back.Dispose();
            press.Disable();
            press.Dispose();
            if (events)
            {
                events.Input = null;
                Select(null);
            }
            focus = null;
        }

        internal Selectable GetSelection(GuiEntry entry) =>
            selections.TryGetValue(entry, out Selectable control) ? control : null;

        internal void ForgetSelection(GuiEntry entry) => selections.Remove(entry);

        internal void OnDestroyed(GuiEntry entry)
        {
            CollapseDropdowns(entry);
            focusOrder.Remove(entry);
            ForgetSelection(entry);
        }

        internal void OnBlocked(GuiEntry entry)
        {
            if (entry.IsShown)
            {
                CollapseDropdowns(entry);
            }
            foreach (GuiTooltipTrigger trigger in entry.view.GetComponentsInChildren<GuiTooltipTrigger>())
            {
                trigger.OnOwnerBlocked();
            }
        }

        internal void ResetFocusOrder(GuiEntry entry) => focusOrder.Remove(entry);

        internal void FocusOnPress(GuiEntry entry)
        {
            focusOrder[entry] = ++sequence;
            if (focus != entry)
            {
                // Let uGUI select the pressed control. Restoring an old text field here
                // would let it reclaim selection in LateUpdate after the press.
                focus = entry;
                Select(null);
            }
        }

        private GuiEntry OwnerOf(Selectable control)
        {
            if (control)
            {
                GuiInterface view = control.GetComponentInParent<GuiInterface>();
                if (view && view.entry?.manager == manager && view.entry.isOperable)
                {
                    return view.entry;
                }
            }
            return null;
        }

        private void Select(Selectable control)
        {
            if (events.alreadySelecting)
            {
                return;
            }
            Selectable previous = Selected;
            if (!manager.IsDisposed && previous != control && (previous is TMP_InputField || previous is InputField) &&
                OwnerOf(previous) == null)
            {
                // A field selected earlier this frame can reselect itself in LateUpdate, even
                // after deselection. Finish revoking its focus before the next keyboard event.
                PlayerLoopHelper.AddContinuation(PlayerLoopTiming.LastPreLateUpdate, CheckDeferredActivation);
            }
            events.SetSelectedGameObject(control ? control.gameObject : null);
        }

        private void CheckDeferredActivation()
        {
            if (manager.IsDisposed || !events)
            {
                return;
            }
            Selectable selected = Selected;
            if (IsEditing(selected) && OwnerOf(selected) == null)
            {
                events.SetSelectedGameObject(null);
                RestoreSelection();
            }
        }

        internal void RefreshFocus(bool shouldRestore = false)
        {
            GuiEntry next = null;
            long latest = 0;
            for (int i = 0; i < interfaces.Count; ++i)
            {
                GuiEntry item = interfaces[i];
                if (!item.isOperable || !item.kind.TakesFocus)
                {
                    continue;
                }
                // Blocking preserves focus order. A new reveal joins it once it becomes operable.
                if (!focusOrder.TryGetValue(item, out long order))
                {
                    order = ++sequence;
                    focusOrder.Add(item, order);
                }
                if (order > latest)
                {
                    latest = order;
                    next = item;
                }
            }
            Selectable selected = Selected;
            GuiEntry owner = IsEditing(selected) ? OwnerOf(selected) : null;
            if (owner != null && owner.kind.FocusesWhileEditing)
            {
                focus = owner;
                return;
            }
            if (next != focus)
            {
                focus = next;
                shouldRestore = true;
            }
            if (shouldRestore)
            {
                RestoreSelection();
            }
        }

        private void RestoreSelection()
        {
            if (focus == null || !isNavigationEnabled)
            {
                Select(null);
                return;
            }
            Selectable target = GetSelection(focus);
            if (!IsUsable(target, focus))
            {
                target = focus.view.InitialSelection;
            }
            if (!IsUsable(target, focus))
            {
                target = null;
                focus.view.GetComponentsInChildren(controls);
                foreach (Selectable control in controls)
                {
                    if (IsUsable(control, focus))
                    {
                        target = control;
                        break;
                    }
                }
                controls.Clear();
            }
            selections[focus] = target;
            Select(target);
        }

        internal void BeforeInput()
        {
            NavigationTarget = null;
            editing = Selected;
            if (!IsEditing(editing) || OwnerOf(editing) == null)
            {
                editing = null;
            }
            shouldGoBack = IsBackEnabled && back.WasPressedThisFrame();
            InputAction move = IsNavigationEnabled && module && module.move ? module.move.action : null;
            isMoving = move != null && move.ReadValue<Vector2>().sqrMagnitude > 0;
            expanded = shouldGoBack || pressedPointers.Count > 0 || isMoving ? RefreshDropdownInput() : null;

            bool shouldRestore = !isNavigationEnabled && IsNavigationEnabled;
            isNavigationEnabled = IsNavigationEnabled;
            // HandleBack owns this dismissal. A second Hide schedules a second delayed list destruction.
            events.sendNavigationEvents = isNavigationEnabled && (!shouldGoBack || !expanded || editing);
            shouldPreserveSelection = false;
            HandlePresses();
            RefreshFocus(shouldRestore);
            Selectable selected = Selected;
            if (events.currentSelectedGameObject && !IsUsable(selected, focus))
            {
                if (selected && focus != null && !selected.transform.IsChildOf(focus.view.transform))
                {
                    RestoreSelection();
                }
                else
                {
                    Select(null);
                }
            }

            beforeNavigation = Selected;
            if (!isNavigationEnabled || !module)
            {
                return;
            }
            InputAction submit = module.submit ? module.submit.action : null;
            if (!isMoving && (submit == null || !(submit.WasPressedThisFrame() || submit.WasPerformedThisFrame())))
            {
                return;
            }
            if (editing && focus != null && focus.kind.FocusesWhileEditing)
            {
                events.sendNavigationEvents = false;
                return;
            }
            if (!beforeNavigation)
            {
                RestoreSelection();
                NavigationTarget = events.currentSelectedGameObject;
                events.sendNavigationEvents = false;
                return;
            }
            RestrictNavigation();
        }

        internal void DisableNavigation(GuiEntry item)
        {
            item.view.GetComponentsInChildren(true, controls);
            foreach (Selectable control in controls)
            {
                if (control.navigation.mode != Navigation.Mode.None)
                {
                    control.navigation = new Navigation { mode = Navigation.Mode.None };
                }
            }
            controls.Clear();
        }

        private void RestrictNavigation()
        {
            int count = Selectable.allSelectableCount;
            if (selectables.Length < count)
            {
                selectables = new Selectable[count];
            }
            count = Selectable.AllSelectablesNoAlloc(selectables);
            for (int i = 0; i < count; ++i)
            {
                Selectable control = selectables[i];
                Navigation navigation = control.navigation;
                if (!control.transform.IsChildOf(focus.view.transform))
                {
                    navigation.mode = Navigation.Mode.None;
                }
                else if (control == beforeNavigation && navigation.mode == Navigation.Mode.Explicit)
                {
                    // Avoid even a transient OnSelect on an explicit target outside the interface.
                    navigation.selectOnLeft = LimitTarget(navigation.selectOnLeft);
                    navigation.selectOnRight = LimitTarget(navigation.selectOnRight);
                    navigation.selectOnUp = LimitTarget(navigation.selectOnUp);
                    navigation.selectOnDown = LimitTarget(navigation.selectOnDown);
                }
                if (!navigation.Equals(control.navigation))
                {
                    savedNavigation.Add((control, control.navigation));
                    SetNavigation(control, navigation);
                }
            }
            Array.Clear(selectables, 0, count);
        }

        private Selectable LimitTarget(Selectable control) => IsUsable(control, focus) ? control : null;

        internal void RestoreNavigation()
        {
            foreach ((Selectable control, Navigation navigation) in savedNavigation)
            {
                if (control)
                {
                    SetNavigation(control, navigation);
                }
            }
            savedNavigation.Clear();
            blockedPresses.Clear();
            if (shouldRestoreDeselect && module)
            {
                module.deselectOnBackgroundClick = true;
                shouldRestoreDeselect = false;
            }
            manager.FinishPopupClose();
            if (!manager.IsDisposed && events)
            {
                events.sendNavigationEvents = isNavigationEnabled;
            }
        }

        internal void AfterInput()
        {
            if (manager.IsDisposed)
            {
                return;
            }
            RefreshFocus();
            Selectable selected = Selected;
            // The UI module clears selection even for a Selectable with navigation disabled.
            if (shouldPreserveSelection && !selected && IsUsable(beforeNavigation, focus))
            {
                Select(beforeNavigation);
                selected = Selected;
            }
            // Pointer selection can precede field activation in LateUpdate.
            bool isPendingField = (selected is TMP_InputField || selected is InputField) &&
                OwnerOf(selected)?.kind.FocusesWhileEditing == true && selected != beforeNavigation;
            if (IsUsable(selected, focus))
            {
                if (isMoving && selected != beforeNavigation && IsUsable(beforeNavigation, focus))
                {
                    NavigationTarget = selected.gameObject;
                }
                selections[focus] = selected;
            }
            else if (!isPendingField && events.currentSelectedGameObject)
            {
                Select(IsUsable(beforeNavigation, focus) ? beforeNavigation : null);
            }
            if (shouldGoBack)
            {
                HandleBack();
                if (manager.IsDisposed)
                {
                    return;
                }
                RefreshFocus();
            }
            IsEnteringText = IsEditing(Selected) && OwnerOf(Selected) != null;
            UpdatePointers();
        }

        private InputAction CreateBackAction(GuiConfig config)
        {
            InputAction source = config.BackAction ? config.BackAction.action :
                module && module.cancel ? module.cancel.action : null;
            // A private copy keeps navigation, UI module activation and shared game actions independent.
            InputAction action = source?.Clone();
            if (action == null)
            {
                action = new InputAction("Back", InputActionType.Button, "<Keyboard>/escape");
                action.AddBinding("<Gamepad>/buttonEast");
            }
            action.Enable();
            return action;
        }

        private void HandleBack()
        {
            // A destroyed control still consumed this press if present before module processing.
            if (!ReferenceEquals(editing, null))
            {
                if (IsEditing(editing) && Selected == editing)
                {
                    Select(null);
                }
                return;
            }
            if (!ReferenceEquals(expanded, null))
            {
                if (expanded && OwnerOf(expanded) != null)
                {
                    HideDropdown(expanded);
                }
                return;
            }
            GuiEntry target = null;
            for (int i = interfaces.Count - 1; i >= 0; --i)
            {
                GuiEntry item = interfaces[i];
                if (item.IsShown && (item.canCloseOnBack || item.IsBlocking))
                {
                    target = item;
                    break;
                }
            }
            if (target == null)
            {
                BackRequested?.Invoke();
                return;
            }
            if (!target.isOperable || target.kind.UsesStack && manager.HasPendingScreenRequest)
            {
                return;
            }
            if (target.canCloseOnBack || target.kind.UsesStack && manager.HasPreviousScreen(target))
            {
                manager.CloseAsync(target).Forget();
                return;
            }
            if (target.kind.UsesStack)
            {
                BackRequested?.Invoke();
            }
        }
    }
}
