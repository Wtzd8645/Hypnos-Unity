using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>
    /// Fits an unscaled, axis-aligned container to the safe part of its parent on a screen space Canvas.
    /// Anchor content inside this container. Its anchors and offsets are driven by this component.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    [DisallowMultipleComponent]
    public sealed class GuiSafeArea : MonoBehaviour
    {
        private void OnEnable() => Fit();

        private void LateUpdate() => Fit();

        internal void Fit()
        {
            GuiInterface view = GetComponentInParent<GuiInterface>();
            GuiEntry entry = view ? view.entry : null;
            if (!isActiveAndEnabled || entry != null && entry.motion != GuiMotion.None)
            {
                return;
            }

            RectTransform container = (RectTransform)transform;
            if (!(container.parent is RectTransform parent))
            {
                return;
            }

            Canvas canvas = GetComponentInParent<Canvas>();
            Canvas root = canvas != null ? canvas.rootCanvas : null;
            Camera camera = root != null && root.renderMode == RenderMode.ScreenSpaceCamera ? root.worldCamera : null;
            Rect safeArea = Screen.safeArea;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, safeArea.min, camera, out Vector2 min) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, safeArea.max, camera, out Vector2 max))
            {
                return;
            }

            Rect bounds = parent.rect;
            Vector2 anchorMin = Rect.PointToNormalized(bounds, min);
            Vector2 anchorMax = Rect.PointToNormalized(bounds, max);
            if (container.anchorMin == anchorMin && container.anchorMax == anchorMax
                && container.anchoredPosition == Vector2.zero && container.sizeDelta == Vector2.zero)
            {
                return;
            }

            container.anchorMin = anchorMin;
            container.anchorMax = anchorMax;
            container.anchoredPosition = Vector2.zero;
            container.sizeDelta = Vector2.zero;
        }
    }
}
