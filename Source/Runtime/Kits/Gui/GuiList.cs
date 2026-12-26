using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Set the estimate and gaps before ResetCount. The bound item's rect supplies its actual length.</summary>
    public sealed class GuiList : GuiCollection
    {
        [SerializeField, Min(0.01f)] private float estimatedLength = 40;
        [SerializeField, Min(0)] private float spacing;
        [SerializeField, Min(0)] private float leadingPadding;
        [SerializeField, Min(0)] private float trailingPadding;

        public float EstimatedLength { get => estimatedLength; set => estimatedLength = value; }

        internal override IItemArrangement CreateArrangement(int count) =>
            new ListArrangement(count, estimatedLength, spacing, leadingPadding, trailingPadding);

        internal override void ChangeCount(int index, int removed, int inserted)
        {
            ListArrangement list = (ListArrangement)Layout;
            if (removed > 0)
            {
                list.Remove(index, removed);
            }
            if (inserted > 0)
            {
                list.Insert(index, inserted);
            }
        }

        internal override void SizeItem(RectTransform item)
        {
            item.SetSizeWithCurrentAnchors(IsHorizontal ? RectTransform.Axis.Vertical : RectTransform.Axis.Horizontal, Breadth);
        }
    }
}
