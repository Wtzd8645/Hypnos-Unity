using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Blanketmen.Hypnos.Network;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    [Category("Behavior")]
    public sealed class MessageFrameTests
    {
        private sealed class EndDelimitedFrameCodec : IFrameCodec<byte>
        {
            public int MaxHeaderSize => 0;
            public int MaxTrailerSize => 0;

            public bool TryWrite(ReadOnlySpan<byte> payload, byte metadata, Span<byte> header, Span<byte> trailer,
                out int headerSize, out int trailerSize)
            {
                headerSize = 0;
                trailerSize = 0;
                return true;
            }

            public FrameReadResult Read(ReadOnlySpan<byte> input, bool endOfInput, int maxFrameSize,
                out int frameSize, out int payloadOffset, out int payloadSize, out byte metadata)
            {
                frameSize = input.Length;
                payloadOffset = 0;
                payloadSize = input.Length;
                metadata = 19;
                return endOfInput ? FrameReadResult.Complete : FrameReadResult.NeedEndOfInput;
            }
        }

        public enum ReaderFault
        {
            Exception,
            InvalidRange,
            NoProgress,
            NegativeMinimum
        }

        private sealed class FaultyFrameReader : VariableFrameCodec
        {
            internal readonly Exception error = new FormatException();
            internal ReaderFault fault;

            public override FrameReadResult Read(ReadOnlySpan<byte> input, bool endOfInput, int maxFrameSize,
                out int frameSize, out int payloadOffset, out int payloadSize, out byte metadata)
            {
                FrameReadResult result = base.Read(input, endOfInput, maxFrameSize,
                    out frameSize, out payloadOffset, out payloadSize, out metadata);
                if (result == FrameReadResult.Complete && payloadSize > 0 && input[payloadOffset] == 88)
                {
                    switch (fault)
                    {
                        case ReaderFault.Exception:
                            throw error;
                        case ReaderFault.InvalidRange:
                            payloadSize = int.MaxValue;
                            break;
                        case ReaderFault.NoProgress:
                            frameSize = payloadOffset = payloadSize = 0;
                            break;
                        case ReaderFault.NegativeMinimum:
                            frameSize = -1;
                            return FrameReadResult.NeedMore;
                    }
                }
                return result;
            }
        }

        [TestCase(ReaderFault.Exception)]
        [TestCase(ReaderFault.InvalidRange)]
        [TestCase(ReaderFault.NoProgress)]
        [TestCase(ReaderFault.NegativeMinimum)]
        public void ALocalFrameReaderFaultIsConfinedToItsConnection(ReaderFault fault)
        {
            using TcpClient first = new TcpClient();
            using TcpClient second = new TcpClient();
            FaultyFrameReader reader = new FaultyFrameReader { fault = fault };
            using MessageServerProbe probe = new MessageServerProbe(reader);
            ConnectionHandle bad = probe.Connect(first);
            ConnectionHandle good = probe.Connect(second);
            first.GetStream().Write(new byte[] { 1, 88, 1, 66 });
            probe.PumpUntil(() => probe.disconnected.Count > 0);
            second.GetStream().Write(new byte[] { 1, 67 });
            probe.PumpUntil(() => probe.received.Count > 0);

            Assert.AreEqual(new[] { (good, (byte)0, "C") }, probe.received);
            Assert.AreEqual(1, probe.disconnected.Count);
            Assert.AreEqual(bad, probe.disconnected[0].handle);
            DisconnectInfo info = probe.disconnected[0].info;
            Assert.AreEqual(DisconnectReason.CodecError, info.Reason);
            Assert.AreEqual(DisconnectResult.Aborted, info.Result);
            Assert.IsNotNull(info.Exception);
            if (fault == ReaderFault.Exception)
            {
                Assert.AreSame(reader.error, info.Exception);
            }
        }

        [Test]
        public void DisconnectAfterSendDeliversOneEndDelimitedMessageBeforeTheTerminal()
        {
            using MessageServerProbe probe = new MessageServerProbe(new EndDelimitedFrameCodec());
            TcpMessageClient<TestMessage, byte> client = new TcpMessageClient<TestMessage, byte>(
                new EndDelimitedFrameCodec(), new TestMessageCodec());
            Assert.IsTrue(probe.manager.Add(probe.server));
            Assert.IsTrue(probe.manager.Add(client));
            Assert.IsTrue(probe.manager.Initialize());
            Assert.IsTrue(probe.server.Listen(IPAddress.Loopback, 0));
            Assert.IsTrue(client.Connect("127.0.0.1", probe.server.LocalEndPoint.Port));
            probe.PumpUntil(() => probe.connections.Count == 1 && client.State == ClientState.Connected);

            ConnectionHandle handle = probe.connections[0];
            probe.server.Received += (_, _) => Assert.IsEmpty(probe.disconnected);
            Assert.AreEqual(SendResult.Success, client.Send(new TestMessage(19, "final")));
            Assert.IsTrue(client.Disconnect());
            probe.PumpUntil(() => probe.disconnected.Count > 0 && client.State == ClientState.Disconnected);

            Assert.AreEqual(new[] { (handle, (byte)19, "final") }, probe.received);
            Assert.AreEqual(1, probe.disconnected.Count);
            Assert.AreEqual(handle, probe.disconnected[0].handle);
            Assert.AreEqual(DisconnectReason.RemoteClosed, probe.disconnected[0].info.Reason);
            Assert.AreEqual(DisconnectResult.Completed, probe.disconnected[0].info.Result);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AtTheFrameLimitOnlyEofCanCompleteAnEndDelimitedMessage(bool hasExtraByte)
        {
            using TcpClient peer = new TcpClient();
            using MessageServerProbe probe = new MessageServerProbe(new EndDelimitedFrameCodec());
            ConnectionHandle handle = probe.Connect(peer);
            peer.GetStream().Write(new byte[] { 65, 66, 67, 68, 69, 70, 71 });
            if (hasExtraByte)
            {
                peer.GetStream().WriteByte(72);
            }
            else
            {
                peer.Client.Shutdown(SocketShutdown.Send);
            }
            probe.PumpUntil(() => probe.disconnected.Count > 0);

            DisconnectInfo info = probe.disconnected[0].info;
            Assert.AreEqual(handle, probe.disconnected[0].handle);
            if (hasExtraByte)
            {
                Assert.IsEmpty(probe.received);
                Assert.AreEqual(DisconnectReason.ProtocolError, info.Reason);
                Assert.AreEqual(ProtocolError.TooLarge, info.ProtocolError);
                Assert.AreEqual(DisconnectResult.Aborted, info.Result);
            }
            else
            {
                Assert.AreEqual(new[] { (handle, (byte)19, "ABCDEFG") }, probe.received);
                Assert.AreEqual(DisconnectReason.RemoteClosed, info.Reason);
                Assert.AreEqual(DisconnectResult.Completed, info.Result);
                Assert.IsFalse(info.HasIncompleteTail);
            }
        }

        [TestCase(ProtocolError.TooLarge, new byte[] { 7 })]
        [TestCase(ProtocolError.InvalidFrame, new byte[] { 0x81, 0, 66, 0xFF, 1, 67 })]
        [TestCase(ProtocolError.InvalidFrame, new byte[] { 0x81, 1, 66, 0xEE, 1, 67 })]
        public void ProtocolErrorEndsTheConnectionAfterOnlyTheValidPrefix(ProtocolError error, byte[] fault)
        {
            using TcpClient peer = new TcpClient();
            using MessageServerProbe probe = new MessageServerProbe();
            ConnectionHandle handle = probe.Connect(peer);
            NetworkStream stream = peer.GetStream();
            stream.Write(new byte[] { 1, 65 });
            stream.Write(fault);
            probe.PumpUntil(() => probe.disconnected.Count > 0);

            Assert.AreEqual(new[] { (handle, (byte)0, "A") }, probe.received);
            Assert.AreEqual(1, probe.disconnected.Count);
            Assert.AreEqual(handle, probe.disconnected[0].handle);
            DisconnectInfo info = probe.disconnected[0].info;
            Assert.AreEqual(DisconnectReason.ProtocolError, info.Reason);
            Assert.AreEqual(DisconnectResult.Aborted, info.Result);
            Assert.AreEqual(error, info.ProtocolError);
        }

        [Test]
        public void SplitFramesAndBatchedFramesPreserveMetadataAndDiscardOnlyAnIncompleteTail()
        {
            using ManualResetEventSlim observed = new ManualResetEventSlim();
            using TcpClient peer = new TcpClient();
            VariableFrameCodec frames = new VariableFrameCodec();
            int required = 0;
            frames.Reading += (input, _) =>
            {
                if (input.Length == Volatile.Read(ref required))
                {
                    observed.Set();
                }
            };
            using MessageServerProbe probe = new MessageServerProbe(frames);
            ConnectionHandle handle = probe.Connect(peer);
            NetworkStream stream = peer.GetStream();
            byte[] frame = { 0x84, 9, 65, 66, 67, 68, 0xF6 };
            for (int index = 0; index < frame.Length; ++index)
            {
                observed.Reset();
                Volatile.Write(ref required, index + 1);
                stream.WriteByte(frame[index]);
                Assert.IsTrue(observed.Wait(MessageServerProbe.TimeoutMilliseconds));
            }
            Assert.IsEmpty(probe.messages.allocated);
            stream.Write(new byte[] { 1, 69, 0x81, 4, 70, 0xFB, 3, 71 });
            peer.Client.Shutdown(SocketShutdown.Send);
            probe.PumpUntil(() => probe.disconnected.Count > 0);

            Assert.AreEqual(new[] { (handle, (byte)9, "ABCD"), (handle, (byte)0, "E"), (handle, (byte)4, "F") },
                probe.received);
            Assert.AreEqual(3, probe.messages.allocated.Count);
            Assert.AreEqual(probe.messages.allocated, probe.messages.released);
            DisconnectInfo info = probe.disconnected[0].info;
            Assert.IsTrue(info.HasIncompleteTail);
            Assert.AreEqual(DisconnectReason.RemoteClosed, info.Reason);
            Assert.AreEqual(DisconnectResult.Completed, info.Result);
        }
    }
}
