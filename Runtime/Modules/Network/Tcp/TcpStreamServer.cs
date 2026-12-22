using System;

namespace Blanketmen.Hypnos.Network
{
    /// <summary>Received bytes are valid during this call only. Segment boundaries can change.</summary>
    public delegate void ServerStreamReceiver(ConnectionHandle handle, ReadOnlySpan<byte> bytes);

    public sealed class TcpStreamServer : TcpServerBase
    {
        public event ServerStreamReceiver Received;

        internal override int ReceiveCapacity => Options.StreamBufferSize;

        public TcpStreamServer(TcpOptions options = null)
            : base(options ?? new TcpOptions(), true) { }

        public SendResult Send(ConnectionHandle handle, ReadOnlySpan<byte> bytes) => SendCore(handle, bytes);

        internal override IncomingFrame Inspect(ReadOnlySpan<byte> bytes, bool endOfInput)
        {
            return InspectStream(bytes.Length);
        }

        internal override void DeliverPayload(object origin, ConnectionHandle handle, ReadOnlySpan<byte> payload, object metadata)
        {
            Received?.Invoke(handle, payload);
        }
    }
}
