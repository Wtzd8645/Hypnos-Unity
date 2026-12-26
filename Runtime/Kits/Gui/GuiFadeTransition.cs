using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Fades a CanvasGroup between transparent and its original alpha.</summary>
    public sealed class GuiFadeTransition : GuiTweenTransition<CanvasGroup, float>
    {
        private protected override float Read(CanvasGroup target) => target.alpha;

        private protected override float GetHidden(float shown) => 0f;

        private protected override void Apply(CanvasGroup target, float start, float end, float progress)
        {
            target.alpha = Mathf.Lerp(start, end, progress);
        }
    }
}
