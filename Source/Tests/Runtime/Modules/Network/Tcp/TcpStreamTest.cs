using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using Blanketmen.Hypnos.Network;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    [TestFixture]
    [Category("Behavior")]
    public sealed class TcpStreamTest
    {
        [Test]
        public void ListenBindsImmediatelyAndDeafenPermitsANewBinding()
        {
            using NetworkManager manager = new NetworkManager();
            TcpStreamServer server = new TcpStreamServer();
            TcpStreamServer other = new TcpStreamServer();
            Assert.That(server.Listen(IPAddress.Loopback, 0), Is.False);
            Assert.That(manager.Add(server) && manager.Add(other) && manager.Initialize(), Is.True);
            Assert.That(server.Listen(null, 0), Is.False);
            Assert.That(server.Listen(IPAddress.Loopback, 65536), Is.False);
            Assert.That(server.Listen(IPAddress.Loopback, 0), Is.True);
            IPEndPoint bound = server.LocalEndPoint;
            Assert.That(bound.Port, Is.Positive);
            Assert.That(server.Listen(IPAddress.Loopback, 0), Is.False);
            Assert.That(other.Listen(bound.Address, bound.Port, out SocketError error), Is.False);
            Assert.That(error, Is.Not.EqualTo(SocketError.Success));
            Assert.That(server.LocalEndPoint, Is.EqualTo(bound));
            Assert.That(server.Deafen(), Is.True);
            Assert.That(server.Deafen(), Is.False);
            Assert.That(server.Listen(IPAddress.Loopback, 0), Is.True);
            manager.Dispose();
            Assert.That(server.LocalEndPoint, Is.Null);
            Assert.That(server.Listen(IPAddress.Loopback, 0), Is.False);
        }

        [Test]
        public void ConnectedPairExchangesOwnedBytesBeforeAndAfterDelivery()
        {
            using NetworkManager manager = new NetworkManager();
            TcpStreamClient client = new TcpStreamClient(new TcpOptions { MaxFrameSize = 1, StreamBufferSize = 2 });
            TcpStreamServer server = new TcpStreamServer(new TcpOptions { StreamBufferSize = 3 });
            Assert.That(client.Connect("127.0.0.1", 1), Is.False);
            Assert.That(manager.Add(client) && manager.Add(server) && manager.Initialize(), Is.True);
            Assert.That(server.Listen(IPAddress.Loopback, 0), Is.True);
            int thread = Thread.CurrentThread.ManagedThreadId;
            int connections = 0;
            ConnectionHandle handle = default;
            List<byte> received = new List<byte>();
            List<byte> response = new List<byte>();
            server.Connected += value =>
            {
                Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(thread));
                handle = value;
                ++connections;
            };
            server.Received += (value, bytes) =>
            {
                Assert.That(value, Is.EqualTo(handle).And.Not.EqualTo(default(ConnectionHandle)));
                received.AddRange(bytes.ToArray());
            };
            client.Connected += () => ++connections;
            client.Received += bytes =>
            {
                Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(thread));
                response.AddRange(bytes.ToArray());
            };
            Assert.That(client.Connect("", 1), Is.False);
            Assert.That(client.Connect("127.0.0.1", 0), Is.False);
            Assert.That(client.Connect("127.0.0.1", server.LocalEndPoint.Port), Is.True);
            Assert.That(client.Connect("127.0.0.1", server.LocalEndPoint.Port), Is.False);
            Assert.That(SpinWait.SpinUntil(() => client.State == ClientState.Connected, 5000), Is.True);
            byte[] bytes = { 1, 2, 3, 4 };
            Assert.That(client.Send(bytes), Is.EqualTo(SendResult.Success));
            bytes[0] = 5;
            Assert.That(client.Send(bytes.AsSpan(0, 1)), Is.EqualTo(SendResult.Success));
            bytes[0] = 6;
            Assert.That(connections, Is.Zero);
            Assert.That(received, Is.Empty);
            DeliverUntil(manager, () => received.Count >= 5 && connections >= 2);
            Assert.That(received, Is.EqualTo(new byte[] { 1, 2, 3, 4, 5 }));
            Assert.That(connections, Is.EqualTo(2));

            Assert.That(server.Deafen(), Is.True);
            Assert.That(server.Send(handle, bytes), Is.EqualTo(SendResult.Success));
            bytes[0] = 7;
            DeliverUntil(manager, () => response.Count >= 4);
            Assert.That(response, Is.EqualTo(new byte[] { 6, 2, 3, 4 }));
        }

        private static void DeliverUntil(NetworkManager manager, Func<bool> condition)
        {
            Assert.That(SpinWait.SpinUntil(() =>
            {
                manager.Update();
                return condition();
            }, 15000), Is.True, "Expected network events were not delivered.");
        }

        [Test]
        public void LocalCloseDrainsThenDeliversFinalBytesAndAllowsRetryInsideTerminal()
        {
            using NetworkManager manager = new NetworkManager();
            TcpStreamClient client = new TcpStreamClient();
            Assert.That(manager.Add(client) && manager.Initialize(), Is.True);
            using Socket listener = BindLoopback();
            listener.Listen(2);
            int port = ((IPEndPoint)listener.LocalEndPoint).Port;
            List<string> events = new List<string>();
            client.Connected += () =>
            {
                Assert.That(client.State, Is.EqualTo(ClientState.Disconnecting));
                events.Add("open");
            };
            client.Received += bytes => events.AddRange(Array.ConvertAll(bytes.ToArray(), b => b.ToString()));
            client.Disconnected += info =>
            {
                Assert.That(client.State, Is.EqualTo(ClientState.Disconnected));
                Assert.That(info.Reason, Is.EqualTo(DisconnectReason.LocalClosed));
                Assert.That(info.Result, Is.EqualTo(DisconnectResult.Completed));
                Assert.That(client.Connect("127.0.0.1", port), Is.True);
                events.Add("closed");
            };

            Assert.That(client.Connect("127.0.0.1", port), Is.True);
            using Socket peer = Accept(listener);
            Assert.That(SpinWait.SpinUntil(() => client.State == ClientState.Connected, 5000), Is.True);
            Assert.That(client.Send(new byte[] { 31, 32 }), Is.EqualTo(SendResult.Success));
            Assert.That(client.Disconnect(), Is.True);
            Assert.That(client.Disconnect(), Is.False);
            Assert.That(client.State, Is.EqualTo(ClientState.Disconnecting));
            Assert.That(client.Send(new byte[] { 99 }), Is.Not.EqualTo(SendResult.Success));
            Assert.That(ReceiveToEnd(peer), Is.EqualTo(new byte[] { 31, 32 }));
            Assert.That(peer.Send(new byte[] { 7, 8 }), Is.EqualTo(2));
            peer.Shutdown(SocketShutdown.Send);
            Assert.That(client.Connect("127.0.0.1", port), Is.False);
            Assert.That(events, Is.Empty);
            DeliverUntil(manager, () => events.Contains("closed"));
            Assert.That(events, Is.EqualTo(new[] { "open", "7", "8", "closed" }));
            using Socket next = Accept(listener);
            Assert.That(SpinWait.SpinUntil(() => client.State == ClientState.Connected, 5000), Is.True);
        }

        private static Socket BindLoopback()
        {
            Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                return socket;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private static Socket Accept(Socket listener)
        {
            Assert.That(listener.Poll(5000000, SelectMode.SelectRead), Is.True);
            return listener.Accept();
        }

        private static List<byte> ReceiveToEnd(Socket socket)
        {
            socket.ReceiveTimeout = 5000;
            List<byte> received = new List<byte>();
            byte[] bytes = new byte[128];
            int count;
            while ((count = socket.Receive(bytes)) > 0)
            {
                received.AddRange(bytes.AsSpan(0, count).ToArray());
            }
            return received;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ServerInvalidatesOldHandlesAndPreservesOnlyOneTerminal(bool shouldAbort)
        {
            using NetworkManager manager = new NetworkManager();
            TcpStreamServer server = new TcpStreamServer(new TcpOptions { MaxConnections = 1 });
            TcpStreamServer other = new TcpStreamServer();
            Assert.That(manager.Add(server) && manager.Add(other) && manager.Initialize(), Is.True);
            Assert.That(server.Listen(IPAddress.Loopback, 0) && other.Listen(IPAddress.Loopback, 0), Is.True);
            List<ConnectionHandle> handles = new List<ConnectionHandle>();
            ConnectionHandle foreign = default;
            List<DisconnectInfo> terminals = new List<DisconnectInfo>();
            server.Connected += handle => handles.Add(handle);
            other.Connected += handle => foreign = handle;
            server.Disconnected += (handle, info) =>
            {
                Assert.That(handle, Is.EqualTo(handles[0]));
                terminals.Add(info);
            };

            using Socket first = BindLoopback();
            using Socket second = BindLoopback();
            using Socket outsider = BindLoopback();
            first.Connect(server.LocalEndPoint);
            outsider.Connect(other.LocalEndPoint);
            DeliverUntil(manager, () => handles.Count == 1 && foreign != default);
            ConnectionHandle original = handles[0];
            if (shouldAbort)
            {
                Assert.That(server.Disconnect(original), Is.True);
                Assert.That(server.Abort(original), Is.True);
            }
            else
            {
                first.Shutdown(SocketShutdown.Send);
                Assert.That(ReceiveToEnd(first), Is.Empty);
            }
            Assert.That(server.Abort(original), Is.False);
            second.Connect(server.LocalEndPoint);
            DeliverUntil(manager, () => handles.Count > 1 && terminals.Count > 0);
            Assert.That(handles[1], Is.Not.EqualTo(original));
            Assert.That(terminals.Count, Is.EqualTo(1));
            Assert.That(terminals[0].Reason, Is.EqualTo(shouldAbort ? DisconnectReason.LocalClosed : DisconnectReason.RemoteClosed));
            Assert.That(terminals[0].Result, Is.EqualTo(shouldAbort ? DisconnectResult.Aborted : DisconnectResult.Completed));
            foreach (ConnectionHandle handle in new[] { default, original, foreign })
            {
                Assert.That(server.Send(handle, new byte[] { 88 }), Is.Not.EqualTo(SendResult.Success));
                Assert.That(server.Disconnect(handle), Is.False);
                Assert.That(server.Abort(handle), Is.False);
            }
            Assert.That(server.Send(handles[1], new byte[] { 99 }), Is.EqualTo(SendResult.Success));
            Assert.That(server.Disconnect(handles[1]), Is.True);
            Assert.That(ReceiveToEnd(second), Is.EqualTo(new byte[] { 99 }));
            Assert.That(other.Abort(foreign), Is.True);
        }

        [Test]
        public void FailedConnectLeavesRetryForTheFailureCallback()
        {
            using NetworkManager manager = new NetworkManager();
            TcpStreamClient client = new TcpStreamClient();
            Assert.That(manager.Add(client) && manager.Initialize(), Is.True);
            using Socket closedPort = BindLoopback();
            using Socket listener = BindLoopback();
            listener.Listen(1);
            int failures = 0;
            int successes = 0;
            client.ConnectFailed += failure =>
            {
                Assert.That(client.State, Is.EqualTo(ClientState.Disconnected));
                Assert.That(failure.SocketError, Is.Not.Null);
                ++failures;
                Assert.That(client.Connect("localhost", ((IPEndPoint)listener.LocalEndPoint).Port), Is.True);
            };
            client.Disconnected += _ => Assert.Fail("An unsuccessful attempt did not establish a connection.");
            client.Connected += () => ++successes;
            Assert.That(client.Connect("127.0.0.1", ((IPEndPoint)closedPort.LocalEndPoint).Port), Is.True);
            DeliverUntil(manager, () => successes >= 1);
            Assert.That(failures, Is.EqualTo(1));
            Assert.That(successes, Is.EqualTo(1));
            using Socket peer = Accept(listener);
            Assert.That(client.State, Is.EqualTo(ClientState.Connected));
            Assert.That(client.Abort(), Is.True);
            Assert.That(client.Abort(), Is.False);
        }

        [Test]
        public void ResetIsReportedOnceWithoutStoppingOtherSessions()
        {
            using NetworkManager manager = new NetworkManager();
            TcpStreamServer server = new TcpStreamServer();
            Assert.That(manager.Add(server) && manager.Initialize() && server.Listen(IPAddress.Loopback, 0), Is.True);
            using Socket first = BindLoopback();
            using Socket second = BindLoopback();
            List<DisconnectInfo> failures = new List<DisconnectInfo>();
            List<ConnectionHandle> handles = new List<ConnectionHandle>();
            server.Connected += handle => handles.Add(handle);
            server.Disconnected += (handle, info) =>
            {
                Assert.That(handle, Is.EqualTo(handles[0]));
                failures.Add(info);
            };
            first.Connect(server.LocalEndPoint);
            DeliverUntil(manager, () => handles.Count == 1);
            second.Connect(server.LocalEndPoint);
            DeliverUntil(manager, () => handles.Count == 2);
            first.LingerState = new LingerOption(true, 0);
            first.Dispose();
            Assert.That(SpinWait.SpinUntil(() =>
            {
                manager.Update();
                return failures.Count > 0;
            }, 3000), Is.True);
            Assert.That(failures.Count, Is.EqualTo(1));
            Assert.That(failures[0].Reason, Is.EqualTo(DisconnectReason.TransportError));
            Assert.That(failures[0].Result, Is.EqualTo(DisconnectResult.Failed));
            Assert.That(failures[0].SocketError, Is.Not.Null);
            Assert.That(server.Send(handles[1], new byte[] { 5 }), Is.EqualTo(SendResult.Success));
            Assert.That(server.Disconnect(handles[1]), Is.True);
            Assert.That(ReceiveToEnd(second), Is.EqualTo(new byte[] { 5 }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void StreamCanCrossAnIndividualOrSharedReceiveLimit(bool isShared)
        {
            TcpOptions options = new TcpOptions
            {
                MaxPendingReceiveBytes = isShared ? 2 : 64,
                MaxPendingSendBytes = isShared ? 4 : 64,
                PerConnection = { MaxPendingReceiveBytes = isShared ? 64 : 2, MaxPendingSendBytes = isShared ? 64 : 4 }
            };
            using NetworkManager manager = new NetworkManager();
            TcpStreamServer server = new TcpStreamServer(options);
            options.MaxPendingSendBytes = options.PerConnection.MaxPendingSendBytes = 1;
            Assert.That(manager.Add(server) && manager.Initialize() && server.Listen(IPAddress.Loopback, 0), Is.True);
            using Socket peer = BindLoopback();
            List<byte> received = new List<byte>();
            ConnectionHandle handle = default;
            server.Connected += value => handle = value;
            server.Received += (_, bytes) => received.AddRange(bytes.ToArray());
            peer.Connect(server.LocalEndPoint);
            byte[] input = { 1, 2, 3, 4, 5 };
            Assert.That(peer.Send(input), Is.EqualTo(input.Length));
            Assert.That(SpinWait.SpinUntil(() =>
            {
                manager.Update();
                return received.Count >= input.Length;
            }, 2000), Is.True);
            Assert.That(received, Is.EqualTo(input));
            Assert.That(server.Send(handle, input), Is.EqualTo(SendResult.TooLarge));
            Assert.That(server.Send(handle, input.AsSpan(1)), Is.EqualTo(SendResult.Success));
            Assert.That(server.Disconnect(handle), Is.True);
            Assert.That(ReceiveToEnd(peer), Is.EqualTo(new byte[] { 2, 3, 4, 5 }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FirstUpdateRespectsTheIndividualOrSharedPendingReceiveLimit(bool isShared)
        {
            TcpOptions options = new TcpOptions
            {
                StreamBufferSize = 1,
                MaxConnections = 2,
                MaxPendingEvents = 8,
                MaxEventsPerUpdate = null,
                MaxPendingReceiveBytes = isShared ? 1 : 8,
                PerConnection = { MaxPendingEvents = 8, MaxPendingReceiveBytes = isShared ? 8 : 1 }
            };
            using NetworkManager manager = new NetworkManager();
            TcpStreamServer server = new TcpStreamServer(options);
            Assert.That(manager.Add(server) && manager.Initialize() && server.Listen(IPAddress.Loopback, 0), Is.True);
            using Socket first = BindLoopback();
            using Socket second = isShared ? BindLoopback() : null;
            Socket[] peers = isShared ? new[] { first, second } : new[] { first };
            byte[][] inputs = isShared ? new[] { new byte[] { 31 }, new byte[] { 32 } } : new[] { new byte[] { 31, 32 } };
            List<ConnectionHandle> handles = new List<ConnectionHandle>();
            Dictionary<ConnectionHandle, List<byte>> received = new Dictionary<ConnectionHandle, List<byte>>();
            HashSet<ConnectionHandle> disconnected = new HashSet<ConnectionHandle>();
            int totalBytes = 0;
            server.Connected += handle =>
            {
                handles.Add(handle);
                received.Add(handle, new List<byte>());
            };
            server.Received += (handle, bytes) =>
            {
                Assert.That(disconnected.Contains(handle), Is.False);
                received[handle].AddRange(bytes.ToArray());
                totalBytes += bytes.Length;
            };
            server.Disconnected += (handle, info) =>
            {
                Assert.That(disconnected.Add(handle), Is.True);
                Assert.That(info.Reason, Is.EqualTo(DisconnectReason.RemoteClosed));
                Assert.That(info.Result, Is.EqualTo(DisconnectResult.Completed));
            };

            for (int index = 0; index < peers.Length; ++index)
            {
                peers[index].Connect(server.LocalEndPoint);
                DeliverUntil(manager, () => handles.Count > index);
            }
            for (int index = 0; index < peers.Length; ++index)
            {
                Assert.That(peers[index].Send(inputs[index]), Is.EqualTo(inputs[index].Length));
                peers[index].Shutdown(SocketShutdown.Send);
            }
            // The server's EOF confirms that all input reached it while delivery was paused.
            foreach (Socket peer in peers)
            {
                Assert.That(ReceiveToEnd(peer), Is.Empty);
            }

            manager.Update();
            TcpLimits limits = isShared ? options : options.PerConnection;
            Assert.That(totalBytes, Is.Positive.And.LessThanOrEqualTo(limits.MaxPendingReceiveBytes));
            DeliverUntil(manager, () => disconnected.Count == peers.Length);
            Assert.That(disconnected, Is.EquivalentTo(handles));
            for (int index = 0; index < peers.Length; ++index)
            {
                Assert.That(received[handles[index]], Is.EqualTo(inputs[index]));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OneDeadlineReportsWhetherTheLocalWriteFinished(bool shouldBlockSend)
        {
            const int LargeSend = 12 * 1024 * 1024;
            TcpOptions options = new TcpOptions
            {
                MaxPendingSendBytes = LargeSend,
                DisconnectTimeout = TimeSpan.FromMilliseconds(250)
            };
            using NetworkManager manager = new NetworkManager();
            TcpStreamClient client = new TcpStreamClient(options);
            Assert.That(manager.Add(client) && manager.Initialize(), Is.True);
            using Socket listener = BindLoopback();
            listener.ReceiveBufferSize = 1024;
            listener.Listen(1);
            List<DisconnectInfo> terminals = new List<DisconnectInfo>();
            client.Disconnected += info => terminals.Add(info);
            Assert.That(client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndPoint).Port), Is.True);
            using Socket peer = Accept(listener);
            Assert.That(SpinWait.SpinUntil(() => client.State == ClientState.Connected, 5000), Is.True);
            if (shouldBlockSend)
            {
                Assert.That(client.Send(new byte[LargeSend]), Is.EqualTo(SendResult.Success));
            }
            Assert.That(client.Disconnect(), Is.True);
            if (!shouldBlockSend) Assert.That(ReceiveToEnd(peer), Is.Empty);
            Assert.That(SpinWait.SpinUntil(() =>
            {
                manager.Update();
                return terminals.Count > 0;
            }, 4000), Is.True);
            Assert.That(terminals.Count, Is.EqualTo(1));
            Assert.That(terminals[0].Reason, Is.EqualTo(DisconnectReason.LocalClosed));
            Assert.That(terminals[0].Result, Is.EqualTo(shouldBlockSend ? DisconnectResult.SendTimeout : DisconnectResult.RemoteCloseTimeout));
            Assert.That(client.State, Is.EqualTo(ClientState.Disconnected));
        }

        [TestCase(true, DisconnectResult.RemoteCloseTimeout)]
        [TestCase(false, DisconnectResult.SendTimeout)]
        public void DrainingAndWaitingForThePeerShareTheOriginalDeadline(bool shouldFinishDrain, DisconnectResult expected)
        {
            const int LargeSend = 12 * 1024 * 1024;
            const int ReadSize = 1024 * 1024;
            const int TimeoutMilliseconds = 2000;
            const int BlockedMilliseconds = 1000;
            using NetworkManager manager = new NetworkManager();
            TcpStreamClient client = new TcpStreamClient(new TcpOptions
            {
                MaxPendingSendBytes = LargeSend,
                DisconnectTimeout = TimeSpan.FromMilliseconds(TimeoutMilliseconds)
            });
            Assert.That(manager.Add(client) && manager.Initialize(), Is.True);
            using Socket listener = BindLoopback();
            listener.ReceiveBufferSize = 1024;
            listener.Listen(1);
            List<DisconnectInfo> terminals = new List<DisconnectInfo>();
            client.Disconnected += info => terminals.Add(info);
            Assert.That(client.Connect("127.0.0.1", ((IPEndPoint)listener.LocalEndPoint).Port), Is.True);
            using Socket peer = Accept(listener);
            peer.ReceiveTimeout = 5000;
            Assert.That(SpinWait.SpinUntil(() => client.State == ClientState.Connected, 5000), Is.True);
            Assert.That(client.Send(new byte[LargeSend]), Is.EqualTo(SendResult.Success));

            Stopwatch elapsed = Stopwatch.StartNew();
            Assert.That(client.Disconnect(), Is.True);
            Thread.Sleep(BlockedMilliseconds);
            peer.ReceiveBufferSize = ReadSize;
            byte[] bytes = new byte[ReadSize];
            int remaining = shouldFinishDrain ? int.MaxValue : LargeSend / 2;
            int count;
            while (remaining > 0 && (count = peer.Receive(bytes)) > 0)
            {
                remaining -= count;
            }
            manager.Update();
            Assert.That(terminals, Is.Empty, "The peer must finish reading before the deadline.");

            // A deadline restarted by this progress would end at least BlockedMilliseconds later.
            DeliverUntil(manager, () => terminals.Count > 0);
            Assert.That(elapsed.ElapsedMilliseconds,
                Is.InRange(TimeoutMilliseconds, TimeoutMilliseconds + BlockedMilliseconds - 1));
            Assert.That(terminals.Count, Is.EqualTo(1));
            Assert.That(terminals[0].Reason, Is.EqualTo(DisconnectReason.LocalClosed));
            Assert.That(terminals[0].Result, Is.EqualTo(expected));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IPv6AndDualStackAcceptTheRequestedFamilies(bool isDualMode)
        {
            if (!Socket.OSSupportsIPv6) Assert.Ignore("No system IPv6 support.");
            using NetworkManager manager = new NetworkManager();
            TcpStreamServer server = new TcpStreamServer(new TcpOptions { IsDualMode = isDualMode });
            TcpStreamClient client = new TcpStreamClient();
            Assert.That(manager.Add(server) && manager.Add(client) && manager.Initialize(), Is.True);
            if (isDualMode) Assert.That(server.Listen(IPAddress.Loopback, 0), Is.False);
            Assert.That(server.Listen(isDualMode ? IPAddress.IPv6Any : IPAddress.IPv6Loopback, 0), Is.True);
            int port = server.LocalEndPoint.Port;
            List<ConnectionHandle> handles = new List<ConnectionHandle>();
            server.Connected += handle => handles.Add(handle);
            Assert.That(client.Connect("::1", port), Is.True);
            DeliverUntil(manager, () => handles.Count == 1 && client.State == ClientState.Connected);
            if (isDualMode)
            {
                using Socket peer = BindLoopback();
                peer.Connect(IPAddress.Loopback, port);
                DeliverUntil(manager, () => handles.Count == 2);
                Assert.That(handles[0], Is.Not.EqualTo(handles[1]));
            }
        }

        [Test]
        public void UnexpectedListenStopIsReportedOnceWithoutAffectingPeersOrANewListener()
        {
            using NetworkManager manager = new NetworkManager();
            TcpStreamServer server = new TcpStreamServer();
            Assert.That(manager.Add(server) && manager.Initialize() && server.Listen(IPAddress.Loopback, 0), Is.True);
            List<ConnectionHandle> handles = new List<ConnectionHandle>();
            List<SocketError> stops = new List<SocketError>();
            server.Connected += handles.Add;
            server.ListenStopped += stops.Add;
            using Socket first = BindLoopback();
            first.Connect(server.LocalEndPoint);
            DeliverUntil(manager, () => handles.Count > 0);

            FailListener(server);
            Assert.That(SpinWait.SpinUntil(() => server.Listen(IPAddress.Loopback, 0), 5000), Is.True);
            IPEndPoint replacement = server.LocalEndPoint;
            Assert.That(stops, Is.Empty);
            DeliverUntil(manager, () => stops.Count > 0);
            Assert.That(stops[0], Is.Not.EqualTo(SocketError.Success));
            Assert.That(server.LocalEndPoint, Is.EqualTo(replacement));

            Assert.That(server.Send(handles[0], new byte[] { 42 }), Is.EqualTo(SendResult.Success));
            first.ReceiveTimeout = 5000;
            byte[] bytes = new byte[1];
            Assert.That(first.Receive(bytes), Is.EqualTo(1));
            Assert.That(bytes[0], Is.EqualTo(42));

            using Socket second = BindLoopback();
            second.Connect(replacement);
            DeliverUntil(manager, () => handles.Count >= 2);
            Assert.That(handles[1], Is.Not.EqualTo(handles[0]));
            Assert.That(server.Deafen(), Is.True);
            manager.Update();
            Assert.That(stops.Count, Is.EqualTo(1));
        }

        private static void FailListener(TcpStreamServer server)
        {
            // Inject failure at the socket boundary without asking the server to stop.
            const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
            lock (typeof(TcpCommunicator).GetProperty("Gate", Members).GetValue(server))
            {
                Socket socket = (Socket)typeof(TcpServerBase).GetField("listener", Members).GetValue(server);
                socket.Dispose();
            }
        }

        [Test]
        public void DisposingManagerClosesAnActivePeerWithoutAnotherUpdate()
        {
            using NetworkManager manager = new NetworkManager();
            TcpStreamServer server = new TcpStreamServer();
            Assert.That(manager.Add(server) && manager.Initialize() && server.Listen(IPAddress.Loopback, 0), Is.True);
            ConnectionHandle handle = default;
            server.Connected += value => handle = value;
            int disconnects = 0;
            server.Disconnected += (value, info) => ++disconnects;
            using Socket peer = BindLoopback();
            peer.Connect(server.LocalEndPoint);
            DeliverUntil(manager, () => handle != default);
            manager.Dispose();
            Assert.That(disconnects, Is.Zero);
            Assert.That(server.Send(handle, new byte[] { 42 }), Is.Not.EqualTo(SendResult.Success));
            Assert.That(peer.Poll(5000000, SelectMode.SelectRead), Is.True);
            int count = peer.Receive(new byte[1], 0, 1, SocketFlags.None, out SocketError error);
            if (error == SocketError.Success) Assert.That(count, Is.Zero);
            else Assert.That(error, Is.EqualTo(SocketError.ConnectionReset).Or.EqualTo(SocketError.ConnectionAborted));
        }
    }
}
