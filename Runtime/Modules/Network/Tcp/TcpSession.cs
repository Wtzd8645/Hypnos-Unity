using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;

namespace Blanketmen.Hypnos.Network
{
    // The owning communicator serializes all progress and accounting under its Gate.
    internal sealed class TcpSession
    {
        private const int WriteChunkBytes = 64 * 1024;

        internal readonly ConnectionHandle handle;
        private readonly Socket socket;
        private readonly TcpLimits limits;

        private readonly Queue<byte[]> sends = new Queue<byte[]>();
        private int sendOffset;
        private int sendBytes;

        private byte[] input;
        private int start;
        private int count;
        private bool needsInput;
        private int receiveBytes;
        private int events;
        private bool isWaiting;

        internal readonly DisconnectInfo info = new DisconnectInfo();
        private readonly TimeSpan disconnectTimeout;
        private readonly Stopwatch closing = new Stopwatch();
        private bool isClosing;
        private bool hasEnded;
        private bool hasSentEnd;
        private bool hasRemoteEnd;

        internal bool CanSend => !isClosing;
        internal bool HasEnded => hasEnded;
        internal bool HasWaitingPayload => isWaiting && count > 0;

        private bool HasFinishedTransport => hasSentEnd && hasRemoteEnd;

        // An EOF-bound frame may still be in the codec after the handshake completed.
        internal DisconnectResult? TimeoutResult => isClosing && !hasEnded && !HasFinishedTransport &&
            closing.Elapsed >= disconnectTimeout
                ? (hasSentEnd ? DisconnectResult.RemoteCloseTimeout : DisconnectResult.SendTimeout)
                : (DisconnectResult?)null;

        internal TcpSession(Socket socket, ConnectionHandle handle, int capacity, TcpLimits limits, TimeSpan disconnectTimeout)
        {
            this.socket = socket;
            this.handle = handle;
            this.limits = limits;
            this.disconnectTimeout = disconnectTimeout;
            input = new byte[capacity];
        }

        internal bool HasSendCapacity(int length)
        {
            return sends.Count < limits.MaxPendingSends && length <= limits.MaxPendingSendBytes - sendBytes;
        }

        internal void EnqueueSend(ReadOnlySpan<byte> bytes)
        {
            sends.Enqueue(bytes.ToArray());
            sendBytes += bytes.Length;
        }

        internal bool TryWrite(out int releasedBytes)
        {
            releasedBytes = 0;
            if (sends.Count == 0 || !socket.Poll(0, SelectMode.SelectWrite)) return false;
            byte[] bytes = sends.Peek();
            int remaining = Math.Min(WriteChunkBytes, bytes.Length - sendOffset);
            sendOffset += socket.Send(bytes, sendOffset, remaining, SocketFlags.None);

            if (sendOffset == bytes.Length)
            {
                sends.Dequeue();
                sendOffset = 0;
                sendBytes -= bytes.Length;
                releasedBytes = bytes.Length;
            }
            return true;
        }

        internal bool TryRead(byte[] probe, out int received)
        {
            received = 0;
            if (hasRemoteEnd || !socket.Poll(0, SelectMode.SelectRead)) return false;
            // Preserve a pending prefix, but still observe FIN. When a whole frame fits
            // exactly and only EOF can complete it, one more byte means it is too large.
            bool hasPrefix = isWaiting || count > 0 && !needsInput;
            bool shouldPeek = hasPrefix || count == input.Length;
            if (!shouldPeek && start > 0)
            {
                Buffer.BlockCopy(input, start, input, 0, count);
                start = 0;
            }
            received = shouldPeek
                ? socket.Receive(probe, SocketFlags.Peek)
                : socket.Receive(input, count, input.Length - count, SocketFlags.None);
            return !hasPrefix || received == 0;
        }

        internal DisconnectReason? CommitRead(int received)
        {
            needsInput = false;
            if (received == 0)
            {
                hasRemoteEnd = true;
                return DisconnectReason.RemoteClosed;
            }
            if (count == input.Length)
            {
                info.ProtocolError = ProtocolError.TooLarge;
                count = 0;
                return DisconnectReason.ProtocolError;
            }
            count += received;
            return null;
        }

