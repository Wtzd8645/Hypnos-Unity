using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Blanketmen.Hypnos.Network;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    [Category("Behavior")]
    [NonParallelizable]
    public sealed class DisconnectDeadlineTests
    {
        private const int WatchdogMilliseconds = 5000;

        [TestCase(true, DisconnectResult.RemoteCloseTimeout)]
        [TestCase(false, DisconnectResult.SendTimeout)]
        public void DrainingAndWaitingForThePeerShareTheOriginalDeadline(bool shouldFinishDrain, DisconnectResult expected)
        {
            const int TimeoutMilliseconds = 100;
            const int DeltaMilliseconds = 1;
            const int PrefixLength = 2;
            byte[] payload = { 1, 2, 3, 4 };
            byte[] received = new byte[payload.Length];
            byte[] reply = { 42 };

            ManualStopwatch.NowMilliseconds = 0;
            LimitedWriteSocket.AllowedBytes = 0;
            LimitedWriteSocket.BytesSentBeforeBlock = 0;

            using NetworkManager manager = new NetworkManager();
            TcpStreamClient client = new TcpStreamClient(new TcpOptions
            {
                DisconnectTimeout = TimeSpan.FromMilliseconds(TimeoutMilliseconds)
            });
            List<DisconnectInfo> terminals = new List<DisconnectInfo>();
            client.Disconnected += terminals.Add;
            bool hasReply = false;
            client.Received += bytes => hasReply = bytes.SequenceEqual(reply);

            using TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Assert.That(manager.Add(client) && manager.Initialize(), Is.True);
            Assert.That(client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port), Is.True);
            Assert.That(SpinWait.SpinUntil(() => client.State == ClientState.Connected && listener.Pending(),
                WatchdogMilliseconds), Is.True);
            using TcpClient connection = listener.AcceptTcpClient();
            using NetworkStream peer = connection.GetStream();
            peer.ReadTimeout = WatchdogMilliseconds;

            Assert.That(client.Send(payload), Is.EqualTo(SendResult.Success));
            Assert.That(client.Disconnect(), Is.True);
            ManualStopwatch.NowMilliseconds = TimeoutMilliseconds / 2;
            LimitedWriteSocket.AllowedBytes = PrefixLength;
            peer.ReadExactly(received.AsSpan(0, PrefixLength));
            Assert.That(received[..PrefixLength], Is.EqualTo(payload[..PrefixLength]));
            Assert.That(SpinWait.SpinUntil(() => LimitedWriteSocket.BytesSentBeforeBlock == PrefixLength,
                WatchdogMilliseconds), Is.True, "Expected a pending write before the deadline.");
            manager.Update();
            Assert.That(terminals, Is.Empty);

            ManualStopwatch.NowMilliseconds = TimeoutMilliseconds - DeltaMilliseconds;
            if (shouldFinishDrain)
            {
                LimitedWriteSocket.AllowedBytes = payload.Length;
                peer.ReadExactly(received.AsSpan(PrefixLength));
                Assert.That(received, Is.EqualTo(payload));
                Assert.That(peer.ReadByte(), Is.EqualTo(-1));
            }

            // Delivery proves the worker has progressed past the blocked write or half-close.
            // Keep the peer's write direction open until after the terminal event.
            peer.Write(reply);
            DeliverUntil(manager, () => hasReply, "Expected the peer's reply before the deadline.");
            Assert.That(terminals, Is.Empty);

            ManualStopwatch.NowMilliseconds = TimeoutMilliseconds;
            DeliverUntil(manager, () => terminals.Count > 0,
                $"Missing {expected} at the original {TimeoutMilliseconds} ms deadline.");
            manager.Update();
            Assert.That(terminals, Has.Count.EqualTo(1));
            Assert.That(terminals[0].Reason, Is.EqualTo(DisconnectReason.LocalClosed));
            Assert.That(terminals[0].Result, Is.EqualTo(expected));
        }

        private static void DeliverUntil(NetworkManager manager, Func<bool> condition, string message)
        {
            Assert.That(SpinWait.SpinUntil(() =>
            {
                manager.Update();
                return condition();
            }, WatchdogMilliseconds), Is.True, message);
        }
    }
}
