using System.Net.Sockets;

namespace Blanketmen.Hypnos.Network
{
    internal enum TcpEventKind
    {
        Connected,
        Payload,
        Disconnected,
        ConnectFailed,
        ListenStopped
    }

    internal sealed class TcpEvent : ICommunicatorEvent
    {
        internal readonly TcpEventKind kind;
        internal readonly TcpSession session;
        internal SocketError listenError;
        internal ConnectFailure failure;
        internal IncomingFrame frame;
        internal byte[] payload;

        internal TcpEvent(TcpEventKind kind, TcpSession session)
        {
            this.kind = kind;
            this.session = session;
        }
    }
}
