using System;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Editor.Gui
{
    [Category("Behavior")]
    public sealed class ArrangementTests
    {
        private static void Check(ListArrangement layout, List<double> lengths, double spacing, double padding)
        {
            double position = padding;
            Assert.AreEqual(lengths.Count, layout.Count);
            for (int i = 0; i < lengths.Count; ++i)
            {
                double end = position + lengths[i];
                if (layout.Start(i) != position || layout.Length(i) != lengths[i] ||
                    layout.FirstAfter(position) != i || layout.FirstAfter(end) != i + 1 ||
                    layout.LastBefore(position) != i - 1 || layout.LastBefore(end) != i)
                {
                    Assert.Fail($"Expected item {i} at [{position}, {end}). Actual start {layout.Start(i)}.");
                }
                position = end + spacing;
            }

            Assert.AreEqual(position + 2 * padding - (lengths.Count == 0 ? 0 : spacing), layout.Extent);
            Assert.AreEqual(lengths.Count, layout.FirstAfter(layout.Extent));
            Assert.AreEqual(-1, layout.LastBefore(0));
        }

        [TestCase(0, 0, 0)]
        [TestCase(1, 2, 5)]
        [TestCase(100000, 0, 0)]
        [TestCase(100000, 1.5, 3)]
        public void ListPositionsAndBoundsMatchSuccessiveLengths(int count, double spacing, double padding)
        {
            ListArrangement layout = new(count, 32.25, spacing, padding, padding * 2);
            List<double> lengths = new();
            for (int i = 0; i < count; ++i)
            {
                double length = spacing == 0 ? 32.25 : 1.25 + i % 73;
                lengths.Add(length);
                layout.SetLength(i, length);
            }
            Check(layout, lengths, spacing, padding);
        }

        [Test]
        public void AppendingPastTreeBoundariesIncludesPreviousMeasurementsAndExcludesRemovedLengths()
        {
            ListArrangement list = new(0, 10, 1.5, 3, 6);
            List<double> lengths = new();
            for (int i = 0; i < 130; ++i)
            {
                list.Insert(i, 1);
                lengths.Add(10);
                Check(list, lengths, 1.5, 3);
                lengths[i] = i + .25;
                list.SetLength(i, lengths[i]);
            }
            list.Remove(32, 98);
            lengths.RemoveRange(32, 98);
            list.Insert(32, 96);
            lengths.AddRange(System.Linq.Enumerable.Repeat(10d, 96));
            Check(list, lengths, 1.5, 3);
        }

        [Test]
        public void MeasuredLengthsFollowRecordsAcrossEdits()
        {
            Random random = new(327);
            ListArrangement layout = new(0, 24, 2, 4, 8);
            List<double> lengths = new();
            for (int step = 0; step < 500; ++step)
            {
                int index = random.Next(lengths.Count + 1);
                int count = random.Next(1, 6);
                switch (index == lengths.Count ? 0 : random.Next(3))
                {
                    case 0:
                        layout.Insert(index, count);
                        lengths.InsertRange(index, System.Linq.Enumerable.Repeat(24d, count));
                        break;
                    case 1:
                        count = Math.Min(count, lengths.Count - index);
                        layout.Remove(index, count);
                        lengths.RemoveRange(index, count);
                        break;
                    case 2:
                        lengths[index] = random.Next(1, 200) * .25;
                        layout.SetLength(index, lengths[index]);
                        break;
                }
                Check(layout, lengths, 2, 4);
            }
        }

        [TestCase(0, 0, 130, 3)]
        [TestCase(1, 0, 10, 1)]
        [TestCase(100000, 0, 120, 3)]
        [TestCase(100000, 5, 220, 5)]
        public void GridUsesUniformLinesIncludingPartialLastLine(int count, int fixedSize, int breadth, int expected)
        {
            GridArrangement grid = new(count, 25, 40, fixedSize, breadth);
            Assert.AreEqual(expected, grid.ItemsPerLine);
            double position = 0;
            for (int i = 0; i < count; ++i)
            {
                if (grid.Start(i) != position || grid.CrossStart(i) != i % expected * 40 ||
                    grid.FirstAfter(position) != i - i % expected ||
                    grid.LastBefore(position + 25) != Math.Min(count, i - i % expected + expected) - 1)
                {
                    Assert.Fail($"Unexpected cell {i} on line at {position}.");
                }
                if ((i + 1) % expected == 0 || i == count - 1)
                {
                    position += 25;
                }
            }
            Assert.AreEqual(position, grid.Extent);
        }
    }
}
