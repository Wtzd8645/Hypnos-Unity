using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    // A sibling canvas keeps the hit area full-screen even when the interface slides or scales.
    internal static class GuiBlocker
    {
        internal static Canvas Create(Transform root)
        {
            GameObject zone = new GameObject("Zone_Blocker", typeof(RectTransform), typeof(Canvas),
                typeof(GraphicRaycaster), typeof(CanvasRenderer), typeof(GuiNonDrawingGraphic));
            RectTransform rect = (RectTransform)zone.transform;
            rect.SetParent(root, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            Canvas canvas = zone.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.enabled = false;
            return canvas;
        }
    }
}
