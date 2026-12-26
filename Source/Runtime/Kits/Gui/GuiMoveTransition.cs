using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Moves a RectTransform by an offset relative to its current layout position.</summary>
    public sealed class GuiMoveTransition : GuiTweenTransition<RectTransform, Vector2>
    {
        [SerializeField] private Vector2 hiddenOffset = new Vector2(0f, -100f);

        // Layout and dragging remain free to move the target between samples.
        private Vector2 appliedOffset;

        public override Vector2 RootOffset => Target == transform ? appliedOffset : Vector2.zero;

        private protected override Vector2 Read(RectTransform target) => appliedOffset;

        private protected override Vector2 GetHidden(Vector2 shown) => shown + hiddenOffset;

        private protected override void Apply(RectTransform target, Vector2 start, Vector2 end, float progress)
        {
            Vector2 offset = Vector2.Lerp(start, end, progress);
            target.anchoredPosition += offset - appliedOffset;
            appliedOffset = offset;
        }
    }
}
