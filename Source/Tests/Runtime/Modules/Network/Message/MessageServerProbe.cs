using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Blanketmen.Hypnos.Network;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    internal sealed class MessageServerProbe : IDisposable
    {
        internal const int TimeoutMilliseconds = 5000;

        internal readonly NetworkManager manager = new NetworkManager();
        internal readonly TcpMessageServer<TestMessage, byte> server;
        internal readonly TestMessageCodec messages;

        internal readonly List<ConnectionHandle> connections = new List<ConnectionHandle>();
        internal readonly List<(ConnectionHandle handle, byte kind, string text)> received =
            new List<(ConnectionHandle, byte, string)>();
        internal readonly List<(ConnectionHandle handle, DisconnectInfo info)> disconnected =
            new List<(ConnectionHandle, DisconnectInfo)>();

        internal MessageServerProbe(IFrameCodec<byte> frames = null, TestMessageCodec messages = null, TcpOptions options = null)
        {
            this.messages = messages ?? new TestMessageCodec();
            server = new TcpMessageServer<TestMessage, byte>(frames ?? new VariableFrameCodec(), this.messages,
                options ?? new TcpOptions { MaxFrameSize = 7 });
            server.Connected += handle => connections.Add(handle);
            server.Received += (handle, message) => received.Add((handle, message.kind, message.text));
            server.Disconnected += (handle, info) => disconnected.Add((handle, info));
        }

        internal ConnectionHandle Connect(TcpClient peer)
        {
            if (connections.Count == 0)
            {
                Assert.IsTrue(manager.Add(server));
                Assert.IsTrue(manager.Initialize());
                Assert.IsTrue(server.Listen(IPAddress.Loopback, 0));
            }
            int index = connections.Count;
            Open(peer);
            PumpUntil(() => connections.Count > index);
            return connections[index];
        }

        internal void Open(TcpClient peer)
        {
            peer.ReceiveTimeout = TimeoutMilliseconds;
            peer.SendTimeout = TimeoutMilliseconds;
            peer.Connect(IPAddress.Loopback, server.LocalEndPoint.Port);
        }

        internal void PumpUntil(Func<bool> condition)
        {
            Assert.IsTrue(SpinWait.SpinUntil(() =>
            {
                manager.Update();
                return condition();
            }, TimeoutMilliseconds), "Expected TCP event did not arrive.");
        }

        public void Dispose() => manager.Dispose();
    }
}
