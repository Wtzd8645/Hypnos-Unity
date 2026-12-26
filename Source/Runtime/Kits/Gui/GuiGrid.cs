using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    public sealed class GuiGrid : GuiCollection
    {
        [SerializeField] private Vector2 cellSize = new(80, 80);
        [SerializeField, Min(0)] private int itemsPerLine;

        public Vector2 CellSize { get => cellSize; set => cellSize = value; }

        /// <summary>Zero fits as many whole cells as possible across the viewport.</summary>
        public int ItemsPerLine { get => itemsPerLine; set => itemsPerLine = value; }

        internal override IItemArrangement CreateArrangement(int count) =>
            new GridArrangement(count, IsHorizontal ? cellSize.x : cellSize.y,
                IsHorizontal ? cellSize.y : cellSize.x, itemsPerLine, Breadth);

        internal override void ChangeCount(int index, int removed, int inserted)
        {
            Layout = CreateArrangement(Count - removed + inserted);
        }

        internal override void SizeItem(RectTransform item) => item.sizeDelta = cellSize;
    }
}
