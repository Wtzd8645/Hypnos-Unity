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
        public SendResult Send(ConnectionHandle handle, TMessage message) => pipeline.Send(handle, message);

        internal override IncomingFrame Inspect(ReadOnlySpan<byte> bytes, bool endOfInput)
        {
            return pipeline.Inspect(bytes, endOfInput);
        }

        internal override void DeliverPayload(object origin, ConnectionHandle handle, ReadOnlySpan<byte> payload, object metadata)
        {
            pipeline.Deliver(origin, handle, payload, metadata);
        }

        private void OnReceived(ConnectionHandle handle, TMessage message) => Received?.Invoke(handle, message);
    }
}
