using System;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Uniform grid in scroll-axis coordinates. Set itemsPerLine to zero to fit the available breadth.</summary>
    internal sealed class GridArrangement : IItemArrangement
    {
        private readonly double length;
        private readonly double breadth;

        public int Count { get; }
        public int ItemsPerLine { get; }
        public double Extent => Math.Ceiling((double)Count / ItemsPerLine) * length;

        public GridArrangement(int count, double length, double breadth, int itemsPerLine, double availableBreadth)
        {
            if (count < 0 || itemsPerLine < 0 || !(length > 0 && breadth > 0 && availableBreadth >= 0) ||
                double.IsInfinity(length + breadth + availableBreadth))
            {
                throw new ArgumentOutOfRangeException(nameof(count), "Expected nonnegative counts and positive cell dimensions.");
            }
            Count = count;
            this.length = length;
            this.breadth = breadth;
            ItemsPerLine = itemsPerLine > 0 ? itemsPerLine : Math.Max(1, (int)Math.Min(int.MaxValue, availableBreadth / breadth));
        }

        public double Start(int index) => index / ItemsPerLine * length;
        public double CrossStart(int index) => index % ItemsPerLine * breadth;
        public double Length(int index) => length;

        /// <summary>First item ending strictly after the position, or Count.</summary>
        public int FirstAfter(double position) => (int)Math.Min(Count, Math.Max(0, Math.Floor(position / length) * ItemsPerLine));

        /// <summary>Last item starting strictly before the position, or -1.</summary>
        public int LastBefore(double position) => (int)Math.Min(Count, Math.Max(0, Math.Ceiling(position / length) * ItemsPerLine)) - 1;
    }
}
