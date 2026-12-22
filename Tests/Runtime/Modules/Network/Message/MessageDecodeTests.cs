using System;
using System.Net.Sockets;
using System.Threading;
using Blanketmen.Hypnos.Network;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    [Category("Behavior")]
    public sealed class MessageDecodeTests
    {
        private sealed class RejectingCodec : TestMessageCodec
        {
            internal readonly Exception error;
            internal int attempts;

            internal RejectingCodec(bool shouldThrow)
            {
                if (shouldThrow)
                {
                    error = new FormatException();
                }
            }

            public override bool TryDecode(ReadOnlySpan<byte> payload, byte metadata, out TestMessage message)
            {
                ++attempts;
                if (payload.Length != 1 || payload[0] != 88)
                {
                    return base.TryDecode(payload, metadata, out message);
                }
                if (error != null)
                {
                    throw error;
                }
                message = null;
                return false;
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DecodeFailureAbortsOnlyThisConnectionAndSuppressesLaterMessages(bool shouldThrow)
        {
            using TcpClient first = new TcpClient();
            using TcpClient second = new TcpClient();
            RejectingCodec codec = new RejectingCodec(shouldThrow);
            using MessageServerProbe probe = new MessageServerProbe(messages: codec);
            ConnectionHandle bad = probe.Connect(first);
            ConnectionHandle good = probe.Connect(second);
            first.GetStream().Write(new byte[] { 1, 65, 1, 88, 1, 66 });
            if (shouldThrow)
            {
                Exception thrown = Assert.Throws<FormatException>(() => probe.PumpUntil(() => probe.disconnected.Count > 0));
                Assert.AreSame(codec.error, thrown);
                Assert.IsEmpty(probe.disconnected);
            }
            probe.PumpUntil(() => probe.disconnected.Count > 0);
            second.GetStream().Write(new byte[] { 1, 67 });
            probe.PumpUntil(() => probe.received.Count >= 2);

            Assert.AreEqual(new[] { (bad, (byte)0, "A"), (good, (byte)0, "C") }, probe.received);
            Assert.AreEqual(3, codec.attempts);
            Assert.AreEqual(2, codec.allocated.Count);
            Assert.AreEqual(codec.allocated, codec.released);
            Assert.AreEqual(1, probe.disconnected.Count);
            Assert.AreEqual(bad, probe.disconnected[0].handle);
            DisconnectInfo info = probe.disconnected[0].info;
            Assert.IsTrue(info.HasDecodeFailed);
            Assert.AreEqual(shouldThrow ? DisconnectReason.CodecError : DisconnectReason.ProtocolError, info.Reason);
            Assert.AreEqual(DisconnectResult.Aborted, info.Result);
            Assert.AreSame(codec.error, info.Exception);
            if (!shouldThrow)
            {
                Assert.AreEqual(ProtocolError.DecodeFailed, info.ProtocolError);
            }
        }

        [Test]
        public void DecodeFailureAfterSlotReusePreservesTheOldTerminalAndTheNewConnection()
        {
            using ManualResetEventSlim newFrame = new ManualResetEventSlim();
            using TcpClient first = new TcpClient();
            using TcpClient second = new TcpClient();
            VariableFrameCodec frames = new VariableFrameCodec();
            frames.Reading += (input, _) =>
            {
                if (input.Length >= 2 && input[1] == 67)
                {
                    newFrame.Set();
                }
            };
            RejectingCodec codec = new RejectingCodec(false);
            TcpOptions options = new TcpOptions { MaxConnections = 1, MaxFrameSize = 7 };
            using MessageServerProbe probe = new MessageServerProbe(frames, codec, options);
            ConnectionHandle old = probe.Connect(first);
            NetworkStream stream = first.GetStream();
            stream.Write(new byte[] { 1, 88, 1, 66 });
            first.Client.Shutdown(SocketShutdown.Send);
            Assert.AreEqual(-1, stream.ReadByte());

            probe.Open(second);
            second.GetStream().Write(new byte[] { 1, 67 });
            Assert.IsTrue(newFrame.Wait(MessageServerProbe.TimeoutMilliseconds));
            Assert.AreEqual(0, codec.attempts);
            probe.PumpUntil(() => probe.received.Count > 0 && probe.connections.Count == 2);
            ConnectionHandle current = probe.connections[1];
            Assert.AreNotEqual(old, current);
            Assert.AreEqual(new[] { (current, (byte)0, "C") }, probe.received);
            Assert.AreEqual(2, codec.attempts);
            Assert.AreEqual(1, probe.disconnected.Count);
            Assert.AreEqual(old, probe.disconnected[0].handle);
            DisconnectInfo info = probe.disconnected[0].info;
            Assert.IsTrue(info.HasDecodeFailed);
            Assert.AreEqual(DisconnectReason.RemoteClosed, info.Reason);
            Assert.AreEqual(DisconnectResult.Completed, info.Result);

            TestMessage reply = new TestMessage(0, "D");
            Assert.AreNotEqual(SendResult.Success, probe.server.Send(old, reply));
            Assert.AreEqual(SendResult.Success, probe.server.Send(current, reply));
            Assert.AreEqual(1, second.GetStream().ReadByte());
            Assert.AreEqual(68, second.GetStream().ReadByte());
        }
    }
}
