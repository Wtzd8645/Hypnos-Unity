using System;
using Blanketmen.Hypnos.Network;

namespace Blanketmen.Hypnos.Tests.Network
{
    // A short frame carries only a length. Its high bit adds a kind byte before the
    // payload and the complement of that byte after it.
    internal class VariableFrameCodec : IFrameCodec<byte>
    {
        internal delegate void FrameObserver(ReadOnlySpan<byte> input, bool endOfInput);

        internal event FrameObserver Reading;

        public int MaxHeaderSize { get; set; } = 2;
        public int MaxTrailerSize { get; set; } = 1;

        public virtual bool TryWrite(ReadOnlySpan<byte> payload, byte metadata, Span<byte> header, Span<byte> trailer,
            out int headerSize, out int trailerSize)
        {
            headerSize = metadata == 0 ? 1 : 2;
            trailerSize = metadata == 0 ? 0 : 1;
            if (payload.Length > 127)
            {
                return false;
            }
            header[0] = (byte)payload.Length;
            if (metadata != 0)
            {
                header[0] |= 0x80;
                header[1] = metadata;
                trailer[0] = (byte)(metadata ^ 0xFF);
            }
            return true;
        }

        public virtual FrameReadResult Read(ReadOnlySpan<byte> input, bool endOfInput, int maxFrameSize,
            out int frameSize, out int payloadOffset, out int payloadSize, out byte metadata)
        {
            Reading?.Invoke(input, endOfInput);
            frameSize = 0;
            payloadOffset = 0;
            payloadSize = 0;
            metadata = 0;
            if (input.IsEmpty)
            {
                return FrameReadResult.NeedMore;
            }

            bool hasKind = (input[0] & 0x80) != 0;
            payloadOffset = hasKind ? 2 : 1;
            payloadSize = input[0] & 0x7F;
            frameSize = payloadSize + (hasKind ? 3 : 1);
            if (hasKind && input.Length >= 2 && input[1] == 0)
            {
                return FrameReadResult.InvalidFrame;
            }
            if (input.Length < frameSize)
            {
                return FrameReadResult.NeedMore;
            }
            if (hasKind)
            {
                metadata = input[1];
                if (input[frameSize - 1] != (metadata ^ 0xFF))
                {
                    return FrameReadResult.InvalidFrame;
                }
            }
            return FrameReadResult.Complete;
        }
    }
}