        internal ReadOnlySpan<byte> GetInput(out bool endOfInput)
        {
            endOfInput = hasRemoteEnd;
            if (isWaiting || count == 0) return default;
            if (info.HasDecodeFailed || needsInput && hasEnded)
            {
                count = 0;
                return default;
            }
            return needsInput ? default : input.AsSpan(start, count);
        }

        internal bool AcceptFrame(FrameStatus status, out bool isInvalid)
        {
            isInvalid = false;
            if (info.HasDecodeFailed)
            {
                count = 0;
                return false;
            }
            if (status == FrameStatus.Complete) return true;
            if (status == FrameStatus.Invalid || status == FrameStatus.TooLarge)
            {
                isInvalid = true;
                info.ProtocolError = status == FrameStatus.Invalid ? ProtocolError.InvalidFrame : ProtocolError.TooLarge;
                count = 0;
            }
            else if (hasRemoteEnd || hasEnded)
            {
                info.HasIncompleteTail = hasRemoteEnd;
                count = 0;
            }
            else
            {
                needsInput = true;
            }
            return false;
        }

        internal void FailInspection(Exception error)
        {
            info.Exception ??= error;
            count = 0;
        }

        internal DisconnectReason FailDecode(Exception error)
        {
            info.HasDecodeFailed = true;
            if (error != null)
            {
                info.Exception ??= error;
                return DisconnectReason.CodecError;
            }
            if (info.ProtocolError == ProtocolError.None) info.ProtocolError = ProtocolError.DecodeFailed;
            return DisconnectReason.ProtocolError;
        }

        internal void WaitForAdmission() => isWaiting = true;

        internal void DiscardWaitingPayload()
        {
            isWaiting = false;
            count = 0;
        }

        internal bool CanAdmit(int length)
        {
            return events < limits.MaxPendingEvents && length <= limits.MaxPendingReceiveBytes - receiveBytes;
        }

        internal byte[] CopyPayload(IncomingFrame frame) => input.AsSpan(start + frame.Offset, frame.Length).ToArray();

        internal void CommitAdmission(TcpEvent evt)
        {
            ++events;
            isWaiting = false;
            if (evt.kind == TcpEventKind.Payload)
            {
                receiveBytes += evt.frame.Length;
                start += evt.frame.Consumed;
                count -= evt.frame.Consumed;
            }
        }

        internal void ReleaseEventSlot() => --events;

        internal void ReleasePayload(int length) => receiveBytes -= length;

        internal bool CanClose(bool shouldAbort)
        {
            return !hasEnded && !HasFinishedTransport && (!isClosing || shouldAbort);
        }

        internal bool TryStartClosing(DisconnectReason reason)
        {
            if (isClosing) return false;
            isClosing = true;
            closing.Start();
            info.Reason = reason;
            return true;
        }

        internal DisconnectResult? AdvanceClose()
        {
            if (!isClosing || hasEnded) return null;
            DisconnectResult? timeout = TimeoutResult;
            if (timeout.HasValue || sends.Count > 0) return timeout;
            if (!hasSentEnd)
            {
                socket.Shutdown(SocketShutdown.Send);
                timeout = TimeoutResult;
                if (timeout.HasValue) return timeout;
                hasSentEnd = true;
            }
            return hasRemoteEnd ? DisconnectResult.Completed : (DisconnectResult?)null;
        }

        internal void RecordSocketError(SocketError error) => info.SocketError = error;

        internal bool TryEnd(DisconnectResult result, out int releasedSends, out int releasedBytes)
        {
            releasedSends = sends.Count;
            releasedBytes = sendBytes;
            if (hasEnded) return false;
            hasEnded = true;
            info.Result = result;
            socket.Dispose();
            DiscardSends();
            return true;
        }

        // Only the pump knows inspection has returned. Release the workspace
        // after the final prefix even if the terminal must wait for a FIFO slot.
        internal bool TryPrepareTerminal()
        {
            if (!hasEnded || isWaiting || count != 0) return false;
            input = null;
            return true;
        }

        private void DiscardSends()
        {
            sends.Clear();
            sendBytes = 0;
            sendOffset = 0;
        }

        internal void Stop()
        {
            if (!hasEnded) socket.Dispose();
        }

        // The worker may still be lending input to a codec during Stop.
        internal void ReleaseBuffers()
        {
            input = null;
            DiscardSends();
        }
    }
}
