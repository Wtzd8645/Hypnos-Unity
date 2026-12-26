using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Scales a RectTransform between its hidden and original local scales.</summary>
    public sealed class GuiScaleTransition : GuiTweenTransition<RectTransform, Vector3>
    {
        [SerializeField] private Vector3 hiddenScale = Vector3.zero;

        private protected override Vector3 Read(RectTransform target) => target.localScale;

        private protected override Vector3 GetHidden(Vector3 shown) => hiddenScale;

        private protected override void Apply(RectTransform target, Vector3 start, Vector3 end, float progress)
        {
            target.localScale = Vector3.Lerp(start, end, progress);
        }
    }
}
