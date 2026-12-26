using System;
using System.Collections.Generic;
using System.Linq;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>One-dimensional layout in reference pixels, independent of the view and its instantiated items.</summary>
    internal sealed class ListArrangement : IVariableLengthArrangement
    {
        private readonly double estimate;
        private readonly double spacing;
        private readonly double leading;
        private readonly double trailing;
        private readonly List<double> lengths;
        private double[] sums = Array.Empty<double>();
        private int highestBit = 1;

        public int Count => lengths.Count;
        public double Extent => leading + Prefix(Count) - (Count == 0 ? 0 : spacing) + trailing;
        int IItemArrangement.ItemsPerLine => 1;

        public ListArrangement(int count, double estimate, double spacing = 0, double leading = 0, double trailing = 0)
        {
            if (!(estimate > 0 && spacing >= 0 && leading >= 0 && trailing >= 0) ||
                double.IsInfinity(estimate + spacing + leading + trailing))
            {
                throw new ArgumentOutOfRangeException(nameof(estimate), "Expected positive length and nonnegative gaps.");
            }
            this.estimate = estimate;
            this.spacing = spacing;
            this.leading = leading;
            this.trailing = trailing;
            lengths = new List<double>(Enumerable.Repeat(estimate, count));
            RebuildFrom(0);
        }

        public void Insert(int index, int count)
        {
            if (count < 0 || count > int.MaxValue - Count)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }
            if (index == Count)
            {
                for (int i = 0; i < count; ++i)
                {
                    lengths.Add(estimate);
                }
            }
            else
            {
                lengths.InsertRange(index, Enumerable.Repeat(estimate, count));
            }
            RebuildFrom(index);
        }

        public void Remove(int index, int count)
        {
            lengths.RemoveRange(index, count);
            RebuildFrom(index);
        }

        public void ResetLength(int index) => SetLength(index, estimate);

        public void SetLength(int index, double length)
        {
            if (!(length > 0) || double.IsInfinity(length))
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }

            double delta = length - lengths[index];
            lengths[index] = length;
            for (int i = index + 1; i <= Count; i += i & -i)
            {
                sums[i] += delta;
            }
        }

        public double Length(int index) => lengths[index];

        public double Start(int index)
        {
            if ((uint)index >= Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            return leading + Prefix(index);
        }

        double IItemArrangement.CrossStart(int index) => 0;

        /// <summary>First item ending strictly after the position, or Count.</summary>
        public int FirstAfter(double position) => Search(position - leading + spacing, true);

        /// <summary>Last item starting strictly before the position, or -1.</summary>
        public int LastBefore(double position) => position <= leading ? -1 : Math.Min(Count - 1, Search(position - leading, false));

        // A Fenwick node spans its own item and the preceding complete subtrees.
        // Nodes before the edit keep their sums. Appending one item visits only its subtrees.
        private void RebuildFrom(int index)
        {
            if (sums.Length <= Count)
            {
                // Match the geometric growth of the length list and retain space after removals.
                Array.Resize(ref sums, lengths.Capacity + 1);
            }
            while (highestBit > 1 && highestBit > Count)
            {
                highestBit >>= 1;
            }
            for (int i = index + 1; i <= Count; ++i)
            {
                double sum = lengths[i - 1] + spacing;
                int start = i - (i & -i);
                for (int child = i - 1; child > start; child -= child & -child)
                {
                    sum += sums[child];
                }
                sums[i] = sum;
                if (start == 0)
                {
                    highestBit = i;
                }
            }
        }

        private double Prefix(int count)
        {
            double sum = 0;
            for (int i = count; i > 0; i -= i & -i)
            {
                sum += sums[i];
            }
            return sum;
        }

        private int Search(double distance, bool isInclusive)
        {
            int index = 0;
            for (int bit = highestBit; bit > 0; bit >>= 1)
            {
                int next = index + bit;
                if (next <= Count && (sums[next] < distance || (isInclusive && sums[next] == distance)))
                {
                    distance -= sums[next];
                    index = next;
                }
            }
            return index;
        }
    }
}
