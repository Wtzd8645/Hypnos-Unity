using System;
using System.Net.Sockets;

namespace Blanketmen.Hypnos.Network
{
    public enum DisconnectReason
    {
        LocalClosed,
        RemoteClosed,
        ProtocolError,
        CodecError,
        TransportError
    }

    public enum DisconnectResult
    {
        Completed,
        SendTimeout,
        RemoteCloseTimeout,
        Aborted,
        Failed
    }

    public enum ProtocolError
    {
        None,
        TooLarge,
        InvalidFrame,
        DecodeFailed
    }

    /// <summary>First cause, final outcome and any additional diagnostics for one connection.</summary>
    public sealed class DisconnectInfo
    {
        public DisconnectReason Reason { get; internal set; }
        public DisconnectResult Result { get; internal set; }
        public ProtocolError ProtocolError { get; internal set; }
        public bool HasIncompleteTail { get; internal set; }
        public bool HasDecodeFailed { get; internal set; }
        public SocketError? SocketError { get; internal set; }
        public Exception Exception { get; internal set; }

        internal DisconnectInfo() { }
    }
}
