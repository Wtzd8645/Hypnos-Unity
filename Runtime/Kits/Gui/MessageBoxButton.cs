using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    internal sealed class MessageBoxButton : UiButton
    {
        private static float Overflow(RectTransform viewport, RectTransform button, bool isMovingDown)
        {
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, button);
            return isMovingDown ? viewport.rect.yMin - bounds.min.y : bounds.max.y - viewport.rect.yMax;
        }

        public override void OnMove(AxisEventData eventData)
        {
            ScrollRect scroll = GetComponentInParent<ScrollRect>();
            if (!scroll || eventData.moveDir != MoveDirection.Up && eventData.moveDir != MoveDirection.Down)
            {
                base.OnMove(eventData);
                return;
            }

            // Page through long messages before moving past the first choice.
            RectTransform viewport = (RectTransform)scroll.transform;
            bool isMovingDown = eventData.moveDir == MoveDirection.Down;
            float page = viewport.rect.height * 0.8f;
            float offset = Overflow(viewport, (RectTransform)transform, isMovingDown);
            if (offset <= 0f)
            {
                base.OnMove(eventData);
                GameObject selected = eventData.selectedObject;
                if (!selected || !selected.transform.IsChildOf(scroll.content))
                {
                    return;
                }
                offset = selected == gameObject ? page : Overflow(viewport, (RectTransform)selected.transform, isMovingDown);
            }
            if (offset > 0f)
            {
                scroll.StopMovement();
                float range = Mathf.Max(0f, scroll.content.rect.height - viewport.rect.height);
                // Leave a gap so rounding at the mask edge cannot consume the next move.
                float position = scroll.content.anchoredPosition.y + (isMovingDown ? 1f : -1f) * Mathf.Min(page, offset + 8f);
                scroll.content.anchoredPosition = new Vector2(0f, Mathf.Clamp(position, 0f, range));
            }
        }
    }
}
