using Blanketmen.Hypnos.Gui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Samples.Gui
{
    public sealed class DemoButton : GuiButton
    {
        [SerializeField] private GuiText label;
        [SerializeField] private GuiText hint;

        internal void SetLabels(string title, string action)
        {
            label.text = title;
            hint.text = action;
        }

        public override void OnSelect(BaseEventData eventData)
        {
            base.OnSelect(eventData);
            if (eventData is PointerEventData)
            {
                return;
            }
            ScrollRect scroll = GetComponentInParent<ScrollRect>();
            RectTransform viewport = (RectTransform)scroll.transform;
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, transform);
            float shift = Mathf.Max(0f, viewport.rect.yMin - bounds.min.y)
                + Mathf.Min(0f, viewport.rect.yMax - bounds.max.y);
            scroll.StopMovement();
            scroll.content.anchoredPosition += Vector2.up * shift;
        }
    }
}
