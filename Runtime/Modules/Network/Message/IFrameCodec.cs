using System;

namespace Blanketmen.Hypnos.Network
{
    /// <summary>
    /// Defines the wire format for one message per frame. The same instance serves all connections.
    /// Reads on the network thread can overlap writing and validation on the caller thread.
    /// Keep no connection state. Metadata must be self-contained and safe to copy.
    /// </summary>
    /// <remarks>
    /// Choose a format and send order that let the peer separate consecutive frames in each
    /// direction. If a frame needs EOF to determine its end, send it last. Once that send
    /// returns <see cref="SendResult.Success"/>, send nothing more in that direction and call
    /// <c>Disconnect()</c> or <c>Disconnect(handle)</c> unless already closing or closed.
    /// A rejected send imposes no such restriction. Send validates each frame in isolation.
    /// It neither sends EOF nor tracks a final frame to prevent later sends. Further frames
    /// may merge with it. The peer stops accepting new sends when it observes EOF, so a reply
    /// cannot depend on decoding that final frame.
    /// </remarks>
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
