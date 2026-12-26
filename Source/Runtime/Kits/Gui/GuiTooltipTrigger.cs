using System;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Attach to the control that owns the hint. Configure at runtime to supply a parameter.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class GuiTooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private TooltipBase tooltip;
        [SerializeField] private GuiSide side = GuiSide.Above;

        private Type type;
        private object parameter;
        private GuiInterface owner;
        private Selectable control;
        private GameObject selection;
        private int pointerCount;
        private int pressedFrame = -1;
        private double deadline = double.PositiveInfinity;
        private CancellationTokenSource pending;
        private GuiInterface shown;

        private void OnEnable()
        {
            owner = GetComponentInParent<GuiInterface>();
            control = GetComponent<Selectable>();
            if (type == null && tooltip)
            {
                Configure(tooltip.GetType(), default(ValueTuple));
            }
        }

        private void LateUpdate()
        {
            if (!owner || owner.entry?.isOperable != true ||
                !ReferenceEquals(control, null) && (!control || !control.isActiveAndEnabled || !control.IsInteractable()))
            {
                selection = null;
                Dismiss();
                return;
            }
            GameObject selected = owner.entry.manager.Input.TooltipSelection;
            if (selected != selection)
            {
                selection = selected;
                if (selected == gameObject)
                {
                    Schedule();
                }
                // A touch can clear selection or select the button containing the pressed icon.
                else if (pressedFrame != Time.frameCount || selected && !transform.IsChildOf(selected.transform))
                {
                    Dismiss();
                }
            }
            if (Time.unscaledTimeAsDouble >= deadline)
            {
                deadline = double.PositiveInfinity;
                pending = new CancellationTokenSource();
                ShowAsync(pending.Token).Forget();
            }
        }

        private void OnDisable()
        {
            pointerCount = 0;
            OnOwnerBlocked();
        }

        internal void OnItemUnbound()
        {
            OnOwnerBlocked();
            type = tooltip ? tooltip.GetType() : null;
            parameter = default(ValueTuple);
        }

        internal void OnOwnerBlocked()
        {
            selection = null;
            Dismiss();
        }

        public void Configure<T>() where T : TooltipBase => Configure(typeof(T), default(ValueTuple));

        public void Configure<T, TParameter>(TParameter value) where T : TooltipBase<TParameter> =>
            Configure(typeof(T), value);

        private void Configure(Type type, object parameter)
        {
            Dismiss();
            this.type = type;
            this.parameter = parameter;
        }

        void IPointerEnterHandler.OnPointerEnter(PointerEventData data)
        {
            ++pointerCount;
            // The module may send a mouse exit before delivering the new touch.
            Schedule(data is ExtendedPointerEventData { pointerType: UIPointerType.Touch });
        }

        void IPointerExitHandler.OnPointerExit(PointerEventData data)
        {
            if (pointerCount > 0)
            {
                --pointerCount;
            }
            if (pointerCount == 0)
            {
                Dismiss();
            }
        }

        internal void OnPress()
        {
            Dismiss();
            pressedFrame = Time.frameCount;
        }

        private void Schedule(bool isHold = false)
        {
            if (type != null && owner && owner.entry?.isOperable == true && (isHold || pressedFrame != Time.frameCount) &&
                pending == null && !shown && double.IsInfinity(deadline))
            {
                deadline = Time.unscaledTimeAsDouble + owner.entry.manager.TooltipDelay;
            }
        }

        private async UniTask ShowAsync(CancellationToken token)
        {
            Type requested = type;
            GuiManager manager = owner.entry.manager;
            string objectName = name;
            GuiResult<GuiInterface> result;
            try
            {
                result = await manager.OpenTooltipAsync(owner, requested, parameter,
                    new PopupPlacement((RectTransform)transform, side), token);
            }
            catch (Exception exception)
            {
                // There is no awaiting consumer for a hover or selection.
                string id = requested.GetCustomAttribute<GuiContentAttribute>()?.Id;
                Logging.Record(LogLevel.Error, manager.LogCategory, nameof(GuiTooltipTrigger), "Cannot open tooltip.",
                    ("InterfaceType", requested.ToString()), ("ContentId", id), ("Exception", exception.ToString()),
                    ("Object", objectName));
                return;
            }
            if (result.Failure != null)
            {
                GuiFailure failure = result.Failure;
                Logging.Record(LogLevel.Error, manager.LogCategory, nameof(GuiTooltipTrigger), "Cannot open tooltip.",
                    ("InterfaceType", failure.InterfaceType.ToString()), ("ContentId", failure.ContentId),
                    ("Reason", failure.Reason.ToString()), ("Message", failure.Message),
                    ("LoaderReason", failure.LoaderReason?.ToString()), ("Object", objectName));
            }
            if (result.Value)
            {
                // A synchronous open may finish and then block the owner before we resume.
                if (token.IsCancellationRequested)
                {
                    result.Value.CloseAsync().Forget();
                }
                else
                {
                    shown = result.Value;
                }
            }
        }

        private void Dismiss()
        {
            deadline = double.PositiveInfinity;
            CancellationTokenSource source = pending;
            pending = null;
            if (source != null)
            {
                source.Cancel();
                source.Dispose();
            }
            if (shown && !shown.entry.IsClosing)
            {
                shown.CloseAsync().Forget();
            }
            shown = null;
        }
    }
}
