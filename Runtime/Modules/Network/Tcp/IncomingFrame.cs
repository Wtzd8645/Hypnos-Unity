namespace Blanketmen.Hypnos.Network
{
    internal enum FrameStatus
    {
        NeedMore,
        Complete,
        TooLarge,
        Invalid
    }

    internal readonly struct IncomingFrame
    {
        internal FrameStatus Status { get; }
        internal int Consumed { get; }
        internal int Offset { get; }
        internal int Length { get; }
        internal object Metadata { get; }

        internal IncomingFrame(FrameStatus status, int consumed = 0, int offset = 0, int length = 0, object metadata = null)
        {
            Status = status;
            Consumed = consumed;
            Offset = offset;
            Length = length;
            Metadata = metadata;
        }
    }
}
