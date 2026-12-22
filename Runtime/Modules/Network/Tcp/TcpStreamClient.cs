using System;

namespace Blanketmen.Hypnos.Network
{
    /// <summary>Received bytes are valid during this call only. Segment boundaries can change.</summary>
    public delegate void ClientStreamReceiver(ReadOnlySpan<byte> bytes);

    public sealed class TcpStreamClient : TcpClientBase
    {
        public event ClientStreamReceiver Received;

        internal override int ReceiveCapacity => Options.StreamBufferSize;

        public TcpStreamClient(TcpOptions options = null)
            : base(options ?? new TcpOptions(), true) { }

        public SendResult Send(ReadOnlySpan<byte> bytes) => SendCore(default, bytes);

        internal override IncomingFrame Inspect(ReadOnlySpan<byte> bytes, bool endOfInput)
        {
            return InspectStream(bytes.Length);
        }

        internal override void DeliverPayload(object origin, ConnectionHandle handle, ReadOnlySpan<byte> payload, object metadata)
        {
            Received?.Invoke(payload);
        }
    }
}
