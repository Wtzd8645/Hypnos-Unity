namespace Blanketmen.Hypnos.Gui
{
    internal interface IItemArrangement
    {
        int Count { get; }
        int ItemsPerLine { get; }
        double Extent { get; }

        double Start(int index);
        double Length(int index);
        double CrossStart(int index);

        // Bounds of the items intersecting an open interval. Sentinels are Count and -1.
        int FirstAfter(double position);
        int LastBefore(double position);
    }

    internal interface IVariableLengthArrangement : IItemArrangement
    {
        void ResetLength(int index);
        void SetLength(int index, double length);
    }
}
