global using Socket = Blanketmen.Hypnos.Tests.Network.LimitedWriteSocket;

using System;
using System.Net.Sockets;

namespace Blanketmen.Hypnos.Tests.Network
{
    internal sealed class LimitedWriteSocket : System.Net.Sockets.Socket
    {
        internal static volatile int AllowedBytes;
        internal static volatile int BytesSentBeforeBlock;
        private int sent;

        internal LimitedWriteSocket(AddressFamily family, SocketType type, ProtocolType protocol)
            : base(family, type, protocol) { }

        internal new int Send(byte[] bytes, int offset, int count, SocketFlags flags)
        {
            int available = AllowedBytes - sent;
            if (available == 0)
            {
                BytesSentBeforeBlock = sent;
                throw new SocketException((int)SocketError.WouldBlock);
            }

            int written = base.Send(bytes, offset, Math.Min(count, available), flags);
            sent += written;
            return written;
        }
    }
}
