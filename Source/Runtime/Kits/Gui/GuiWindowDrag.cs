using UnityEngine;
using UnityEngine.EventSystems;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Attach to a raycastable handle in a window. Keeps at least 32 canvas units per axis reachable.</summary>
    [RequireComponent(typeof(RectTransform))]
    [DisallowMultipleComponent]
    public sealed class GuiWindowDrag : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        private GuiInterface window;
        private Vector2 previous;

        private void OnEnable() => window = GetComponentInParent<GuiInterface>();

        private void LateUpdate()
        {
            if (window && window.entry?.kind.RaisesOnPress == true && window.entry.IsShown &&
                window.entry.motion == GuiMotion.None)
            {
                Move(Vector2.zero);
            }
        }

        void IBeginDragHandler.OnBeginDrag(PointerEventData data) => previous = data.pressPosition;

        void IDragHandler.OnDrag(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left && window &&
                window.entry?.kind.RaisesOnPress == true && window.entry.isOperable)
            {
                RectTransform root = (RectTransform)window.transform.parent;
                Move(GuiPlacement.Local(root, data.position) - GuiPlacement.Local(root, previous));
                previous = data.position;
            }
        }

        private void Move(Vector2 delta)
        {
            RectTransform rect = (RectTransform)window.transform;
            RectTransform root = (RectTransform)rect.parent;
            Rect safe = GuiPlacement.SafeArea(root);
            Rect handle = GuiPlacement.Bounds(root, (RectTransform)transform);
            Vector2 overlap = Vector2.Min(Vector2.one * 32, Vector2.Min(safe.size, handle.size));
            Vector2 shift = Vector2.Max(safe.min + overlap - handle.max,
                Vector2.Min(safe.max - overlap - handle.min, delta));
            if (shift != Vector2.zero)
            {
                rect.anchoredPosition += shift;
            }
        }
    }
}
