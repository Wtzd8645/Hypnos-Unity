using System;

namespace Blanketmen.Hypnos.Network
{
    /// <summary>
    /// Defines the wire format for one message per frame. The same instance serves all connections.
    /// Reads on the network thread can overlap writing and validation on the caller thread.
    /// Keep no connection state. Metadata must be self-contained and safe to copy.
    /// </summary>
    public interface IFrameCodec<TFrameMetadata> where TFrameMetadata : unmanaged
    {
        /// <summary>Maximum byte count before the payload. May be zero.</summary>
        int MaxHeaderSize { get; }

        /// <summary>Maximum byte count after the payload. May be zero.</summary>
        int MaxTrailerSize { get; }

        /// <summary>
        /// Write each part at the start of its span and report the actual sizes in bytes.
        /// Return false if this payload and metadata cannot be framed.
        /// </summary>
        bool TryWrite(ReadOnlySpan<byte> payload, TFrameMetadata metadata, Span<byte> header, Span<byte> trailer,
            out int headerSize, out int trailerSize);

        /// <summary>
        /// Validate only the first frame. On success report its positive byte count, contiguous
        /// payload range relative to the start of input, and metadata. A final input can still
        /// contain multiple frames. Send also calls this with final input to validate one frame.
        /// Report known excess over maxFrameSize immediately, even for a partial frame.
        /// </summary>
        FrameReadResult Read(ReadOnlySpan<byte> input, bool endOfInput, int maxFrameSize,
            out int frameSize, out int payloadOffset, out int payloadSize, out TFrameMetadata metadata);
    }
}
