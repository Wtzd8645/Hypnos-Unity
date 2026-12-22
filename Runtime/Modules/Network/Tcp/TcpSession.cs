using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;

namespace Blanketmen.Hypnos.Network
{
    internal sealed class TcpSession
    {
        internal readonly Socket socket;
        internal readonly ConnectionHandle handle;
        internal readonly Queue<byte[]> sends = new Queue<byte[]>();
        internal int sendOffset;
        internal int sendBytes;

        internal byte[] input;
        internal int start;
        internal int count;
        internal int receiveBytes;
        internal int events;
        internal bool isWaiting;
        internal bool needsInput;

        internal readonly DisconnectInfo info = new DisconnectInfo();
        internal readonly Stopwatch closing = new Stopwatch();
        internal bool isClosing;
        internal bool hasEnded;
        internal bool hasSentEnd;
        internal bool hasRemoteEnd;

        internal bool HasFinishedTransport => hasSentEnd && hasRemoteEnd;

        internal TcpSession(Socket socket, ConnectionHandle handle, int capacity)
        {
            this.socket = socket;
            this.handle = handle;
            input = new byte[capacity];
        }
    }
}
