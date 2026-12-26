using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;

namespace Blanketmen.Hypnos.Network
{
    public enum ClientState
    {
        Disconnected,
        Connecting,
        Connected,
        Disconnecting
    }

    public enum ConnectFailureReason
    {
        Canceled,
        NameResolutionFailed,
        AllCandidatesFailed,
        TimedOut,
        TransportError
    }

    public readonly struct ConnectAttempt
    {
        public IPAddress Address { get; }
        public ConnectFailureReason Reason { get; }
        public SocketError? SocketError { get; }

        internal ConnectAttempt(IPAddress address, ConnectFailureReason reason, SocketError? socketError)
        {
            Address = address;
            Reason = reason;
            SocketError = socketError;
        }
    }

    public sealed class ConnectFailure
    {
        public ConnectFailureReason Reason { get; }
        public SocketError? SocketError { get; }
        public IReadOnlyList<ConnectAttempt> Attempts { get; }

        internal ConnectFailure(ConnectFailureReason reason, SocketError? socketError, IReadOnlyList<ConnectAttempt> attempts)
        {
            Reason = reason;
            SocketError = socketError;
            Attempts = attempts;
        }
    }
}
