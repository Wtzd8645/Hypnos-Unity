using System;

namespace Blanketmen.Hypnos.Network
{
    /// <summary>
    /// Runs on the caller thread. The codec owns any objects it creates until successful
    /// decoding and must clean them up if decoding fails or throws.
    /// </summary>
    public interface IMessageCodec<TMessage, TFrameMetadata> where TFrameMetadata : unmanaged
    {
        /// <summary>
        /// Encode to the start of destination and report the payload byte count and frame metadata.
        /// The caller retains ownership of the outgoing message.
        /// </summary>
        MessageEncodeResult Encode(TMessage message, Span<byte> destination, out int written, out TFrameMetadata metadata);

        /// <summary>Decode one message during Update. Return false for unrecognized or invalid content.</summary>
        bool TryDecode(ReadOnlySpan<byte> payload, TFrameMetadata metadata, out TMessage message);

        /// <summary>Called once per successful decode after delivery, even when the receiver throws.</summary>
        void Release(TMessage message);
    }
}
