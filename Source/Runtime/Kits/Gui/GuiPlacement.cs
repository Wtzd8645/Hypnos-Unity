using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    // Places overlays in the local coordinates of the root canvas.
    internal static class GuiPlacement
    {
        internal static void Place(RectTransform root, RectTransform rect, PopupPlacement placement)
        {
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            Rect safe = SafeArea(root);
            Rect bounds = Bounds(root, rect);
            Vector2 topLeft;
            if (placement.controlBounds.HasValue || placement.control)
            {
                Rect anchor = placement.controlBounds ?? Bounds(root, placement.control);
                GuiSide side = placement.side;
                bool isVertical = side == GuiSide.Below || side == GuiSide.Above;
                bool isPositive = side == GuiSide.Above || side == GuiSide.Right;
                float available = isVertical
                    ? isPositive ? safe.yMax - anchor.yMax : anchor.yMin - safe.yMin
                    : isPositive ? safe.xMax - anchor.xMax : anchor.xMin - safe.xMin;
                if (available < (isVertical ? bounds.height : bounds.width))
                {
                    isPositive = !isPositive;
                }
                topLeft = isVertical
                    ? new Vector2(anchor.xMin, isPositive ? anchor.yMax + bounds.height : anchor.yMin)
                    : new Vector2(isPositive ? anchor.xMax : anchor.xMin - bounds.width, anchor.yMax);
            }
            else
            {
                topLeft = Local(root, placement.position);
            }
            float x = Mathf.Max(safe.xMin, Mathf.Min(safe.xMax - bounds.width, topLeft.x));
            float y = Mathf.Min(safe.yMax, Mathf.Max(safe.yMin + bounds.height, topLeft.y));
            rect.anchoredPosition += new Vector2(x - bounds.xMin, y - bounds.yMax);
        }

        internal static Vector2 Local(RectTransform root, Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out Vector2 point);
            return point;
        }

        internal static Rect SafeArea(RectTransform root)
        {
            Rect safe = Screen.safeArea;
            Vector2 min = Local(root, safe.min);
            return new Rect(min, Local(root, safe.max) - min);
        }

        internal static Rect Bounds(RectTransform root, RectTransform rect)
        {
            Rect bounds = rect.rect;
            Vector2 min = root.InverseTransformPoint(rect.TransformPoint(bounds.min));
            Vector2 max = root.InverseTransformPoint(rect.TransformPoint(bounds.max));
            return new Rect(min, max - min);
        }
    }
}
