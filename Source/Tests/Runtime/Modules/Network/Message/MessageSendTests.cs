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
    public sealed class MessageSendTests
    {
        private sealed class FaultyEncoder : TestMessageCodec
        {
            internal Exception error;
            internal Action beforeEncode;

            public override MessageEncodeResult Encode(TestMessage message, Span<byte> destination,
                out int written, out byte metadata)
            {
                if (error != null)
                {
                    throw error;
                }
                beforeEncode?.Invoke();
                return base.Encode(message, destination, out written, out metadata);
            }
        }

        private sealed class FaultyWriter : VariableFrameCodec
        {
            internal Exception error;
            internal Action beforeWrite;
            internal bool shouldReject;
            internal bool hasOversizedHeader;
            internal bool hasExtraFrame;

            public override bool TryWrite(ReadOnlySpan<byte> payload, byte metadata, Span<byte> header, Span<byte> trailer,
                out int headerSize, out int trailerSize)
            {
                if (error != null)
                {
                    throw error;
                }
                beforeWrite?.Invoke();
                bool success = base.TryWrite(payload, metadata, header, trailer, out headerSize, out trailerSize);
                if (hasOversizedHeader)
                {
                    headerSize = int.MaxValue;
                }
                if (hasExtraFrame)
                {
                    header[0] = 0;
                }
                return success && !shouldReject;
            }
        }

        private static List<string> ObserveSend(FaultyEncoder messages, FaultyWriter frames, string changeAt, Action changeTarget)
        {
            int caller = Environment.CurrentManagedThreadId;
            List<string> calls = new List<string>();
            void OnCall(string name)
            {
                calls.Add(name);
                if (name == changeAt)
                {
                    changeAt = null;
                    changeTarget();
                }
            }

            messages.beforeEncode = () => OnCall("encode");
            frames.beforeWrite = () => OnCall("write");
            frames.Reading += (_, _) =>
            {
                if (Environment.CurrentManagedThreadId == caller) OnCall("read");
            };
            return calls;
        }

        [Test]
        public void FailedEncodesAndInvalidFramesDoNotInterruptOrPartiallyEnterTheWire()
        {
            using TcpClient peer = new TcpClient();
            FaultyWriter frames = new FaultyWriter();
            FaultyEncoder messages = new FaultyEncoder();
            using MessageServerProbe probe = new MessageServerProbe(frames, messages);
            ConnectionHandle handle = probe.Connect(peer);
            TcpMessageServer<TestMessage, byte> server = probe.server;
            TestMessage message = new TestMessage(2, "ABCD");
            Assert.AreEqual(SendResult.Success, server.Send(handle, message));
            message.text = "X";

            Assert.AreEqual(SendResult.EncodeFailed, server.Send(handle, new TestMessage(0, null)));
            Assert.AreEqual(SendResult.TooLarge, server.Send(handle, new TestMessage(0, "ABCDEFGH")));
            Assert.AreEqual(SendResult.TooLarge, server.Send(handle, new TestMessage(2, "ABCDE")));
            frames.shouldReject = true;
            Assert.AreEqual(SendResult.InvalidFrame, server.Send(handle, message));
            frames.shouldReject = false;
            frames.hasOversizedHeader = true;
            Assert.AreEqual(SendResult.InvalidFrame, server.Send(handle, message));
            frames.hasOversizedHeader = false;
            frames.hasExtraFrame = true;
            Assert.AreEqual(SendResult.InvalidFrame, server.Send(handle, message));
            frames.hasExtraFrame = false;

            messages.error = new FormatException();
            Assert.AreSame(messages.error, Assert.Throws<FormatException>(() => server.Send(handle, message)));
            messages.error = null;
            frames.error = new InvalidOperationException();
            Assert.AreSame(frames.error, Assert.Throws<InvalidOperationException>(() => server.Send(handle, message)));
            frames.error = null;
            Exception validation = new InvalidDataException();
            bool shouldThrow = true;
            frames.Reading += (_, _) =>
            {
                if (shouldThrow)
                {
                    throw validation;
                }
            };
            Assert.AreSame(validation, Assert.Throws<InvalidDataException>(() => server.Send(handle, message)));
            shouldThrow = false;

            message.kind = 0;
            Assert.AreEqual(SendResult.Success, server.Send(handle, message));
            Assert.IsTrue(server.Disconnect(handle));
            messages.error = new Exception("A closed target must be rejected before encoding.");
            Assert.AreNotEqual(SendResult.Success, server.Send(handle, message));
            using BinaryReader reader = new BinaryReader(peer.GetStream());
            Assert.AreEqual(new byte[] { 0x84, 2, 65, 66, 67, 68, 0xFD, 1, 88 }, reader.ReadBytes(10));
            Assert.IsEmpty(messages.released);
        }

        [TestCase("encode")]
        [TestCase("encode", "write")]
        [TestCase("encode", "write", "read")]
        public void AnOutgoingFrameCannotMoveToTheReplacementClientConnection(params string[] expectedCalls)
        {
            using NetworkManager manager = new NetworkManager();
            TcpStreamServer server = new TcpStreamServer();
            bool isPeerConnected = false;
            List<byte> bytes = new List<byte>();
            server.Connected += _ => isPeerConnected = true;
            server.Disconnected += (_, _) => isPeerConnected = false;
            server.Received += (_, chunk) => bytes.AddRange(chunk.ToArray());
            FaultyEncoder codec = new FaultyEncoder();
            FaultyWriter frames = new FaultyWriter();
            TcpMessageClient<TestMessage, byte> client = new TcpMessageClient<TestMessage, byte>(frames, codec);
            Assert.IsTrue(manager.Add(server));
            Assert.IsTrue(manager.Add(client));
            Assert.IsTrue(manager.Initialize());
            Assert.IsTrue(server.Listen(IPAddress.Loopback, 0));

            void AwaitState(ClientState state)
            {
                Assert.IsTrue(SpinWait.SpinUntil(() =>
                {
                    manager.Update();
                    return client.State == state && isPeerConnected == (state == ClientState.Connected);
                }, MessageServerProbe.TimeoutMilliseconds));
            }

            Assert.IsTrue(client.Connect("127.0.0.1", server.LocalEndPoint.Port));
            AwaitState(ClientState.Connected);
            // Send starts outside Update, so the codec can advance delivery without reentering Update.
            List<string> calls = ObserveSend(codec, frames, expectedCalls[^1], () =>
            {
                Assert.IsTrue(client.Abort());
                AwaitState(ClientState.Disconnected);
                Assert.IsEmpty(bytes);
                Assert.IsTrue(client.Connect("127.0.0.1", server.LocalEndPoint.Port));
                AwaitState(ClientState.Connected);
            });

            Assert.AreEqual(SendResult.NotConnected, client.Send(new TestMessage(0, "old")));
            Assert.AreEqual(expectedCalls, calls);
            calls.Clear();
            Assert.AreEqual(SendResult.Success, client.Send(new TestMessage(0, "new")));
            Assert.AreEqual(new[] { "encode", "write", "read" }, calls);
            Assert.IsTrue(client.Disconnect());
            AwaitState(ClientState.Disconnected);
            manager.Update();
            Assert.AreEqual(new byte[] { 3, 110, 101, 119 }, bytes);
        }

        [TestCase("encode")]
        [TestCase("encode", "write")]
        [TestCase("encode", "write", "read")]
        public void DisposalDuringSendPreventsFurtherCodecCalls(params string[] expectedCalls)
        {
            using TcpClient peer = new TcpClient();
            FaultyWriter frames = new FaultyWriter();
            FaultyEncoder messages = new FaultyEncoder();
            using MessageServerProbe probe = new MessageServerProbe(frames, messages);
            ConnectionHandle handle = probe.Connect(peer);
            List<string> calls = ObserveSend(messages, frames, expectedCalls[^1], probe.manager.Dispose);

            Assert.AreEqual(SendResult.NotConnected, probe.server.Send(handle, new TestMessage(0, "A")));
            Assert.AreEqual(expectedCalls, calls);
            int count = peer.Client.Receive(new byte[1], 0, 1, SocketFlags.None, out SocketError error);
            if (error == SocketError.Success) Assert.AreEqual(0, count);
            else Assert.That(error, Is.EqualTo(SocketError.ConnectionReset).Or.EqualTo(SocketError.ConnectionAborted));
        }
    }
}
