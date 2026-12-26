using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Blanketmen.Hypnos.Network;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    [Category("Behavior")]
    public sealed class MessageTransferTests
    {
        private sealed class StopSignal : Communicator
        {
            private readonly ManualResetEventSlim signal;

            internal StopSignal(ManualResetEventSlim signal) : base(1) => this.signal = signal;

            protected override void OnStopping() => signal.Set();

            protected override void DispatchEvent(ICommunicatorEvent evt) { }

            protected override void ReleaseEvent(ICommunicatorEvent evt) { }
        }

        private static VariableFrameCodec BlockingReader(ManualResetEventSlim entered, ManualResetEventSlim resume)
        {
            int caller = Environment.CurrentManagedThreadId;
            VariableFrameCodec frames = new VariableFrameCodec();
            frames.Reading += (_, _) =>
            {
                if (Environment.CurrentManagedThreadId == caller)
                {
                    return;
                }
                entered.Set();
                if (!resume.Wait(MessageServerProbe.TimeoutMilliseconds))
                {
                    throw new TimeoutException();
                }
            };
            return frames;
        }

        [Test]
        public void ClientAndServerExchangeIndependentMessagesWithOptionalHeaderFieldsAndTrailers()
        {
            using NetworkManager manager = new NetworkManager();
            TcpOptions options = new TcpOptions { MaxFrameSize = 7 };
            TestMessageCodec outgoing = new TestMessageCodec();
            TestMessageCodec replies = new TestMessageCodec();
            TcpMessageClient<TestMessage, byte> client = new TcpMessageClient<TestMessage, byte>(
                new VariableFrameCodec(), outgoing, options);
            TcpMessageServer<TestMessage, byte> server = new TcpMessageServer<TestMessage, byte>(
                new VariableFrameCodec(), replies, options);
            List<string> values = new List<string>();
            int caller = Environment.CurrentManagedThreadId;
            TestMessage source = new TestMessage(0, "ABCDEF");
            client.Connected += () =>
            {
                Assert.AreEqual(SendResult.Success, client.Send(source));
                source.text = "XYZ";
                source.kind = 9;
                Assert.AreEqual(SendResult.Success, client.Send(source));
            };
            server.Received += (handle, message) =>
            {
                Assert.AreEqual(caller, Environment.CurrentManagedThreadId);
                Assert.AreEqual(SendResult.Success, server.Send(handle, message));
            };
            client.Received += message =>
            {
                Assert.AreEqual(caller, Environment.CurrentManagedThreadId);
                values.Add(message.kind + "/" + message.text);
            };

            Assert.IsTrue(manager.Add(client));
            Assert.IsTrue(manager.Add(server));
            Assert.IsTrue(manager.Initialize());
            Assert.IsTrue(server.Listen(IPAddress.Loopback, 0));
            Assert.IsTrue(client.Connect("127.0.0.1", server.LocalEndPoint.Port));
            Assert.IsTrue(SpinWait.SpinUntil(() =>
            {
                manager.Update();
                return values.Count >= 2;
            }, TimeSpan.FromSeconds(5)));

            Assert.AreEqual(new[] { "0/ABCDEF", "9/XYZ" }, values);
            foreach (TestMessageCodec codec in new[] { outgoing, replies })
            {
                Assert.That(codec.threads, Is.All.EqualTo(caller));
                Assert.AreEqual(2, codec.allocated.Count);
                Assert.AreEqual(codec.allocated, codec.released);
            }
        }

        [Test]
        public void AFrameReadCanOverlapSendAndMustReturnBeforeDisposalCompletes()
        {
            using ManualResetEventSlim entered = new ManualResetEventSlim();
            using ManualResetEventSlim stopping = new ManualResetEventSlim();
            using TcpClient first = new TcpClient();
            using TcpClient second = new TcpClient();
            VariableFrameCodec frames = new VariableFrameCodec();
            int caller = Environment.CurrentManagedThreadId;
            bool hasOverlapped = false;
            bool hasExited = false;
            frames.Reading += (_, _) =>
            {
                if (Environment.CurrentManagedThreadId == caller)
                {
                    hasOverlapped = entered.IsSet && !Volatile.Read(ref hasExited);
                    return;
                }

                entered.Set();
                if (stopping.Wait(MessageServerProbe.TimeoutMilliseconds))
                {
                    Volatile.Write(ref hasExited, true);
                }
            };
            using MessageServerProbe probe = new MessageServerProbe(frames);
            Assert.IsTrue(probe.manager.Add(new StopSignal(stopping)));
            probe.Connect(first);
            ConnectionHandle target = probe.Connect(second);
            first.GetStream().Write(new byte[] { 1, 65 });
            Assert.IsTrue(entered.Wait(MessageServerProbe.TimeoutMilliseconds));
            Assert.AreEqual(SendResult.Success, probe.server.Send(target, new TestMessage(3, "X")));
            Assert.IsTrue(hasOverlapped);

            probe.Dispose();
            // The blocked reader prevented the worker from handing the queued frame to TCP.
            try
            {
                Assert.AreEqual(0, second.Client.Receive(new byte[1]));
            }
            catch (SocketException error) when (error.SocketErrorCode == SocketError.ConnectionReset ||
                error.SocketErrorCode == SocketError.ConnectionAborted)
            {
                // Forced close may signal a reset instead of EOF.
            }
            Assert.IsTrue(Volatile.Read(ref hasExited));
            Assert.IsEmpty(probe.received);
            Assert.IsEmpty(probe.messages.allocated);
            Assert.IsEmpty(probe.messages.released);
        }

        [Test]
        public void AReceiverExceptionReleasesOnlyThatMessageAndLeavesTheConnectionUsable()
        {
            using TcpClient peer = new TcpClient();
            using MessageServerProbe probe = new MessageServerProbe();
            ConnectionHandle handle = probe.Connect(peer);
            Exception expected = new InvalidOperationException();
            probe.server.Received += (_, message) =>
            {
                Assert.IsFalse(probe.messages.released.Contains(message));
                if (message.text == "A")
                {
                    throw expected;
                }
            };
            peer.GetStream().Write(new byte[] { 1, 65, 1, 66 });
            Exception thrown = Assert.Throws<InvalidOperationException>(() => probe.PumpUntil(() => probe.received.Count > 0));
            Assert.AreSame(expected, thrown);
            Assert.AreEqual(1, probe.messages.allocated.Count);
            Assert.AreEqual(probe.messages.allocated, probe.messages.released);
            probe.PumpUntil(() => probe.received.Count >= 2);

            Assert.AreEqual(new[] { (handle, (byte)0, "A"), (handle, (byte)0, "B") }, probe.received);
            Assert.AreEqual(probe.messages.allocated, probe.messages.released);
            Assert.AreEqual(SendResult.Success, probe.server.Send(handle, new TestMessage(0, "C")));
            Assert.AreEqual(1, peer.GetStream().ReadByte());
            Assert.AreEqual(67, peer.GetStream().ReadByte());
            Assert.IsEmpty(probe.disconnected);
        }

        [Test]
        public void CancelPendingConnectKeepsRetryClosedUntilCanceledIsDelivered()
        {
            using ManualResetEventSlim entered = new ManualResetEventSlim();
            using ManualResetEventSlim resume = new ManualResetEventSlim();
            using TcpClient peer = new TcpClient();
            VariableFrameCodec frames = BlockingReader(entered, resume);

            // Hold the network worker in an unrelated read, before it can resolve the new attempt.
            using MessageServerProbe probe = new MessageServerProbe(frames);
            TcpStreamClient client = new TcpStreamClient();
            Assert.IsTrue(probe.manager.Add(client));
            probe.Connect(peer);
            int port = probe.server.LocalEndPoint.Port;
            int canceled = 0;
            client.ConnectFailed += failure =>
            {
                Assert.AreEqual(ClientState.Disconnected, client.State);
                Assert.AreEqual(ConnectFailureReason.Canceled, failure.Reason);
                ++canceled;
                Assert.IsTrue(client.Connect("127.0.0.1", port));
            };
            client.Disconnected += _ => Assert.Fail("Canceling a pending attempt cannot disconnect a session.");
            try
            {
                peer.GetStream().Write(new byte[] { 1, 65 });
                Assert.IsTrue(entered.Wait(MessageServerProbe.TimeoutMilliseconds));
                Assert.IsTrue(client.Connect("localhost", port));
                Assert.IsTrue(client.Disconnect());
                Assert.IsFalse(client.Disconnect());
                Assert.IsFalse(client.Connect("127.0.0.1", port));
                Assert.AreEqual(0, canceled);
                probe.manager.Update();
                Assert.AreEqual(1, canceled);
            }
            finally
            {
                resume.Set();
            }

            probe.PumpUntil(() => client.State == ClientState.Connected && probe.connections.Count == 2);
            Assert.AreEqual(1, canceled);
            Assert.IsEmpty(probe.disconnected);
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void PendingSendLimitsApplyToEachConnectionAndToTheirCombinedUsage(bool isPerConnection, bool isByteLimit)
        {
            // Each first send occupies one slot and four wire bytes. Tighten only the selected limit.
            TcpOptions options = new TcpOptions
            {
                MaxFrameSize = 8,
                MaxPendingSends = 4,
                MaxPendingSendBytes = 24,
                PerConnection = new TcpLimits { MaxPendingSends = 4, MaxPendingSendBytes = 24 }
            };
            TcpLimits limits = isPerConnection ? options.PerConnection : options;
            if (isByteLimit)
            {
                limits.MaxPendingSendBytes = isPerConnection ? 4 : 8;
            }
            else
            {
                limits.MaxPendingSends = isPerConnection ? 1 : 2;
            }

            using ManualResetEventSlim entered = new ManualResetEventSlim();
            using ManualResetEventSlim resume = new ManualResetEventSlim();
            using TcpClient first = new TcpClient();
            using TcpClient second = new TcpClient();
            using MessageServerProbe probe = new MessageServerProbe(BlockingReader(entered, resume), options: options);
            ConnectionHandle a = probe.Connect(first);
            ConnectionHandle b = probe.Connect(second);
            TestMessage oneByteFrame = new TestMessage(0, "");
            try
            {
                first.GetStream().Write(new byte[] { 1, 65 });
                Assert.IsTrue(entered.Wait(MessageServerProbe.TimeoutMilliseconds));
                Assert.AreEqual(SendResult.Success, probe.server.Send(a, new TestMessage(0, "ABC")));
                if (isPerConnection)
                {
                    Assert.AreNotEqual(SendResult.Success, probe.server.Send(a, oneByteFrame));
                }
                Assert.AreEqual(SendResult.Success, probe.server.Send(b, new TestMessage(0, "DEF")));
                Assert.AreNotEqual(SendResult.Success, probe.server.Send(a, oneByteFrame));
                Assert.AreNotEqual(SendResult.Success, probe.server.Send(b, oneByteFrame));
            }
            finally
            {
                resume.Set();
            }

            using BinaryReader readerA = new BinaryReader(first.GetStream());
            using BinaryReader readerB = new BinaryReader(second.GetStream());
            Assert.AreEqual(new byte[] { 3, 65, 66, 67 }, readerA.ReadBytes(4));
            Assert.AreEqual(new byte[] { 3, 68, 69, 70 }, readerB.ReadBytes(4));
            Assert.IsTrue(SpinWait.SpinUntil(() => probe.server.Send(a, oneByteFrame) == SendResult.Success,
                MessageServerProbe.TimeoutMilliseconds));
            Assert.IsTrue(probe.server.Disconnect(a));
            Assert.IsTrue(probe.server.Disconnect(b));
            Assert.AreEqual(new byte[] { 0 }, readerA.ReadBytes(2));
            Assert.IsEmpty(readerB.ReadBytes(1));
        }
    }
}
