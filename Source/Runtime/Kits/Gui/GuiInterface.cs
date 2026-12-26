using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>
    /// Pass the GUI or an interface opened by it. Visibility and lifetime follow the nearest eligible owner
    /// starting at this opener. A HUD, screen or window can own any requested kind except a screen.
    /// A dialog, popup or callout can own a popup. Otherwise the search continues up to the GUI,
    /// even through closed openers. A tooltip always belongs to its control's interface.
    /// </summary>
    public interface IGuiOpener { }

    /// <summary>Place on the prefab root. Any GuiTransitions there play together. Use OnClose to unsubscribe.</summary>
    [RequireComponent(typeof(RectTransform))]
    public abstract class GuiInterface : MonoBehaviour, IGuiOpener, ICanvasRaycastFilter
    {
        internal GuiEntry entry;

        /// <summary>Preferred control when navigation starts and there is no usable previous selection.</summary>
        [field: SerializeField] public UnityEngine.UI.Selectable InitialSelection { get; set; }

        protected GuiManager Gui => entry.manager;

        /// <summary>Completes after destruction. Repeated requests share the same close.</summary>
        public UniTask CloseAsync() => Gui.CloseAsync(entry);

        /// <summary>
        /// Waits for destruction. Normal dismissal succeeds even without a response. Owner closure,
        /// shutdown, request cancellation and lifecycle faults cancel the wait. The first cause wins.
        /// Canceling this wait leaves the interface and other waiters intact.
        /// </summary>
        public UniTask<GuiResult> WaitForCloseAsync(CancellationToken cancellationToken = default)
        {
            Gui.EnsureActive();
            return entry.WaitForCloseAsync(cancellationToken);
        }

        bool ICanvasRaycastFilter.IsRaycastLocationValid(Vector2 point, Camera camera) =>
            entry != null && !entry.kind.IgnoresPointers && entry.manager.Input.CanRaycast(entry, point) &&
            (!entry.kind.IsPointerOnly || RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, point, camera));

        /// <summary>Called once with the canvas disabled, before the first parameter delivery.</summary>
        protected internal virtual void OnInitialize() { }
        /// <summary>Called on each reveal, before any entrance.</summary>
        protected internal virtual void OnShow() { }
        protected internal virtual void OnHide() { }
        protected internal virtual void OnClose() { }

        internal abstract void ApplyParameters(object parameter);

        // Validate after parameter delivery and cancellation checks, before applying display changes.
        internal virtual void ValidateContent(System.Type interfaceType) { }
    }

    /// <summary>Receives parameters before the first reveal and on each accepted reopening.</summary>
    public abstract class GuiInterface<TParameter> : GuiInterface
    {
        protected virtual void OnParameters(TParameter parameter) { }

        internal sealed override void ApplyParameters(object parameter) => OnParameters((TParameter)parameter);
    }

    public abstract class WindowBase : WindowBase<System.ValueTuple> { }

    /// <summary>A floating window. Blocking and back dismissal are set independently on each opening.</summary>
    public abstract class WindowBase<TParameter> : GuiInterface<TParameter> { }

    public abstract class PopupBase : PopupBase<System.ValueTuple> { }

    /// <summary>A popup in the group dismissed by an outside press.</summary>
    public abstract class PopupBase<TParameter> : GuiInterface<TParameter> { }

    public abstract class ToastBase : ToastBase<System.ValueTuple> { }

    /// <summary>A queued notification that ignores pointer input.</summary>
    public abstract class ToastBase<TParameter> : GuiInterface<TParameter> { }

    public abstract class TooltipBase : TooltipBase<System.ValueTuple> { }

    /// <summary>A hint owned by the interface containing its trigger.</summary>
    public abstract class TooltipBase<TParameter> : GuiInterface<TParameter> { }

    public abstract class CalloutBase : CalloutBase<System.ValueTuple> { }

    /// <summary>A view projected from a world target by the GUI camera.</summary>
    public abstract class CalloutBase<TParameter> : GuiInterface<TParameter> { }

    public abstract class HudBase : HudBase<System.ValueTuple> { }

    /// <summary>A HUD hidden by screens unless configured to remain visible.</summary>
    public abstract class HudBase<TParameter> : GuiInterface<TParameter> { }

    public abstract class ScreenBase : ScreenBase<System.ValueTuple> { }

    /// <summary>A page on the screen stack. Closing it reveals the preceding screen.</summary>
    public abstract class ScreenBase<TParameter> : GuiInterface<TParameter> { }
}
