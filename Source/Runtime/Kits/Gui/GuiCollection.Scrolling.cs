using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    public abstract partial class GuiCollection : IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        // InputSystemUIInputModule reports six scroll units per notch by default.
        private const double PixelsPerScrollUnit = 100d / 6;

        private readonly ScrollMotion motion = new();
        private UniTaskCompletionSource<GuiStatus> request;
        private DragPointer dragPointer;
        private Vector2 previousPointer;
        private int targetIndex = -1;
        private GuiAlignment alignment;
        private bool shouldAlignScrollbarEnd;

        private bool IsArriving => request != null && !motion.IsAnimating;

        /// <summary>Returns Succeeded after measured alignment or Canceled on interruption.</summary>
        public UniTask<GuiStatus> ScrollTo(int index, GuiAlignment alignment = GuiAlignment.Start, bool shouldAnimate = true)
        {
            CheckRange(index, 1, Count - index);
            if (alignment < GuiAlignment.Start || alignment > GuiAlignment.End)
            {
                throw new ArgumentOutOfRangeException(nameof(alignment));
            }
            if (!isActiveAndEnabled)
            {
                return UniTask.FromResult(GuiStatus.Canceled);
            }

            UniTaskCompletionSource<GuiStatus> previous = request;
            UniTaskCompletionSource<GuiStatus> next = new();
            request = next;
            targetIndex = index;
            this.alignment = alignment;
            dragPointer = default;
            motion.Animate(shouldAnimate ? .25f : 0);
            previous?.TrySetResult(GuiStatus.Canceled);
            if (!shouldAnimate)
            {
                UpdateView();
            }
            return next.Task;
        }

        private double Clamp(double position) => Math.Max(0, Math.Min(Limit, position));

        private double TargetPosition() => targetIndex < 0 ? 0 :
            Clamp(Layout.Start(targetIndex) - (ViewLength - Layout.Length(targetIndex)) * (int)alignment * .5);

        private void Complete(GuiStatus status)
        {
            UniTaskCompletionSource<GuiStatus> pending = request;
            request = null;
            targetIndex = -1;
            pending?.TrySetResult(status);
        }

        private void StopScrolling()
        {
            dragPointer = default;
            motion.Stop();
            Complete(GuiStatus.Canceled);
        }

        private float Pointer(Vector2 point, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(View, point, camera, out Vector2 local);
            return isHorizontal ? -local.x : local.y;
        }

        void IInitializePotentialDragHandler.OnInitializePotentialDrag(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left && !motion.IsDragging && !motion.IsAnimating)
            {
                motion.Stop();
            }
        }

        void IBeginDragHandler.OnBeginDrag(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left && Count > 0 && (!motion.IsDragging || dragPointer.HasReleased))
            {
                dragPointer = new DragPointer(data);
                previousPointer = data.pressPosition;
                motion.Begin(Time.unscaledTimeAsDouble - Time.unscaledDeltaTime);
                Complete(GuiStatus.Canceled);
            }
        }

        void IDragHandler.OnDrag(PointerEventData data)
        {
            if (motion.IsDragging && dragPointer.Matches(data))
            {
                // Convert both samples in the same coordinate system even if the viewport moved.
                float delta = Pointer(data.position, data.pressEventCamera) - Pointer(previousPointer, data.pressEventCamera);
                previousPointer = data.position;
                motion.Drag(delta, Time.unscaledTimeAsDouble, Time.unscaledDeltaTime);
                UpdateView();
            }
        }

        void IEndDragHandler.OnEndDrag(PointerEventData data)
        {
            if (motion.IsDragging && dragPointer.Matches(data))
            {
                // uGUI processes release before drag when both arrive in the same frame.
                if (data.position != previousPointer)
                {
                    ((IDragHandler)this).OnDrag(data);
                }
                dragPointer = default;
                motion.Release(Time.unscaledTimeAsDouble);
            }
        }

        void IScrollHandler.OnScroll(PointerEventData data)
        {
            if (Count > 0)
            {
                StopScrolling();
                float delta = isHorizontal && data.scrollDelta.x != 0 ? data.scrollDelta.x : -data.scrollDelta.y;
                motion.Position += delta * PixelsPerScrollUnit;
                UpdateView();
            }
        }

        private double ScrollbarFraction(double value) =>
            scrollbar.direction == Scrollbar.Direction.BottomToTop || scrollbar.direction == Scrollbar.Direction.RightToLeft
                ? 1 - value : value;

        private void OnScrollbarChanged(float value)
        {
            if (Count > 0)
            {
                StopScrolling();
                double fraction = ScrollbarFraction(value);
                motion.Position = fraction * Limit;
                shouldAlignScrollbarEnd = fraction == 1;
                UpdateView();
            }
        }

        private void UpdateScrollbar()
        {
            if (scrollbar != null)
            {
                scrollbar.size = Limit == 0 ? 1 : (float)(ViewLength / Layout.Extent);
                scrollbar.SetValueWithoutNotify((float)ScrollbarFraction(Limit == 0 ? 0 : motion.Position / Limit));
            }
        }
    }
}
