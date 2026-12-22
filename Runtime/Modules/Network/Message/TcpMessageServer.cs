using System;

namespace Blanketmen.Hypnos.Network
{
    public sealed class TcpMessageServer<TMessage, TFrameMetadata> : TcpServerBase where TFrameMetadata : unmanaged
    {
        /// <summary>The decoded message is borrowed only for this callback. Copy any data you need to keep.</summary>
        public event Action<ConnectionHandle, TMessage> Received;

        private readonly MessagePipeline<TMessage, TFrameMetadata> pipeline;

        internal override int ReceiveCapacity => MaxFrameSize;

        public TcpMessageServer(IFrameCodec<TFrameMetadata> frameCodec, IMessageCodec<TMessage, TFrameMetadata> messageCodec,
            TcpOptions options = null)
            : base(options ?? new TcpOptions())
        {
            pipeline = new MessagePipeline<TMessage, TFrameMetadata>(this, frameCodec, messageCodec, OnReceived);
        }

        /// <summary>
        /// Synchronously encode and submit one frame. The sender keeps ownership of the message.
        /// Each communicator uses one temporary encoding buffer. A nested Send to a valid target
        /// on this communicator returns Busy while that buffer is in use.
        /// </summary>
        /// <remarks>
        /// Ensure the peer can separate consecutive frames. If sending an EOF-delimited frame
        /// returns <see cref="SendResult.Success"/>, stop sending on this connection and call
        /// <c>Disconnect(handle)</c> unless already closing or closed. A rejected frame does not
        /// end the sequence. Send validates one frame at a time without sending EOF or blocking
        /// later sends. Further frames may merge with this one. The peer stops accepting new
        /// sends at EOF, so do not rely on a reply after it decodes an EOF-delimited frame.
        /// </remarks>
        public SendResult Send(ConnectionHandle handle, TMessage message) => pipeline.Send(handle, message);

        internal override IncomingFrame Inspect(ReadOnlySpan<byte> bytes, bool endOfInput)
        {
            return pipeline.Inspect(bytes, endOfInput);
        }

        internal override void DeliverPayload(TcpSession session, ReadOnlySpan<byte> payload, object metadata)
        {
            pipeline.Deliver(session, payload, metadata);
        }

        private void OnReceived(ConnectionHandle handle, TMessage message) => Received?.Invoke(handle, message);
    }
}
